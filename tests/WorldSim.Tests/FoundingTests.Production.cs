using System.Text.Json;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class FoundingTests
{
    [Theory]
    [InlineData("CHN")]
    [InlineData("VNM")]
    [InlineData("CZE")]
    public void ProductionCommercialPressureNeedsDomesticFirmsAndMarketAccess(string id)
    {
        var rules = Scenario.Countries.Single(c => c.Id == id).Institutions!.Practice;
        var mixed = PoliticalMonth.CommercialPressure(rules, .5, .05);
        Assert.True(mixed > 0);
        Assert.Equal(0, PoliticalMonth.CommercialPressure(rules, 0, .05));
        Assert.Equal(0, PoliticalMonth.CommercialPressure(rules, .5, 1));
        var closed = rules with { Axes = rules.Axes with { InternationalOpenness = 0 } };
        Assert.Equal(0, PoliticalMonth.CommercialPressure(closed, .5, .05));
        var publicOnly = new OwnershipShares(0, 1, 0, 0);
        Assert.Equal(0, PoliticalMonth.CommercialPressure(rules with { Ownership = new(publicOnly, publicOnly) }, .5, .05));
    }

    [Fact]
    public void ProductionCommandsRequireAValidPortfolioAndCanReturnToCabinetControl()
    {
        var world = Presidential.Value;
        var engine = new WorldEngine(Scenario);
        var command = new CabinetCommand("production", Key: "industry", Area: "Energy", Mode: "workers",
            Metric: "gradual", Comparison: "on", Threshold: 25, Priority: 70, Days: 4, Amount: 35, Group: "strategic");
        Assert.Throws<InvalidOperationException>(() => Direct(engine, world, command with { Amount = 101 }));
        Assert.Throws<InvalidOperationException>(() => Direct(engine, world, command with { Area = "imaginary" }));
        Assert.Throws<InvalidOperationException>(() => Direct(engine, world, command with { Metric = "seize" }));
        var revised = Direct(engine, world, command);
        var c = revised.Countries[^1];
        Assert.Equal("Energy", c.PublicAffairs!.EconomicPolicy!.Sector);
        Assert.Equal(world.Countries[^1].Institutions, c.Institutions);
        Assert.Throws<InvalidOperationException>(() => Direct(engine, revised, command));
        var stopped = Direct(engine, revised, new("production", Mode: "auto"));
        Assert.Null(stopped.Countries[^1].PublicAffairs!.EconomicPolicy);
    }

    [Fact]
    public void ProductionRebasePreservesCommonAndWorkerOwnedCapital()
    {
        var previous = new OwnershipShares(.45, .35, .1, .1);
        var next = new OwnershipShares(.65, .15, .1, .1);
        var first = WorldEngine.Rebase(new(.25, .55, .1, .1), previous, next);
        var second = WorldEngine.Rebase(new(.65, .15, .1, .1), previous, next);
        Assert.Equal(.1, first.Cooperative);
        Assert.Equal(.1, second.Common);
        Assert.Equal(next.Public, (first.Public + second.Public) / 2, 10);
        Assert.Equal(1, first.Total, 10);
        Assert.Equal(1, second.Total, 10);
    }

    [Theory]
    [InlineData("CZE")]
    [InlineData("ESP")]
    [InlineData("CUB")]
    public void ProductionSettlementPreservesEquityAndCashAcrossReforms(string id)
    {
        var world = February.Value;
        var engine = new WorldEngine(Scenario);
        var c = world.Countries.Single(x => x.Id == id);
        var index = world.Countries.IndexOf(c);
        var on = world.Date.AddDays(1 - world.Date.Day);
        var regions = world.Regions.ToBuilder();
        var original = c.PublicAffairs!.Production!;
        var policy = new ProductionPolicy("public", "Energy", "industry", 100, 25, 30, "none", "gradual", 4, true);
        var state = c with
        {
            Assembly = null,
            Budget = c.Budget! with { PaymentArrears = 0, StabilizationFund = 1, Cash = 1000001 },
            PublicAffairs = c.PublicAffairs with { EconomicPolicy = policy, EconomicSince = on }
        };
        var closed = engine.SettleProduction(world, index, state, on, regions, false);
        var order = closed.PublicAffairs!.Production!;
        Assert.True(order.Planning > original.Planning);
        Assert.True(order.Sectors[1].Equity.Public > original.Sectors[1].Equity.Public);
        Assert.Equal(original.Sectors[4].Equity.Public, order.Sectors[4].Equity.Public, 8);
        var paid = state.Budget.Cash - closed.Budget!.Cash;
        Assert.True(paid > 0);
        Assert.Equal(paid, regions.Select((r, i) => (r.Accounts?.HouseholdSavings ?? 0) -
            (world.Regions[i].Accounts?.HouseholdSavings ?? 0)).Sum(), 6);
        Assert.Same(closed, engine.SettleProduction(world, index, closed, on, regions, false));
        var restored = JsonSerializer.Deserialize<ProductionOrder>(JsonSerializer.Serialize(order))!;
        Assert.Equal(order.Sectors.ToArray(), restored.Sectors.ToArray());
        var stopped = state with { Budget = state.Budget with { Cash = 1 } };
        var blocked = engine.SettleProduction(world, index, stopped, on, world.Regions.ToBuilder(), false);
        Assert.Equal(stopped.Institutions!.Practice.Ownership, blocked.Institutions!.Practice.Ownership);
        Assert.Equal(1, blocked.Budget!.Cash);
    }

    [Fact]
    public void ProductionBondsCoverPurchasesAfterCashRescuesWithoutRaidingReserves()
    {
        var world = February.Value;
        var engine = new WorldEngine(Scenario);
        var c = world.Countries.Single(x => x.Id == "CZE");
        var on = world.Date.AddDays(1 - world.Date.Day);
        var pool = c.PublicAccounts!.Law.ReferenceOutput / 12;
        var report = c.EconomyReport!;
        var policy = new ProductionPolicy("public", "all", "industry", 90, 85, 10, "jobs", "bonds", 5, false);
        var state = c with
        {
            Assembly = null,
            Budget = c.Budget! with
            {
                PaymentArrears = 0,
                StabilizationFund = 1,
                Cash = 1 + .005 * pool,
                BorrowingLimit = c.Budget.NewBorrowing + pool
            },
            EconomyReport = report with
            {
                Industries = report.Industries.SetItem(0, report.Industries[0] with { Profit = -pool }),
                Treasury = report.Treasury with { DebtRatio = .2 }
            },
            PublicAffairs = c.PublicAffairs! with { EconomicPolicy = policy, EconomicSince = on }
        };
        var closed = engine.SettleProduction(world, world.Countries.IndexOf(c), state, on, world.Regions.ToBuilder(), false);
        var order = closed.PublicAffairs!.Production!;
        Assert.True(order.Rescue > 0);
        Assert.True(order.EquityPurchases > state.Budget.GrantCapacity);
        Assert.Equal(state.Budget.StabilizationFund, closed.Budget!.Cash, 7);
        Assert.Equal(order.EquityPurchases + order.Rescue - state.Budget.GrantCapacity,
            closed.Budget.NewBorrowing - state.Budget.NewBorrowing, 7);
    }

    [Fact]
    public void ProductionWorkerBuyoutNeedsSavingsAndCannotTakeForeignEquity()
    {
        var world = February.Value;
        var engine = new WorldEngine(Scenario);
        var c = world.Countries.Single(x => x.Id == "ESP");
        var index = world.Countries.IndexOf(c);
        var on = world.Date.AddDays(1 - world.Date.Day);
        var policy = new ProductionPolicy("workers", "all", "services", 12, 8, 50, "none", "gradual", 4, true);
        var state = c with { Assembly = null, PublicAffairs = c.PublicAffairs! with { EconomicPolicy = policy, EconomicSince = on } };
        var areas = world.Regions.ToBuilder();
        for (var i = 0; i < areas.Count; i++)
            if (areas[i].Accounts is { } a)
                areas[i] = areas[i] with { Accounts = a with { HouseholdSavings = 0 } };
        var blocked = engine.SettleProduction(world, index, state, on, areas, false);
        Assert.Equal(c.Institutions!.Practice.Ownership, blocked.Institutions!.Practice.Ownership);
        var closed = engine.SettleProduction(world, index, state, on, world.Regions.ToBuilder(), false);
        var result = closed.PublicAffairs!.Production!;
        Assert.True(result.EquityPurchases < 0);
        Assert.Equal(c.Budget!.Cash - result.EquityPurchases, closed.Budget!.Cash, 7);
        Assert.True(result.Aggregate.Industry.Cooperative > c.Institutions.Practice.Ownership.Industry.Cooperative);
        for (var i = 0; i < result.Sectors.Length; i++)
        {
            var branch = result.Sectors[i];
            Assert.Equal(1, branch.Equity.Total, 9);
            Assert.True(branch.Equity.Private >= c.PublicAffairs!.Production!.Sectors[i].Foreign);
        }
    }

    [Fact]
    public void ProductionOwnershipRestitutionCannotCreateClaims()
    {
        var world = February.Value;
        var engine = new WorldEngine(Scenario);
        var c = world.Countries.Single(x => x.Id == "CZE");
        var index = world.Countries.IndexOf(c);
        var month = world.Date.AddDays(1 - world.Date.Day);
        var regions = world.Regions.ToBuilder();
        var policy = new ProductionPolicy("public", "all", "industry", 90, 90, 20, "none", "seize", 3, false);
        var state = c with { Assembly = null, PublicAffairs = c.PublicAffairs! with { EconomicPolicy = policy, EconomicSince = month } };
        var protectedState = engine.SettleProduction(world, index, state, month, regions, false);
        Assert.All(protectedState.PublicAffairs!.Production!.Sectors, x => Assert.Equal(0, x.Restitutable));
        Assert.Equal(c.Institutions!.Practice.Ownership, protectedState.Institutions!.Practice.Ownership);
        var practice = c.Institutions.Practice;
        state = state with
        {
            Institutions = c.Institutions with
            {
                Practice = practice with { Axes = practice.Axes with { ExecutiveChecks = 25 } }
            }
        };
        var seized = engine.SettleProduction(world, index, state, month, regions, false);
        Assert.All(seized.PublicAffairs!.Production!.Sectors, x => Assert.True(x.Restitutable > 0));
        Assert.True(seized.PublicAffairs.Production.CapitalFlight > 0);
        var restore = seized with
        {
            PublicAffairs = seized.PublicAffairs with
            {
                EconomicPolicy = policy with { Strategy = "restore", Method = "rapid" }
            }
        };
        var returned = engine.SettleProduction(world, index, restore, month.AddMonths(1), regions, false);
        Assert.True(returned.PublicAffairs!.Production!.Sectors[0].Restitutable <
            seized.PublicAffairs.Production.Sectors[0].Restitutable);
        // Resistance slows the first instalment. Continue after the claim is
        // exhausted to verify that no other public assets can be returned.
        for (var m = 2; m <= 5; m++)
            returned = engine.SettleProduction(world, index, returned, month.AddMonths(m), regions, false);
        Assert.All(returned.PublicAffairs!.Production!.Sectors, x => Assert.Equal(0, x.Restitutable, 8));
        Assert.Equal(c.Institutions!.Practice.Ownership.Industry.Public, returned.Institutions!.Practice.Ownership.Industry.Public, 8);
    }
}
