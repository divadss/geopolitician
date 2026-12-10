using Microsoft.Data.Sqlite;
using WorldSim.Application;
using WorldSim.Core;
using WorldSim.Data;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed class BankingTests
{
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

    private static Scenario Load(string filename) =>
        ScenarioLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "scenarios", filename));

    private static BankingState Bank(WorldState value, string country) =>
        Assert.IsType<BankingState>(value.Countries.Single(item => item.Id == country).Banking);

    private static WorldState Through(WorldEngine engine, WorldState state, DateOnly date)
    {
        while (state.Date < date)
            state = engine.Advance(state, false);
        return state;
    }
}
