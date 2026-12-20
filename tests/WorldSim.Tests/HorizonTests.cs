using WorldSim.Core;
using WorldSim.Data;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed class HorizonTests
{
    [Fact]
    public void NominalBenchmarksContinueBeyondThirtyYears()
    {
        Assert.Equal(Math.Pow(1.02, 30), MarketDynamics.DollarPrices(360), 10);
        Assert.Equal(Math.Pow(1.02, 100), MarketDynamics.DollarPrices(1200), 10);
        Assert.Equal(0, MarketDynamics.ExchangeCorrection(1, MarketDynamics.DollarPrices(1200), 1200));
        Assert.Equal(1.02, MarketDynamics.Indexation(.02, 312) / MarketDynamics.Indexation(.02, 300), 10);
        var prior = MarketDynamics.Indexation(.07, 300);
        for (var month = 301; month <= 1200; month++)
        {
            var next = MarketDynamics.Indexation(.07, month);
            Assert.InRange(Math.Pow(next / prior, 12), 1.019999, 1.070001);
            prior = next;
        }
        Assert.InRange(prior / MarketDynamics.Indexation(.07, 1188), 1.02, 1.021);
    }

    [Fact]
    public void BasketRenewalUsesOnlyLiquidGroupsAndSettlesDeliveredOrders()
    {
        var previous = new LivingStandards([.. Enumerable.Range(1, 5)
            .Select(i => new IncomeGroup(i, 20, 15, i == 5 ? 600 : 0, 0, 0, .3, 0, 0))], 0, 0, 0, 0, 0, 0);
        HouseholdBudget Plan(double renewal, double stress) =>
            HouseholdBudget.Plan(previous, 100, 600, 0, 50, .95, stress, 0, renewal)!;
        Assert.Equal(50, Plan(0, 0).Orders, 9);
        Assert.Equal(50, Plan(1, 1).Orders, 9);
        var orders = Plan(1, 0);
        Assert.InRange(orders.Orders, 60, 62);
        var filled = orders.Settle(orders.Orders / 2, 0);
        Assert.Equal(orders.Orders / 2, filled.Sum(), 9);
        Assert.Equal(5, filled[0], 9);
        Assert.True(filled[4] > filled[0]);
    }

    [Fact]
    public void ShortagesProtectOnlyConfirmedInvestmentWithinCapacity()
    {
        Assert.Equal(0, RegionalEconomy.CommittedCapacity(100, 50, .2, 0));
        Assert.Equal(0, RegionalEconomy.CommittedCapacity(0, 50, .2, 1));
        Assert.Equal(0, RegionalEconomy.CommittedCapacity(100, 0, .2, 1));
        Assert.Equal(10, RegionalEconomy.CommittedCapacity(100, 50, .2, .5), 9);
        Assert.Equal(7, RegionalEconomy.CommittedCapacity(100, 7, .2, 1), 9);
        Assert.Equal(35, RegionalEconomy.CommittedCapacity(100, 100, .9, 1), 9);
    }

    [Fact]
    public void OffersAdjustGraduallyOnlyWhenSalesFallShortAndDepositsAreHigh()
    {
        var scenario = ScenarioLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "fixtures", "laboratory.json"));
        var engine = new WorldEngine(scenario);
        var world = engine.Create();
        while (world.Date.Month == scenario.Start.Month) world = engine.Advance(world, false);
        var initial = Assert.IsType<MonthlyAccounts>(world.Regions[0].Accounts);
        var sector = new SectorAccounts(10, 100, 100, 40, 0, 50);
        var ledger = initial with { HouseholdSavings = 5000, Production = new(sector, sector, 0, 0, 0, 0, 0) };
        Assert.Equal(1, RegionalEconomy.PayrollAdjustment(ledger, 100, 0));
        Assert.Equal(1, RegionalEconomy.PayrollAdjustment(ledger with { HouseholdSavings = 300 }, 100, 1));
        Assert.Equal(.985, RegionalEconomy.PayrollAdjustment(ledger, 100, 1), 8);
        var profitable = ledger with { Production = ledger.Production with { Industry = sector with { GrossOutput = 120 } } };
        Assert.Equal(1, RegionalEconomy.PayrollAdjustment(profitable, 100, 1));
    }

    [Fact]
    public void MonthlyGuardsIdentifyInvalidValuesWithoutTreatingHighDebtAsCorruption()
    {
        var scenario = ScenarioLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "fixtures", "laboratory.json"));
        var engine = new WorldEngine(scenario);
        var world = engine.Create();
        while (world.Date.Month == scenario.Start.Month) world = engine.Advance(world, false);
        var c = world.Countries[0];
        var r = world.Regions[0];
        var unit = world.Currencies[0];
        WorldHealth.Validate(world with { Countries = world.Countries.SetItem(0, c with { Debt = 1e15 }) });
        var host = new RegionalMigration(r.Id, 10, 0, 10, 0);
        var origin = new RegionalMigration(world.Regions[1].Id, 0, 10, 0, 10);
        WorldHealth.Validate(world with { Migration = new(world.Date, [host, origin], []) });
        Assert.Throws<InvalidDataException>(() => WorldHealth.Validate(world with
        {
            Migration = new(world.Date, [host], [])
        }));
        var error = Assert.Throws<InvalidDataException>(() => WorldHealth.Validate(world with
        {
            Regions = world.Regions.SetItem(0, r with { RealOutput = double.NaN })
        }));
        Assert.Contains(r.Id, error.Message);
        Assert.Contains("RealOutput", error.Message);
        Assert.Throws<InvalidDataException>(() => WorldHealth.Validate(world with
        {
            Currencies = world.Currencies.SetItem(0, unit with { UnitsPerDollar = 0 })
        }));
        Assert.Throws<InvalidDataException>(() => WorldHealth.Validate(world with
        {
            Countries = world.Countries.SetItem(0, c with { GovernmentSupport = 101 })
        }));
    }
}
