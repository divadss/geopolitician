using System.Collections.Immutable;
using System.Text.Json;
using WorldSim.Application;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Theory]
    [InlineData("FRA", false)]
    [InlineData("IND", true)]
    public void DepotEvacuationUsesOnlyConnectedFriendlyRearAndCurrentContact(string owner, bool reverse)
    {
        var date = February.Value.Date;
        var state = WarheadDepots(owner);
        var stores = state.NuclearAffairs!.Countries[owner].Doctrine!.Inventory!.Stores;
        var source = stores[0].RegionId;
        var rear = stores[1].RegionId;
        var farther = stores[2].RegionId;
        var island = stores[3].RegionId;
        var foreign = state.NuclearAffairs.Countries["PAK"].Doctrine!.Inventory!.Stores[0].RegionId;
        var network = new FormationNetwork([new(source, rear), new(rear, source), new(rear, farther),
            new(source, island, SeaCrossing: true), new(source, foreign)]);
        var scenario = Scenario with { Security = Scenario.Security! with { FormationNetwork = network } };
        var line = new FieldFront(date, "Advance", 0, 20, 0, 1, .2, .5, SuppliedLine(), SuppliedLine(),
            [reverse ? new(.6, .3, 0, 0) : new(.3, .6, 0, 0)], 0, 0, 0);
        var battle = new BattleState("sector", source, owner, date, 0, 1, 0, 0, []) { Line = line };
        var war = new DisputeState("war", "", reverse ? "PAK" : owner, reverse ? owner : "PAK", "", "",
            0, 0, date, null, null, "", [battle]);
        state = state with
        {
            Disputes = [war],
            Defense = [.. state.Defense.Select(f => f.CountryId == owner ? f with { Readiness = 80, Governance = null } : f)]
        };
        var countries = February.Value.Countries.ToDictionary(c => c.Id);
        ImmutableArray<DepotThreat> Assess(SecurityState snapshot) => DepotSecurity.Assess(scenario, snapshot, date,
            new(scenario, snapshot, countries, date, null, null));
        var threat = Assert.Single(Assess(state));
        Assert.Equal((owner, "PAK", false, .6, .8), (threat.Owner, threat.Enemy, threat.Overrun, threat.Pressure, threat.Readiness));
        Assert.Equal([rear], threat.Destinations.ToArray());
        Assert.Equal([rear, farther], threat.WarheadDestinations.ToArray());
        Assert.Empty(Assess(state with { ContestedControl = [new(rear, date, [])] }));
        Assert.Empty(Assess(state with { Occupations = [new(rear, owner, "PAK", war.Id, war.Id, "rear", date.AddDays(-1))] }));
        Assert.Empty(Assess(state with { BufferRegions = [rear] }));
        Assert.Empty(Assess(state with { Disputes = [war with { PeaceOn = date }] }));
        // The second front rules out the original destination. Its own store
        // can still withdraw to the third region, but cannot relay the first.
        var second = battle with { Id = "rear", RegionId = rear };
        var isolated = Assert.Single(Assess(state with { Disputes = [war with { Battles = [battle, second] }] }));
        Assert.Equal(rear, isolated.RegionId);
        Assert.Equal([farther], isolated.WarheadDestinations.ToArray());
        foreach (var invalid in new[]
        {
            line with { On = date.AddDays(-1) }, line with { LimitedTheatre = true },
            line with { Sectors = [new(.3, .3, 0, 0)] },
            line with { Sectors = [reverse ? new(.8, .2, 0, 0) : new(.2, .8, 0, 0)] }
        })
            Assert.Empty(Assess(state with { Disputes = [war with { Battles = [battle with { Line = invalid }] }] }));
    }

    [Fact]
    public void DepotOverrunRequiresANewUndisputedOccupationAndPriorWarningForDisposal()
    {
        var date = Scenario.Start.AddDays(10);
        var yesterday = date.AddDays(-1);
        var battle = new BattleState("local", "R", "D", date.AddDays(-7), 100, 7, 0, 80, [100],
            ClosedOn: yesterday, LocalParties: new("C", "D"))
        {
            Line = new(yesterday, "Consolidation", 0, 10, .1, 1, 0, 0, SuppliedLine(), SuppliedLine(),
                [new(1, 0, 0, 0)], 0, 0, 0),
            Track = [new(yesterday, 1, 0, 10, 0)]
        };
        var war = new DisputeState("w", "war", "A", "B", "", "", 0, 0, date.AddDays(-8), null, null, "", [battle],
            Partners: [new("C", "A", "A", date.AddDays(-7), "", true), new("D", "B", "B", date.AddDays(-7), "", false)]);
        var control = new TerritorialControl(new Dictionary<string, string> { ["R"] = "D" },
            new Dictionary<string, DisputeDefinition> { ["w"] = new("w", "war", "A", "B", "", "", 0, 0, null, []) });
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var next = control.Advance(new([new("D", 10, 0, 0, 75)], [war]), date, events);
        ImmutableArray<DepotThreat> Assess(SecurityState state) => DepotSecurity.Assess(Scenario, state, date, null);
        var fall = Assert.Single(Assess(next));
        Assert.Equal(("D", "C", true, 0d), (fall.Owner, fall.Enemy, fall.Overrun, fall.Readiness));
        var warned = battle with { Track = [new(yesterday.AddDays(-1), .65, .25, 10, 10), .. battle.Track!.Value] };
        Assert.Equal(.25, Assert.Single(Assess(next with { Disputes = [war with { Battles = [warned] }] })).Readiness);
        Assert.Empty(Assess(next with { ContestedControl = [new("R", date, [])] }));
        Assert.Empty(Assess(next with { Disputes = [war with { PeaceOn = date }] }));
        Assert.Empty(Assess(next with { Occupations = [], Administration = [new("R", "D", "C", "D", "agreement", date, "")] }));
        Assert.Empty(DepotSecurity.Assess(Scenario, next, date.AddDays(1), null));

        var report = fall.Report(date, false) with { Captured = new(4, 0, 0, 1, 0) };
        var reports = ImmutableArray.CreateBuilder<DepotReport>();
        reports.Add(report);
        var recorded = DepotSecurity.Record(next, date, reports, events);
        Assert.Empty(Assess(recorded));
        var notice = Assert.Single(events, e => e.Type == "depot_overrun");
        Assert.Equal(Assert.Single(events, e => e.Type == "region_occupied").Id, notice.CauseId);
        Assert.Equal(("D", "C"), (notice.CountryId, notice.PartnerCountryId));
        var restored = JsonSerializer.Deserialize<SecurityState>(JsonSerializer.Serialize(recorded))!;
        Assert.Empty(Assess(restored));
        Assert.Null(StrategicSituation.Read(restored, yesterday));
        Assert.Equal(report, Assert.Single(StrategicSituation.Read(restored, date.AddDays(6))!.DepotReports));
        Assert.Null(StrategicSituation.Read(restored, date.AddDays(7)));
        Assert.Null(DepotSecurity.Record(restored, date.AddDays(7), null, events).DepotReports);
    }

    [Fact]
    public void DepotFallDuringWorldDayAccountsForBothStoresOnlyOnce()
    {
        var world = February.Value;
        var date = world.Date.AddDays(1);
        var state = WarheadDepots("FRA");
        var region = state.NuclearAffairs!.Countries["FRA"].Doctrine!.Inventory!.Stores[0].RegionId;
        var closed = new BattleState("depot", region, "FRA", date.AddDays(-6), -100, 6, 0, 0, [-100], ClosedOn: world.Date)
        {
            Line = new(world.Date, "Consolidation", 0, 10, .1, 1, 0, 0, SuppliedLine(), SuppliedLine(),
                [new(0, 1, 0, 0)], 0, 0, 0),
            Track = [new(date.AddDays(-3), .3, .6, 10, 10), new(date.AddDays(-2), .2, .7, 5, 10), new(world.Date, 0, 1, 0, 10)]
        };
        var war = state.Disputes[0] with { WarSince = closed.OpenedOn, Battles = [closed] };
        var rules = Scenario.Security! with
        {
            Disputes = Scenario.Security.Disputes.Add(new(war.Id, "Depot", war.SideA, war.SideB, "", "",
                0, 0, war.WarSince, [new(region, .1, .1)]))
        };
        var scenario = Scenario with { Security = rules };
        var cargo = default(FieldCargo).WithRounds(new(20, 0, 0, 0, 0));
        var row = new RegionalDeploymentSupply(region, 0, 0, 0, null)
        { Warehouse = new(cargo, default, default, default, default, default, 0, 0) };
        state = state with
        {
            Disputes = world.Security!.Disputes.Add(war),
            Defense = [.. state.Defense.Select(f => f.CountryId == war.SideA
                ? f with { DeploymentSupply = new([row], 0), Readiness = 75 } : f)]
        };
        var simulator = new SecuritySimulation(scenario, rules);
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        SecurityState Advance(SecurityState current, DateOnly on) => simulator.Advance(current, world.Countries, on,
            events, world.Migration, world.Regions, world.CivilTransport, world.Currencies, world.Constitution);
        var next = Advance(state, date);
        var reports = (next.DepotReports ?? []).Where(r => r.RegionId == region).ToArray();
        Assert.Equal(2, reports.Length);
        var conventional = Assert.Single(reports, r => r.Destroyed.Tons > 0);
        Assert.Equal(20, conventional.Destroyed.Tons + conventional.Pending.Tons + conventional.Abandoned.Tons, 6);
        Assert.True(conventional.Pending.Tons > 0);
        Assert.Equal(0, conventional.Captured.Tons);
        var nuclear = Assert.Single(reports, r => r.Disabled > 0);
        Assert.Equal(8, nuclear.Disabled + nuclear.Blocked);
        Assert.True(nuclear.Blocked > 0);
        Assert.Equal(2, events.Count(e => e.Type == "depot_overrun" && e.RegionId == region));
        var later = Advance(next, date.AddDays(1));
        Assert.Equal(reports, (later.DepotReports ?? []).Where(r => r.RegionId == region).ToArray());
        Assert.Equal(2, events.Count(e => e.Type == "depot_overrun" && e.RegionId == region));
    }
}
