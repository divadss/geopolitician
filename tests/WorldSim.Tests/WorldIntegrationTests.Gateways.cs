using System.Collections.Immutable;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void OverseasRoadTransferWaitsForMarchCapacityAndCannotSkipClosedRegions()
    {
        var world = February.Value;
        var state = world.Security!;
        var governments = world.Countries.ToDictionary(c => c.Id);
        var region = Scenario.Countries.Single(c => c.Id == "USA").Regions.MaxBy(r => r.Population)!.Id;
        var day = new MovementDay(Scenario, state, governments, world.Date, null, null);
        day.BeginMarches(world.Regions);
        var board = day.Marches!;
        var capacity = board.Capacity(region);
        Assert.True(capacity > 200);
        board.Passage(region, capacity - 100);
        Assert.Equal(2, OverseasCalendar.AdvanceTransfer(2, [region, region], 200, day));
        Assert.Equal(1, OverseasCalendar.AdvanceTransfer(2, [region, region], 100, day));
        Assert.Equal(capacity, board.Occupied(region), 5);
        var closed = new MovementDay(Scenario, state with { BufferRegions = [region] }, governments, world.Date, null, null);
        Assert.Equal(1, OverseasCalendar.AdvanceTransfer(1, [region], 10, closed));
        Assert.Equal(2, OverseasCalendar.AdvanceTransfer(3, [region], 10, closed));
    }

    [Fact]
    public void OverseasPerimeterNeedsTimeSupplyAndSeaAccessAndPreservesSmallStateLimit()
    {
        Assert.Equal(0, OverseasCalendar.BeachWave(5000, 700, 5000, 2000, 14, -.5, 1));
        var escorted = OverseasCalendar.BeachWave(5000, 700, 5000, 2000, 14, -.35, 1);
        Assert.InRange(escorted, 1, OverseasCalendar.BeachWave(5000, 700, 5000, 2000, 14, 0, 1) - 1);
        Assert.Equal(5000, OverseasCalendar.Perimeter(5000, 7, 1, 1, false));
        Assert.Equal(5000, OverseasCalendar.Perimeter(5000, 90, .4, 1, false));
        Assert.Equal(5000, OverseasCalendar.Perimeter(5000, 90, 1, -1, false));
        Assert.Equal(5000, OverseasCalendar.Perimeter(5000, 90, 1, 1, true));
        Assert.InRange(OverseasCalendar.Perimeter(5000, 90, 1, .2, false), 6000, 12500);
    }

    [Fact]
    public void OverseasDefeatIsReassessedOnlyAfterRegroupingAndWithNoOtherFront()
    {
        var engine = new WorldEngine(Scenario);
        var world = engine.Declare(engine.Create(), "RUS", "USA", null);
        var war = WorldEngine.Pair(Scenario, world.Security!, "RUS", "USA")!;
        var end = world.Date.AddDays(60);
        var defeat = new BattleState("beach", "US-AK", "USA", world.Date,
            war.SideA == "RUS" ? -100 : 100, 60, 0, 0, [0], ClosedOn: end);
        var campaign = new OverseasCampaign("convoy", "USA", ["RUS"], [], [])
        { LandingDays = 60, Theatre = new("US-AK") };
        var closed = war with { Battles = [defeat], Campaign = campaign };
        Assert.False(WarEffort.Stranded(closed, end.AddDays(89)));
        Assert.True(WarEffort.Stranded(closed, end.AddDays(90)));
        Assert.False(WarEffort.Stranded(closed with { Campaign = campaign with { Theatre = new("US-WA") } }, end.AddDays(90)));
        Assert.False(WarEffort.Stranded(closed with
        {
            Battles = [defeat, defeat with
            { Id = "other", RegionId = "US-WA", ClosedOn = null }]
        }, end.AddDays(90)));
    }

    [Fact]
    public void ReceivingTerminalKeepsThePreviousRoadUnlessStalledAndBreaksTiesStably()
    {
        var today = new DateOnly(2000, 3, 5);
        var lift = new OverseasLift("port", "origin", 0, 0, 2)
        {
            ReceivingTerminal = "Z",
            Onward = ["road"],
            OrderedOn = today.AddDays(-13)
        };
        static OverseasCalendar.Gateway Choice(string id, string road, double cost) =>
            new(new(id, id, "port", "coast", 0, 0, new(1, 1, 1)), "host", [road], cost);
        var continuing = Choice("Z", "road", 10);
        var alternative = Choice("A", "first", 3);
        var arrivals = new OverseasCalendar.Arrival(lift, today);
        arrivals.Offer(Choice("Z", "different", 1));
        arrivals.Offer(continuing);
        arrivals.Offer(alternative);
        Assert.Equal(continuing, arrivals.Best);
        var stalled = new OverseasCalendar.Arrival(lift, today.AddDays(1));
        stalled.Offer(Choice("B", "road", 3));
        stalled.Offer(alternative);
        stalled.Offer(Choice("A", "second", 3));
        stalled.Offer(continuing with { Cost = 1 });
        Assert.Equal(alternative, stalled.Best);
    }

    [Fact]
    public void OverseasAirAndSeaCanShareAnAlliedHubButNeedAnOpenRoadAndPermission()
    {
        var engine = new WorldEngine(Scenario);
        var world = engine.Declare(engine.Create(), "RUS", "USA", null);
        var state = world.Security!;
        var governments = world.Countries.ToDictionary(c => c.Id);
        var country = Scenario.Countries.Single(c => c.Id == "GBR");
        var regions = country.Regions.OrderByDescending(r => r.Population).Take(3).ToArray();
        var hub = regions[0].Id;
        var road = regions[1].Id;
        var goal = regions[2].Id;
        var force = state.Defense.Single(f => f.CountryId == "USA");
        var origin = ArmyFormations.For(force.Composition!).Where(g => g.Branch == MilitaryBranch.Land &&
            g.RegionId == g.Home && g.Mission == null && g.DetachmentOf == null).MaxBy(g => g.Personnel)!.Home;
        var net = new FormationNetwork([new(hub, road), new(road, goal)], Ports: [hub, origin]);
        CivilTerminal Terminal(string mode) => new(mode, mode, mode, hub, 0, 0, new(200000, 1, 1));
        var scenario = Scenario with
        {
            Security = Scenario.Security! with { FormationNetwork = net },
            CivilTransport = new([Terminal("airport"), Terminal("port"),
                Terminal("airport") with { Id = "air-origin", RegionId = origin },
                Terminal("port") with { Id = "sea-origin", RegionId = origin }], [], null)
        };
        var calendar = new OverseasCalendar(scenario);
        var agreement = new StationAgreement("USA", "GBR", hub, world.Date, world.Date, "Test", null, 80, 0);
        var authorized = state with { Stations = state.Stations! with { Agreements = [agreement] } };
        var request = new FormationFront("trial", goal, "USA", .2, false, true, Opponent: "RUS");
        // Host authorization covers staging. It cannot grant entry into an
        // unrelated country's battle. Use a real common war for the final leg.
        var war = WorldEngine.Pair(scenario, state, "RUS", "USA")!;
        var battle = new BattleState("trial", goal, "GBR", world.Date, 0, 0, 0, 0, [0], Dynamic: true);
        var allied = war with
        {
            WarSince = world.Date,
            PeaceOn = null,
            Battles = [battle],
            Partners = [new("GBR", "USA", "USA", world.Date, "Test", false)]
        };
        MovementDay Day(SecurityState input) => new(scenario, input, governments, world.Date, null, null);
        Assert.Empty(calendar.Gateways("USA", request, Day(authorized)));
        var active = authorized with { Disputes = state.Disputes.Replace(war, allied) };
        var entries = calendar.Gateways("USA", request, Day(active)).ToArray();
        Assert.Equal(2, entries.Length);
        Assert.All(entries, e =>
        {
            Assert.Equal(hub, e.Road[0]);
            Assert.Equal(road, e.Road[^1]);
            Assert.Equal("GBR", e.Host);
        });
        var departures = Day(active);
        var arrivals = calendar.Gateways("USA", request, departures).ToArray();
        var airport = arrivals.Single(e => e.Terminal.Mode == "airport");
        var port = arrivals.Single(e => e.Terminal.Mode == "port");
        Assert.True(departures.Load(airport.Terminal, int.MaxValue, "flight") > 0);
        var revised = calendar.Gateways("USA", request, departures).ToArray();
        Assert.True(revised.Single(e => e.Terminal.Mode == "airport").Cost > airport.Cost);
        Assert.Equal(port.Cost, revised.Single(e => e.Terminal.Mode == "port").Cost);
        Assert.Empty(calendar.Gateways("USA", request with { BattleId = "unrelated" }, departures));
        Assert.Equal(2, calendar.Gateways("USA", request, departures).Count());
        Assert.Empty(calendar.Gateways("USA", request, Day(active with { BufferRegions = [road] })));
        Assert.Empty(calendar.Gateways("USA", request, Day(active with { BufferRegions = [hub] })));
        // The intermediate host can differ from both the port and front.
        // A pact makes transit possible but must not bypass a closed border.
        var transit = Scenario.Countries.Single(c => c.Id == "FRA").Regions.MaxBy(r => r.Population)!.Id;
        var link = new FormationNetwork([new(hub, transit), new(transit, goal)], Ports: [hub, origin], DistanceScale: .001);
        var corridor = new OverseasCalendar(scenario with { Security = scenario.Security! with { FormationNetwork = link } });
        var mixed = corridor.Gateways("USA", request, Day(active)).ToArray();
        Assert.Equal(2, mixed.Length);
        Assert.All(mixed, e => Assert.Contains(transit, e.Road));
        var morning = Day(active);
        morning.BeginMarches(null);
        var before = corridor.Gateways("USA", request, morning).First().Cost;
        Assert.Equal(before, corridor.Gateways("USA", request, morning).First().Cost);
        morning.Marches!.Book(new("column", hub, MilitaryBranch.Land, 5000),
            new(transit, world.Date.AddDays(1), "move", Route: [hub, transit], LegArrivalDays: [0, 1]));
        var after = corridor.Gateways("USA", request, morning).First().Cost;
        Assert.True(after > before);
        Assert.Equal(after, corridor.Gateways("USA", request, morning).First().Cost);
        morning.BeginMarches(null);
        Assert.Equal(before, corridor.Gateways("USA", request, morning).First().Cost);
        Assert.Empty(corridor.Gateways("USA", request, Day(active with { BufferRegions = [transit] })));
        var denied = active with
        {
            Disputes = active.Disputes.Replace(allied, allied with
            { Partners = (allied.Partners ?? []).Add(new("FRA", "RUS", "RUS", world.Date, "Test", true)) })
        };
        Assert.Empty(corridor.Gateways("USA", request, Day(denied)));
        var revoked = active with { Disputes = active.Disputes.Replace(allied, allied with { Partners = [] }) };
        Assert.Empty(calendar.Gateways("USA", request, Day(revoked)));

        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var policy = scenario.Security!.Defense.Single(f => f.CountryId == "USA").Logistics!;
        var initial = ArmyFormations.For(force.Composition!).Sum(g => g.Personnel);
        var usedRoad = false;
        var aheadOfEquipment = false;
        for (var i = 0; i < 60; i++)
        {
            var day = new MovementDay(scenario, active, governments, world.Date.AddDays(i), null, null);
            day.BeginMarches(world.Regions);
            force = calendar.Move(force, [], day, policy, true, day.Date, events, [request]);
            var roster = ArmyFormations.For(force.Composition!);
            Assert.Equal(initial, roster.Sum(g => g.Personnel));
            Assert.All(day.Reservations.Values, r => Assert.InRange(r.Share, 0, .25));
            var flight = roster.First(g => g.Mission?.BattleId == "air/trial").Mission!.Lift!;
            Assert.Equal("airport", flight.ReceivingTerminal);
            Assert.Equal("sea-origin", flight.Freight!.Terminal);
            Assert.Equal("port", flight.Freight.ReceivingTerminal);
            Assert.Equal(hub, flight.Onward!.Value[0]);
            usedRoad |= day.Marches!.Occupied(road) > 0;
            aheadOfEquipment |= flight.Arrived && !flight.Equipped;
            if (!flight.Equipped) continue;
            Assert.True(usedRoad);
            Assert.True(aheadOfEquipment);
            var recall = new MovementDay(scenario, revoked, governments, day.Date.AddDays(1), null, null);
            var next = calendar.Move(force, [], recall, policy, true, recall.Date, events, [request]);
            Assert.DoesNotContain(ArmyFormations.For(next.Composition!), g => g.Mission?.Lift?.LandingBattle == "trial");
            return;
        }
        Assert.Fail("Allied airlift and its sea freight did not complete their road transfer.");
    }
}
