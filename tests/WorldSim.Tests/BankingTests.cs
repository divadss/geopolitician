using Microsoft.Data.Sqlite;
using WorldSim.Application;
using WorldSim.Core;
using WorldSim.Data;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed class BankingTests
{
    [Fact]
    public void OfflineBankMandateRespectsBothTreasuryAndBorrowingCaps()
    {
        var fixture = Load("10-m4-laboratory.json");
        var bank = fixture.Banking!.Value.Single(b => b.CountryId == "ARV");
        var model = new BankingModel(bank with
        {
            Opening = bank.Opening with { Equity = 0, OtherFunding = bank.Opening.OtherFunding + bank.Opening.Equity },
            AutomaticCapitalSupport = false,
            Recapitalizations = null,
            Shocks = null
        }, .04);
        var order = new BankRecapitalization(fixture.Start, 0, .002, .003);
        var backstop = model.Prepare(model.Open(), fixture.Start, .04, 0, 0, .001, .002, rescue: order);
        Assert.Equal(.003, backstop.Intervention!.PublicEquityPurchase, 8);
        var expired = model.Prepare(model.Open(), fixture.Start, .04, 0, 0, .001, .002,
            rescue: order with { Month = fixture.Start.AddMonths(-1) });
        Assert.Equal(0, expired.Intervention?.PublicEquityPurchase ?? 0);
    }

    [Fact]
    public void MonthlyBankFlowsReconcileWithActualRegionalInvestment()
    {
        var fixture = Load("10-m4-laboratory.json");
        var engine = new WorldEngine(fixture);
        var state = engine.Create();
        var sawNewLoans = false;
        var sawDefault = false;
        for (var month = 1; month <= 6; month++)
        {
            var old = Bank(state, "LYD");
            var close = new DateOnly(2000, month + 1, 1);
            var prior = Through(engine, state, close.AddDays(-1));
            state = engine.Advance(prior, false);
            var bank = Bank(state, "LYD");
            var flows = Assert.IsType<BankingFlows>(bank.Flows);
            Assert.Equal(new DateOnly(2000, month, 1), flows.Month);
            Assert.Equal(state.Date, bank.BalanceOn);
            Assert.Equal(bank.Balance.Assets, bank.Balance.LiabilitiesAndEquity, 8);
            Assert.Equal(old.Balance.Loans + flows.NewLoans - flows.PrincipalPaid - flows.WrittenOff, bank.Balance.Loans, 8);
            Assert.Equal(old.Balance.NonperformingLoans + flows.NewNonperforming - flows.WrittenOff,
                bank.Balance.NonperformingLoans, 8);
            Assert.Equal(old.Balance.LiquidAssets + flows.AssetSaleProceeds - flows.Withdrawals, bank.Balance.LiquidAssets, 8);
            Assert.Equal(old.Balance.OtherAssets - flows.AssetSaleProceeds - flows.AssetSaleLoss, bank.Balance.OtherAssets, 8);
            Assert.Equal(old.Balance.Deposits + flows.NewLoans - flows.Withdrawals - flows.PrincipalPaid -
                flows.LoanInterestPaid + flows.DepositInterest, bank.Balance.Deposits, 8);
            Assert.Equal(old.Balance.Equity + flows.LoanInterestPaid - flows.DepositInterest - flows.WrittenOff - flows.AssetSaleLoss,
                bank.Balance.Equity, 8);
            Assert.InRange(flows.NewLoans, 0, flows.CreditAvailable + 1e-8);

            var owners = fixture.Countries.SelectMany(country => country.Regions.Select(region => (Region: region.Id, Country: country.Id)))
                .ToDictionary(item => item.Region, item => item.Country);
            var administration = (prior.Security?.Administration ?? []).ToDictionary(item => item.RegionId);
            var quote = prior.Currencies.ToDictionary(item => item.Id, item => item.UnitsPerDollar);
            var currencies = fixture.Countries.ToDictionary(item => item.Id, item => item.CurrencyId);
            var accounts = state.Regions.Where(region =>
                (administration.GetValueOrDefault(region.Id)?.AccountingAuthority ?? owners[region.Id]) == "LYD").ToArray();
            Assert.Equal(flows.NewLoans, accounts.Sum(item => (item.Accounts!.InvestmentBorrowing ?? 0) *
                quote["CROWN"] / quote[currencies[owners[item.Id]]]), 8);
            Assert.All(accounts.Select(region => region.Accounts!), item =>
            {
                Assert.InRange(item.InvestmentBorrowing!.Value, 0, item.Expenditure.FixedInvestment);
                Assert.Equal(item.Production.Gdp, item.Expenditure.Gdp, 8);
            });
            sawNewLoans |= flows.NewLoans > 0;
            sawDefault |= flows.NewNonperforming > 0;
            if (month == 4)
            {
                Assert.True(bank.LiquidityConstrained);
                Assert.False(bank.CapitalConstrained);
                Assert.True(flows.UnpaidWithdrawals > 0);
                Assert.Equal(0, flows.NewLoans);
                Assert.Contains(state.Events, item => item.Type == "bank_liquidity_shortfall" && item.CountryId == "LYD");
            }
            if (month == 6)
            {
                Assert.Equal(4800, flows.AssetSaleProceeds);
                Assert.Equal(200, flows.AssetSaleLoss);
                Assert.Equal(0, flows.UnpaidWithdrawals);
                Assert.False(bank.LiquidityConstrained);
                Assert.True(flows.NewLoans > 0, FormattableString.Invariant(
                    $"Credit {flows.CreditAvailable}, equity {bank.Balance.Equity}, assets {bank.Balance.Assets}, NPL {bank.Balance.NonperformingLoans}."));
                Assert.Contains(state.Events, item => item.Type == "bank_liquidity_recovery" && item.CountryId == "LYD");
            }
        }
        Assert.True(sawNewLoans);
        Assert.True(sawDefault);
    }

    [Fact]
    public void DepositRunRaisesNewBorrowingCostsAndReducesInvestment()
    {
        var fixture = Load("10-m4-laboratory.json");
        var normal = fixture with { Banking = [.. fixture.Banking!.Value.Select(item => item with { Shocks = null })] };
        var baseline = new WorldEngine(normal);
        var scenario = new WorldEngine(fixture);
        var until = new DateOnly(2000, 5, 1);
        var normalMonth = Through(baseline, baseline.Create(), until);
        var crisisMonth = Through(scenario, scenario.Create(), until);
        Assert.True(Bank(normalMonth, "LYD").Flows!.NewLoans > 0);
        Assert.True(Bank(crisisMonth, "LYD").NewLoanRate > Bank(normalMonth, "LYD").NewLoanRate);
        Assert.True(Investment(crisisMonth) < Investment(normalMonth));

        static double Investment(WorldState state) => state.Regions.Where(region => region.Id.StartsWith("LYD-", StringComparison.Ordinal))
            .Sum(region => region.Accounts!.Expenditure.FixedInvestment);
    }

    [Fact]
    public void LiquiditySupportAndTreasuryEquityHaveSeparateCounterparts()
    {
        var engine = new WorldEngine(Load("10-m4-laboratory.json"));
        var beforeDraw = Through(engine, engine.Create(), new(2000, 9, 30));
        var drawn = engine.Advance(beforeDraw, false);
        var finance = Bank(drawn, "ARV");
        var draw = Assert.IsType<BankInterventionFlows>(finance.Flows!.Intervention);
        Assert.InRange(draw.LiquidityDrawn, 1, 3900);
        Assert.Equal(0, draw.PublicEquityPurchase);
        Assert.Equal(Bank(beforeDraw, "ARV").Balance.CentralBankBorrowing + draw.LiquidityDrawn, finance.Balance.CentralBankBorrowing, 8);
        Assert.Equal(finance.Balance.CentralBankBorrowing, Authority(drawn, "SOL").LoansToBanks, 8);
        Assert.Equal(0, Government(drawn, "ARV").Budget!.PublicBankEquityCost);
        Assert.Contains(drawn.Events, entry => entry.Type == "bank_facility_drawn" && entry.CountryId == "ARV");

        var beforeEquity = Through(engine, drawn, new(2000, 11, 30));
        var countryIndex = beforeEquity.Countries.IndexOf(Government(beforeEquity, "ARV"));
        var opening = beforeEquity.Countries[countryIndex];
        opening = opening with { Budget = opening.Budget! with { Cash = 120 } };
        beforeEquity = beforeEquity with { Countries = beforeEquity.Countries.SetItem(countryIndex, opening) };
        var closing = engine.Advance(beforeEquity, false);
        var country = Government(closing, "ARV");
        var budget = country.Budget!;
        var bank = country.Banking!;
        var old = opening.Banking!.Balance;
        var flows = bank.Flows!;
        var support = Assert.IsType<BankInterventionFlows>(flows.Intervention);
        Assert.Equal(0, support.LiquidityDrawn);
        Assert.Equal(120, support.TreasuryCashUsed, 8);
        Assert.InRange(support.TreasuryDebtIssued, 1, 1000);
        Assert.Equal(support.PublicEquityPurchase, budget.BankEquityPurchase, 8);
        Assert.Equal(support.PublicEquityPurchase, budget.PublicBankEquityCost, 8);
        Assert.True(budget.NewBorrowing >= support.TreasuryDebtIssued);
        Assert.Equal(opening.Debt + budget.NewBorrowing - budget.PrincipalRepaid, country.Debt, 8);
        Assert.Equal(120 + budget.Balance + budget.NewBorrowing - budget.PrincipalRepaid - budget.BankEquityPurchase, budget.Cash, 8);
        Assert.Equal(old.Equity + flows.LoanInterestPaid - flows.DepositInterest - flows.WrittenOff - flows.AssetSaleLoss +
            support.PublicEquityPurchase - support.FacilityInterestAccrued, bank.Balance.Equity, 8);
        Assert.Equal(old.LiquidAssets + flows.AssetSaleProceeds + support.PublicEquityPurchase - flows.Withdrawals -
            support.LiquidityRepaid - support.FacilityInterestPaid, bank.Balance.LiquidAssets, 8);
        Assert.Equal(old.CentralBankInterestPayable + support.FacilityInterestAccrued - support.FacilityInterestPaid,
            bank.Balance.CentralBankInterestPayable, 8);
        // Two independent sums can straddle a decimal rounding boundary.
        Assert.Equal(bank.Balance.Assets, bank.Balance.LiabilitiesAndEquity, tolerance: 1e-9);
        Assert.Contains(closing.Events, entry => entry.Type == "bank_recapitalized" && entry.CountryId == "ARV");

        var authority = Authority(closing, "SOL");
        Assert.Equal(bank.Balance.CentralBankInterestPayable, authority.InterestReceivable, 8);
        Assert.Equal(old.CentralBankBorrowing - support.LiquidityRepaid, authority.LoansToBanks, 8);
        Assert.True(support.LiquidityRepaid > 0);
        Assert.True(support.FacilityInterestPaid > 0);
        Assert.Equal(authority.LoansToBanks + authority.InterestReceivable,
            authority.NetMonetaryLiabilities + authority.InterestIncome, 8);
        var later = Through(engine, closing, new(2001, 1, 1));
        Assert.Equal(budget.PublicBankEquityCost, Government(later, "ARV").Budget!.PublicBankEquityCost, 8);
        Assert.Equal(0, Government(later, "ARV").Budget!.BankEquityPurchase);
    }

    [Fact]
    public void AnInsolventBankCannotReplaceMissingTreasuryFundsWithCentralBankDebt()
    {
        var fixture = Load("10-m4-laboratory.json");
        var arv = fixture.Banking!.Value.Single(item => item.CountryId == "ARV");
        var undercapitalized = arv with
        {
            Opening = arv.Opening with { Equity = 0, OtherFunding = arv.Opening.OtherFunding + arv.Opening.Equity },
            Shocks = [new(fixture.Start, 0.6, 0.1)],
            LiquidityFacility = arv.LiquidityFacility! with { From = fixture.Start },
            Recapitalizations = [new(fixture.Start, 0.15, 1000, 0)]
        };
        var engine = new WorldEngine(fixture with { Banking = fixture.Banking.Value.Replace(arv, undercapitalized) });
        var closing = Through(engine, engine.Create(), new(2000, 2, 1));
        var bank = Bank(closing, "ARV");
        Assert.True(bank.CapitalConstrained);
        Assert.True(bank.LiquidityConstrained);
        Assert.True(bank.Flows!.UnpaidWithdrawals > 0);
        Assert.Equal(0, bank.Flows.NewLoans);
        Assert.Null(bank.Flows.Intervention);
        Assert.Equal(0, bank.Balance.CentralBankBorrowing);
        Assert.Equal(0, Government(closing, "ARV").Budget!.BankEquityPurchase);
        Assert.Null(closing.Currencies.Single(currency => currency.Id == "SOL").LiquidityFacility);
        Assert.Equal(bank.Balance.Assets, bank.Balance.LiabilitiesAndEquity, 8);
    }

    [Fact]
    public void ASharedAuthorityCombinesMemberBankClaimsInOneAccount()
    {
        var fixture = Load("10-m4-laboratory.json");
        var arv = fixture.Banking!.Value.Single(item => item.CountryId == "ARV");
        var joined = fixture.Countries.Select(country => country.Id == "VES" ? country with { CurrencyId = "SOL" } : country);
        var scenario = fixture with { Countries = [.. joined], Banking = fixture.Banking.Value.Add(arv with { CountryId = "VES" }) };
        var engine = new WorldEngine(scenario);
        var closing = Through(engine, engine.Create(), new(2000, 10, 1));
        var arvenian = Bank(closing, "ARV").Balance.CentralBankBorrowing;
        var vesper = Bank(closing, "VES").Balance.CentralBankBorrowing;
        Assert.True(arvenian > 0 && vesper > 0);
        Assert.Equal(arvenian + vesper, Authority(closing, "SOL").LoansToBanks, 8);
        Assert.Null(closing.Currencies.Single(currency => currency.Id == "CROWN").LiquidityFacility);
    }

    [Fact]
    public void PrebankingSavesKeepTheirEarlierSettlementsAndNewAccountsSurviveRestart()
    {
        var scenario = Load("10-m4-laboratory.json");
        var directory = Directory.CreateTempSubdirectory("worldsim-bank-");
        var path = Path.Combine(directory.FullName, "world.db");
        try
        {
            using var store = new SqliteRunStore(path);
            var old = new WorldRunner(scenario with { Banking = null }, store, TimeProvider.System);
            for (var month = 0; month < 12; month++)
                old.Execute(new(Guid.NewGuid(), "month", null));
            Assert.Null(old.Current.World.Countries.Single(country => country.Id == "ARV").Banking);

            var runner = new WorldRunner(scenario, store, TimeProvider.System);
            Assert.Equal(old.Current.BranchId, runner.Current.BranchId);
            Assert.NotNull(Bank(runner.Checkpoint(scenario.Start)!.World, "ARV"));
            Assert.Null(runner.Checkpoint(old.Current.World.Date)!.World.Countries.Single(country => country.Id == "ARV").Banking);
            var order = new WorldCommand(Guid.NewGuid(), "month", null);
            var result = runner.Execute(order);
            var closed = Bank(runner.Current.World, "ARV");
            var reopened = new WorldRunner(scenario, store, TimeProvider.System);
            Assert.Equal(result, reopened.Execute(order));
            Assert.Equal(closed, Bank(reopened.Current.World, "ARV"));
        }
        finally
        {
            using var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, DefaultTimeout = 5 }.ToString());
            SqliteConnection.ClearPool(connection);
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public void CzechBankingUsesDatedOpeningAccounts()
    {
        var scenario = Load("00-world.json");
        var engine = new WorldEngine(scenario);
        var opening = Bank(engine.Create(), "CZE");
        Assert.Equal(new DateOnly(1999, 12, 31), opening.BalanceOn);
        Assert.Equal(2533778, opening.Balance.Assets);
        Assert.Equal(opening.Balance.Assets, opening.Balance.LiabilitiesAndEquity);
        Assert.Equal(0.067, opening.NewLoanRate);
        Assert.Null(opening.Flows);
    }

    [Fact]
    public void CzechJuneSettlementAppliesTheObservedCashWithdrawalOnce()
    {
        var scenario = Load("00-world.json");
        var engine = new WorldEngine(scenario);
        var beforeClose = Through(engine, engine.Create(), new DateOnly(2000, 6, 30));
        var observed = engine.Advance(beforeClose, false);
        var baseline = new WorldEngine(scenario with
        {
            Banking = [.. scenario.Banking!.Value.Select(item => item with { Shocks = null })]
        }).Advance(beforeClose, false);

        var bank = Bank(observed, "CZE");
        // The observed withdrawal is in addition to endogenous withdrawals.
        // Settle both branches from the same ledger on each test date.
        Assert.Equal(1600, bank.Flows!.Withdrawals - Bank(baseline, "CZE").Flows!.Withdrawals, 7);
        Assert.Equal(0, bank.Flows.UnpaidWithdrawals);
        Assert.Equal(1600, Bank(baseline, "CZE").Balance.LiquidAssets - bank.Balance.LiquidAssets, 6);
        Assert.Equal(bank.Balance.Assets, bank.Balance.LiabilitiesAndEquity, 6);
        Assert.Single(observed.Events, item => item.Type == "bank_deposit_withdrawals" && item.CountryId == "CZE");
        var july = Through(engine, observed, new DateOnly(2000, 7, 31));
        var regular = new WorldEngine(scenario with
        {
            Banking = [.. scenario.Banking!.Value.Select(item => item with { Shocks = null })]
        }).Advance(july, false);
        Assert.Equal(Bank(regular, "CZE").Flows!.Withdrawals, Bank(engine.Advance(july, false), "CZE").Flows!.Withdrawals);
    }

    private static Scenario Load(string filename) =>
        ScenarioLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "scenarios", filename));

    private static BankingState Bank(WorldState value, string country) =>
        Assert.IsType<BankingState>(Government(value, country).Banking);

    private static CountryState Government(WorldState value, string id) => value.Countries.Single(item => item.Id == id);

    private static MonetaryFacilityAccounts Authority(WorldState value, string id) =>
        Assert.IsType<MonetaryFacilityAccounts>(value.Currencies.Single(item => item.Id == id).LiquidityFacility);

    private static WorldState Through(WorldEngine engine, WorldState state, DateOnly date)
    {
        while (state.Date < date)
            state = engine.Advance(state, false);
        return state;
    }
}
