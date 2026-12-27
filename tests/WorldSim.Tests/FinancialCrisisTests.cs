using System.Text.Json;
using WorldSim.Core;
using WorldSim.Data;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed class FinancialCrisisTests
{
    private static readonly Lazy<WorldState> FirstClose = new(() =>
    {
        var scenario = ScenarioLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "scenarios", "00-world.json"));
        var engine = new WorldEngine(scenario);
        return NextMonth(engine, engine.Create());
    });

    private static WorldState NextMonth(WorldEngine engine, WorldState world)
    {
        var end = world.Date.AddMonths(1);
        while (world.Date < end) world = engine.Advance(world, true);
        return world;
    }

    private static CountryState Country(string id) => FirstClose.Value.Countries.Single(c => c.Id == id);

    [Fact]
    public void ForgivenessOnlyCancelsSurvivingUnprotectedClaimsAndDoesNotRaiseCash()
    {
        var country = Country("UGA");
        var report = country.EconomyReport!;
        var opening = country with
        {
            Assembly = null,
            Debt = 1000,
            ForeignPrincipal = new("USD", 100, 25, 2, 0),
            EconomyReport = report with { Treasury = report.Treasury with { DebtRatio = 1, DistressMonths = 0 } }
        };
        var issued = opening with
        {
            Debt = 1100,
            Budget = new(0, 0, 0, 0, 100, 0, 50)
        };
        var closing = EconomicFinance.Revalue(opening, issued, new("UGX", .1, 2), new("UGX", .1, 3), 40);
        Assert.Same(closing, FinancialCrises.Relieve(opening, closing));
        var distressed = opening with
        {
            EconomyReport = report with { Treasury = report.Treasury with { DebtRatio = 1, DistressMonths = 12 } }
        };
        var result = FinancialCrises.Relieve(distressed, closing);
        Assert.Equal(75 * .22 * 3, result.Budget!.DebtRelief, 8);
        Assert.Equal(50, result.Budget.Cash);
        Assert.Equal(0, result.Budget.PrincipalRepaid);
        Assert.Equal(closing.ForeignPrincipal!.FundPrincipal, result.ForeignPrincipal!.FundPrincipal);
        Assert.Equal(75 * .22, closing.ForeignPrincipal.Principal - result.ForeignPrincipal.Principal, 8);
        Assert.Equal(1100 + result.ForeignPrincipal.Revaluation, result.Debt + result.Budget.DebtRelief, 8);
        Assert.Same(result, FinancialCrises.Relieve(opening, result));
        var cooldown = distressed with
        {
            EconomyReport = distressed.EconomyReport with
            {
                Crisis = new(0, 0, 0, 3, 0, false, 0, 0, 1, 1, 0)
            }
        };
        Assert.Same(closing, FinancialCrises.Relieve(cooldown, closing));
    }

    [Theory]
    [InlineData("ARG")]
    [InlineData("UGA")]
    public void MeetingWithdrawalsAtTheLendingLimitAvoidsAPaymentCrisis(string id)
    {
        var country = Country(id);
        var report = country.EconomyReport! with { Crisis = null };
        var loans = new BankingBalance(100, 21, 8, 7, 100, 0, 15);
        double Stress(BankingBalance balance, double unpaid)
        {
            var bank = country.Banking! with
            {
                Balance = balance,
                LiquidityConstrained = true,
                Flows = new(report.Month, 0, 0, 0, 0, 0, 0, 0, 1, unpaid)
            };
            var crisis = FinancialCrises.Close(country with { Banking = bank, EconomyReport = report },
                report.Treasury, report.Finance with { ForeignRisk = 0 }, report.External,
                new(0, 0, 0, 0), 1, 0, false);
            return crisis?.BankingStress ?? 0;
        }

        Assert.Equal(0, Stress(loans, 0));
        Assert.Equal(.71, Stress(loans with { LiquidAssets = 0, Deposits = 92 }, 1), 8);
        Assert.Equal(.71, Stress(loans with { Equity = -1, OtherFunding = 16 }, 0), 8);
        Assert.InRange(Stress(loans with { NonperformingLoans = 45 }, 0), .1, .5);
        var leveraged = loans with { OtherAssets = 142, OtherFunding = 135 };
        Assert.InRange(Stress(leveraged, 0), .1, .5);
        var exchanged = leveraged with { Loans = 50, NonperformingLoans = 10.5, OtherAssets = 192 };
        Assert.Equal(Stress(leveraged, 0), Stress(exchanged, 0), 8);
        var insolvent = new BankingBalance(0, 0, 8, 91, 100, 0, -1);
        Assert.InRange(Stress(insolvent, 0), .5, 1);
    }

    [Fact]
    public void BalanceSheetPressureDecaysAndCommonMoneyDoesNotGetAnIndependentExchangeShock()
    {
        var country = Country("ARG");
        var report = country.EconomyReport!;
        FinancialCrisis? Close(CountryState current, bool sovereign = true) =>
            FinancialCrises.Close(current, report.Treasury, report.Finance,
                report.External with { ImportsUsd = 100, ReservesUsd = 0, ExchangePressure = .45 },
                report.Funding!, 3, .01, sovereign);
        var badLoans = country with
        {
            Banking = country.Banking! with
            {
                LiquidityConstrained = true,
                Balance = country.Banking.Balance with { Loans = 100, NonperformingLoans = 45 }
            }
        };
        var run = Close(badLoans);
        Assert.Equal(run, Close(badLoans with { Id = "AAA" }));
        Assert.NotNull(run);
        Assert.True(run.BankingStress > 0);
        var prior = country with { EconomyReport = report with { Crisis = run } };
        var fx = Close(prior)!;
        Assert.True(fx.BankingStress < run.BankingStress);
        Assert.True(fx.CurrencyStress >= .50);
        Assert.True(fx.ParallelRate > 3);
        Assert.Equal(3 * (1 + fx.ParallelPremium), fx.ParallelRate, 9);
        Assert.Equal(0, Close(prior, false)!.CurrencyStress);
        Assert.Equal(fx, JsonSerializer.Deserialize<FinancialCrisis>(JsonSerializer.Serialize(fx)));
    }

    [Fact]
    public void OrdinaryMonthlyCloseFeedsTheShockIntoRegionalPricesAndMeasuresActualInflation()
    {
        var scenario = ScenarioLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "scenarios", "00-world.json"));
        var engine = new WorldEngine(scenario);
        var country = Country("ZWE");
        var report = country.EconomyReport!;
        var shock = FinancialCrises.Close(country, report.Treasury, report.Finance,
            report.External with { Independence = .1, ReservesUsd = 0, ImportsUsd = 100 }, report.Funding! with { Stress = .8 }, 50, .499, true)!;
        Assert.False(shock.Hyperinflation);
        Assert.True(shock.PriceImpulse > .5);
        var world = FirstClose.Value;
        var stressed = country with { EconomyReport = report with { Crisis = shock } };
        var next = NextMonth(engine, world with { Countries = world.Countries.Replace(country, stressed) });
        var result = next.Countries.Single(c => c.Id == "ZWE").EconomyReport!;
        Assert.NotNull(result.Crisis);
        Assert.True(result.Crisis.Hyperinflation);
        Assert.Equal("Hyperinflation", result.External.PriceRegime);
        Assert.Equal(result.History[^1].Prices / report.History[^1].Prices - 1, result.Crisis.MonthlyInflation, 8);
        Assert.Equal(1 + shock.PriceImpulse, result.Crisis.PriceMultiplier, 8);
        Assert.Equal(0, result.Crisis.PriceImpulse);
        Assert.Contains(next.Events, e => e.Type == "hyperinflation" && e.CountryId == "ZWE");
    }
}
