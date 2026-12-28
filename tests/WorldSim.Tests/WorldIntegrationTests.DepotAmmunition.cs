using System.Collections.Immutable;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Theory]
    [InlineData("FRA")]
    [InlineData("IND")]
    public void AmmunitionEvacuationMovesOnlyOpeningSurplusWithinRemainingPaidFreight(string owner)
    {
        var world = February.Value;
        var date = world.Date;
        var force = world.Security!.Defense.Single(f => f.CountryId == owner);
        var opening = default(FieldCargo).WithRounds(new(5, 0, 0, 0, 0));
        var fresh = default(FieldCargo).WithRounds(new(0, 1, 0, 0, 0));
        var issued = default(FieldCargo).WithRounds(new(1, 0, 0, 0, 0));
        var front = CampaignModel.Consume(opening, fresh, default, issued, default, default, 0);
        var rear = CampaignModel.Consume(default, default, default, default, default, default, 0);
        var supply = new DeploymentSupply([
            new RegionalDeploymentSupply("front", 500, 1, 0, null) { Warehouse = front },
            new RegionalDeploymentSupply("paused", 100, 1, 0, date.AddDays(1)) { Warehouse = rear },
            new RegionalDeploymentSupply("rear", 100, 1, 0, null) { Warehouse = rear }
        ], 0)
        { IssuedOn = date, SpareFreightTons = .5 };
        var book = WarProduction.Start(force, Scenario.Security!, date.AddDays(1));
        var state = world.Security with { Defense = [force with { Sustainment = book, DeploymentSupply = supply }] };
        var reports = ImmutableArray.CreateBuilder<DepotReport>();
        DepotThreat threat = new(owner, "front", "enemy", "war", false, .5, 1, ["absent", "paused", "rear"]);
        Assert.Same(state, AmmunitionLedger.EvacuateStores(Scenario, state, [threat], date.AddDays(1), reports));
        Assert.Same(state, AmmunitionLedger.EvacuateStores(Scenario, state, [threat with { Destinations = [] }], date, reports));
        var next = AmmunitionLedger.EvacuateStores(Scenario, state, [threat], date, reports);
        var report = Assert.Single(reports);
        Assert.Equal("rear", report.Destination);
        Assert.Equal(new AmmunitionLoad(.5, 0, 0, 0, 0), report.Evacuated);
        var actual = Assert.Single(next.Defense);
        Assert.Same(book, actual.Sustainment);
        var moved = actual.DeploymentSupply!;
        Assert.Equal(AmmunitionLedger.Reserved(supply), AmmunitionLedger.Reserved(moved));
        Assert.Equal(front.Stock.Rounds.Minus(report.Evacuated), moved.At("front")!.Warehouse!.Stock.Rounds);
        Assert.Equal(default, moved.At("rear")!.Warehouse!.Stock.Rounds);
        Assert.Equal(report.Evacuated, Assert.Single(moved.Transfers!.Value).Rounds);
        Assert.Equal(report.Evacuated, AmmunitionBalance.Read(Scenario.Security, actual, date)!.InTransit);
        Assert.Same(rear, moved.At("paused")!.Warehouse);
        Assert.True(moved.AccruedCost > 0);
        Assert.Equal(0, moved.SpareFreightTons);
        Assert.Same(next, AmmunitionLedger.EvacuateStores(Scenario, next, [threat], date, reports));
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(.5, false)]
    [InlineData(1, false)]
    [InlineData(0, true)]
    public void AmmunitionDepotFallSettlesOnceAfterRaidAndUnusedIssue(double readiness, bool full)
    {
        var world = February.Value;
        var day = world.Date;
        var rules = Scenario.Security!;
        var defender = world.Security!.Defense.Single(f => f.CountryId == "IND") with { ApprovedMonthlyBudget = 0 };
        var victor = world.Security.Defense.Single(f => f.CountryId == "FRA") with { ApprovedMonthlyBudget = 0 };
        var opening = WarProduction.Start(defender, rules, day);
        var enemy = WarProduction.Start(victor, rules, day);
        enemy = enemy with { Stock = full ? enemy.Target : default, Capacity = null };
        var goods = default(FieldCargo).WithRounds(new(8, 2, 2, 0, 2));
        var queue = new FreightShipment(day.AddDays(1), goods);
        var depot = CampaignModel.Consume(goods, default, default, goods.Scale(.5), default, default, 0, [queue]);
        var (damaged, lost) = ConflictRecoveryCalendar.RaidStores(depot, StrikeTarget.Depot, "area", day, .5);
        var row = new RegionalDeploymentSupply("area", 100, 1, 0, null) { Warehouse = damaged };
        var contact = new AirContact("war", "IND", StrikeTarget.Depot, "area", null, day, 1, "FRA");
        var raid = new StrategicIncidentRecord(new("report", day, "war", "FRA", "area", StrategicIncidentKind.Bombardment), "report")
        { Mission = new(contact, StrikePlatform.Bomber, "base", 0, false, false, 1, 1) { Supplies = lost } };
        var state = world.Security with
        {
            Defense = [defender with { Sustainment = opening, DeploymentSupply = new([row], 0) { IssuedOn = day } },
                victor with { Sustainment = enemy, DeploymentSupply = null }],
            Disputes = [],
            BattleUpdates = [],
            StrategicHistory = [raid]
        };
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var settled = WarProduction.Close(Scenario, state, day, events);
        var reports = ImmutableArray.CreateBuilder<DepotReport>();
        DepotThreat threat = new("IND", "area", "FRA", "war", true, 1, readiness, []);
        var next = AmmunitionLedger.EvacuateStores(Scenario, settled, [threat], day, reports);
        var report = Assert.Single(reports);
        var remainder = goods.Rounds.Minus(lost.Rounds);
        Assert.Equal(remainder.Scale(readiness), report.Destroyed);
        Assert.Equal(default, report.Captured);
        Assert.Equal(readiness < 1, report.Pending.Tons > 1e-8);
        Assert.Equal(remainder.Tons, report.Destroyed.Tons + report.Pending.Tons + report.Abandoned.Tons, 8);
        var after = next.Defense[0];
        Assert.Equal(goods.Rounds, after.Sustainment!.LostToday);
        Assert.Equal(goods.Rounds, after.Sustainment.TotalLost);
        Assert.Equal(opening.Stock.SmallArms - goods.Rounds.SmallArms, after.Sustainment.Stock.SmallArms, 8);
        Assert.Equal(goods.Rounds, AmmunitionLedger.Reserved(after.DeploymentSupply));
        Assert.Equal(queue, Assert.Single(after.DeploymentSupply!.At("area")!.Warehouse!.OnRoute));
        var plan = CampaignCapacityModel.Requirements(rules.EquipmentEstimates!["FRA"]);
        var before = AmmunitionLedger.National(settled.Defense[1].Sustainment!, plan);
        Assert.Equal(before, AmmunitionLedger.National(next.Defense[1].Sustainment!, plan));
        Assert.Same(next, AmmunitionLedger.EvacuateStores(Scenario, next, [threat], day, reports));
        Assert.Single(reports);
        var inspected = next with { Occupations = [new("area", "IND", "FRA", "war", "war", "battle", day)] };
        for (var n = 1; n <= 6; n++)
            inspected = AmmunitionLedger.Inspect(Scenario, inspected, day.AddDays(n), reports);
        var credit = AmmunitionLedger.National(inspected.Defense[1].Sustainment!, plan).Minus(before);
        Assert.Equal(readiness < 1 && !full, credit.Tons > 1e-8);
        Assert.Equal(credit.Tons, reports.Sum(x => x.Captured.Tons), 8);
        if (credit.Tons > 1e-8) Assert.Equal("Released", Assert.Single(reports, r => r.Captured.Tons > 0).Stage);
        var tomorrow = WarProduction.Close(Scenario, next, day.AddDays(1), events);
        Assert.Equal(default, tomorrow.Defense[0].Sustainment!.LostToday);
        Assert.Equal(goods.Rounds, tomorrow.Defense[0].Sustainment!.TotalLost);
    }

    [Theory]
    [InlineData(.5, 1, true)]
    [InlineData(.3, 1, false)]
    [InlineData(.5, 2, false)]
    public void AmmunitionEvacuationLimitsNewDeliveriesOnlyWhileTheFrontIsNear(double pressure, int daysAgo, bool limit)
    {
        var world = February.Value;
        var day = world.Date.AddDays(2);
        var state = NuclearWar("CZE", "FRA");
        var area = Scenario.Countries.Single(c => c.Id == "CZE").Regions[0].Id;
        var force = state.Defense.Single(f => f.CountryId == "CZE");
        var side = SuppliedLine();
        var battle = new BattleState("active", area, "CZE", world.Date, 0, 2, 0, 0, [])
        {
            Line = new(day.AddDays(-1), "Holding", 0, 40, .1, 1, .2, 1, side, side, [new(1 - pressure, pressure, 0, 0)], 0, 0, 0)
        };
        state = state with
        {
            Occupations = [],
            Disputes = [state.Disputes[0] with { Battles = [battle] }],
            DepotReports = [new("move", day.AddDays(-daysAgo), "CZE", area, "FRA", "rear", Evacuated: new(1, 0, 0, 0, 0))]
        };
        var traffic = new MovementDay(Scenario, state, world.Countries.ToDictionary(c => c.Id), day, null, null);
        var result = CampaignFreight.Supply(force, new() { [area] = 1000 },
            Array.Empty<ArmyFormation>().ToLookup(g => g.Mission!.RegionId), [], [], traffic, 100000, _ => 1, out _);
        var served = result[area];
        Assert.True(served.Demand.Ammunition > 0);
        Assert.Equal(served.Demand.Ammunition * (limit ? 1 : 1.25), served.Incoming.Ammunition, 8);
    }

    [Fact]
    public void AmmunitionDepotSurvivesFinalWithdrawalWithoutResupplyUnderOccupation()
    {
        var world = February.Value;
        var day = world.Date.AddDays(1);
        var state = NuclearWar("CZE", "FRA");
        var force = state.Defense.Single(f => f.CountryId == "CZE");
        var regions = Scenario.Countries.Single(c => c.Id == "CZE").Regions;
        var area = regions[0].Id;
        var war = state.Disputes[0] with
        {
            Battles = [new("closed", area, "CZE", day.AddDays(-3), -100, 3, 0, 0, [], ClosedOn: day.AddDays(-1))]
        };
        state = state with { Disputes = [war], Occupations = [], BattleUpdates = [], StrategicHistory = [] };
        var goods = default(FieldCargo).WithRounds(new(2, 0, 0, 0, 0));
        var depot = CampaignModel.Consume(goods, default, default, default, default, default, 0, [new(day.AddDays(2), goods)]);
        var row = new RegionalDeploymentSupply(area, 0, 1, 0, null) { Warehouse = depot };
        var abandoned = force with
        {
            Composition = force.Composition! with { Formations = [] },
            Deployment = null,
            DeploymentSupply = new([row], 0)
        };
        var nations = world.Countries.ToDictionary(c => c.Id);
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var logistics = Scenario.Security!.Defense.Single(f => f.CountryId == "CZE").Logistics!;
        var open = state with { Disputes = [war with { Battles = [war.Battles[0] with { ClosedOn = null, Score = -95 }] }] };
        var lastBattle = DeploymentLogistics.Advance(abandoned, logistics, null, day.AddDays(-1), events,
            traffic: new(Scenario, open, nations, day.AddDays(-1), null, null));
        Assert.Equal(goods, lastBattle.DeploymentSupply!.At(area)!.Warehouse!.Stock);
        var before = DeploymentLogistics.Advance(lastBattle, logistics, null, day, events,
            traffic: new(Scenario, state, nations, day, null, null));
        Assert.Equal(goods, before.DeploymentSupply!.At(area)!.Warehouse!.Stock);
        var occupied = state with
        {
            Occupations = [new(area, "CZE", "FRA", war.Id, "current", "closed", day)],
            Defense = [before, state.Defense.Single(f => f.CountryId == "FRA")]
        };
        var threats = DepotSecurity.Assess(Scenario, occupied, day, null);
        Assert.True(Assert.Single(threats).Overrun);
        var settled = WarProduction.Close(Scenario, occupied, day, events);
        var reports = ImmutableArray.CreateBuilder<DepotReport>();
        var captured = AmmunitionLedger.EvacuateStores(Scenario, settled, threats, day, reports);
        Assert.Equal(0, Assert.Single(reports).Destroyed.Tons);
        var unit = new ArmyFormation("return", regions[1].Id, MilitaryBranch.Land, 300, Mission: new("closed", area, true));
        var remnant = captured.Defense[0] with
        {
            Deployment = new(0, 0, 0, 0, []),
            Composition = force.Composition! with { Formations = [unit] }
        };
        var tomorrow = day.AddDays(1);
        var final = DeploymentLogistics.Advance(remnant, logistics, null, tomorrow, events,
            traffic: new(Scenario, captured, nations, tomorrow, null, null));
        var held = final.DeploymentSupply!.At(area)!.Warehouse!;
        Assert.Equal(0, held.Stock.Tons + held.Incoming.Tons + held.Received.Tons);
        Assert.Equal(goods, Assert.Single(held.OnRoute).Cargo);
        Assert.Empty(DepotSecurity.Assess(Scenario, captured, tomorrow, null));
    }
}
