using System.Collections.Immutable;
using System.Text.Json;
using WorldSim.Core;
using WorldSim.Data;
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
        Assert.Equal((2, 0d), OverseasCalendar.AdvanceTransfer(2, [region, region], 200, day));
        Assert.Equal((1, 0d), OverseasCalendar.AdvanceTransfer(2, [region, region], 100, day));
        Assert.Equal(capacity, board.Occupied(region), 5);
        var closed = new MovementDay(Scenario, state with { BufferRegions = [region] }, governments, world.Date, null, null);
        Assert.Equal((1, 0d), OverseasCalendar.AdvanceTransfer(1, [region], 10, closed));
        Assert.Equal((2, 0d), OverseasCalendar.AdvanceTransfer(3, [region], 10, closed));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OverdueTransfersGetARoadSlotEvenWhenMarchesAreProcessedFirst(bool cached)
    {
        var world = February.Value;
        var security = world.Security!;
        var governments = world.Countries.ToDictionary(c => c.Id);
        var region = Scenario.Countries.SelectMany(c => c.Regions).MaxBy(r => r.Population)!.Id;
        var date = world.Date;
        var last = date.AddDays(-MarchBoard.QueueDays);
        var force = security.Defense.First(f => f.Composition != null);
        var forecast = cached ? new MarchBoard.Forecast() : null;
        var lift = new OverseasLift("port", "dock", 20, 100, 1) { Onward = [region], AdvancedOn = last };
        MovementDay Road(OverseasLift journey, DateOnly? suppressed = null, DateOnly? rest = null)
        {
            var group = new ArmyFormation("column", region, MilitaryBranch.Land, 80,
                Mission: new("front", region, true, journey))
            { SuppressedUntil = suppressed, RestUntil = rest };
            var army = force with { Composition = force.Composition! with { Formations = [group] } };
            var day = new MovementDay(Scenario, security with { Defense = [army] }, governments, date, null, null);
            day.BeginMarches(world.Regions, forecast);
            return day;
        }

        var queued = Road(lift);
        var board = queued.Marches!;
        var capacity = board.Capacity(region);
        Assert.True(capacity > 200);
        Assert.Equal(capacity - 100, board.Passage(region, capacity), 6);
        Assert.Equal((1, 0d), OverseasCalendar.AdvanceTransfer(1, [region], 50, queued, last: date));
        Assert.Equal((0, 0d), OverseasCalendar.AdvanceTransfer(1, [region], 100, queued, last: last));
        Assert.Equal(capacity, board.Occupied(region), 6);

        var delayedCargo = lift with { Remaining = 0, Freight = new("dock", null, 20, 1) { RoadProgress = .25 } };
        Assert.Equal(capacity - 15, Road(delayedCargo).Marches!.Available(region), 6);
        Assert.Equal(capacity - 15, Road(delayedCargo with { Remaining = 1 }, date).Marches!.Available(region), 6);
        Assert.Equal(capacity, Road(lift, date).Marches!.Available(region));
        Assert.Equal(capacity, Road(lift with { Approach = [region] }, date).Marches!.Available(region));
        Assert.Equal(capacity, Road(lift, rest: date.AddDays(1)).Marches!.Available(region));
        Assert.Equal(capacity - 100, Road(lift, date.AddDays(-1), date).Marches!.Available(region), 6);
        Assert.Equal(capacity, Road(lift with { AdvancedOn = last.AddDays(1) }).Marches!.Available(region));
        Assert.Equal(capacity, Road(lift with { Remaining = 2 }).Marches!.Available(region));
        Assert.Equal(capacity, Road(lift with { Loaded = 99 }).Marches!.Available(region));
        Assert.Equal(capacity, Road(lift with { Returning = true }).Marches!.Available(region));
    }

    [Fact]
    public void OverseasColumnsCanClearABottleneckInStagesWithoutCreditingAnEarlyArrival()
    {
        var world = February.Value;
        var state = world.Security!;
        var governments = world.Countries.ToDictionary(c => c.Id);
        var region = Scenario.Countries.SelectMany(c => c.Regions).MaxBy(r => r.Population)!.Id;
        MovementDay Road(int offset)
        {
            var day = new MovementDay(Scenario, state, governments, world.Date.AddDays(offset), null, null);
            day.BeginMarches(world.Regions);
            return day;
        }
        var first = Road(0);
        var capacity = first.Marches!.Capacity(region);
        Assert.True(capacity > 200);
        var leg = OverseasCalendar.AdvanceTransfer(1, [region], 2 * capacity, first);
        Assert.Equal((1, .5), leg);
        Assert.Equal(capacity, first.Marches.Occupied(region), 6);
        var lift = new OverseasLift("port", "quay", 500, 300, leg.Remaining)
        {
            Onward = [region],
            RoadProgress = leg.Progress,
            Freight = new("dock", null, 500, 1) { RoadProgress = .25 }
        };
        var saved = JsonSerializer.Serialize(lift, ScenarioLoader.JsonOptions);
        var restored = JsonSerializer.Deserialize<OverseasLift>(saved, ScenarioLoader.JsonOptions)!;
        Assert.False(restored.Arrived);
        Assert.Equal(.25, restored.Freight!.RoadProgress);
        var closed = new MovementDay(Scenario, state with { BufferRegions = [region] }, governments,
            world.Date.AddDays(1), null, null);
        Assert.Equal(leg, OverseasCalendar.AdvanceTransfer(1, restored.Onward, 2 * capacity, closed, restored.RoadProgress));
        var last = Road(2);
        Assert.Equal((0, 0d), OverseasCalendar.AdvanceTransfer(1, restored.Onward, 2 * capacity, last, restored.RoadProgress));
        Assert.Equal(capacity, last.Marches!.Occupied(region), 6);

        var congested = Road(3);
        congested.Marches!.Passage(region, capacity - 100);
        var waiting = OverseasCalendar.AdvanceTransfer(2, [region, region], 200, congested, last: world.Date);
        Assert.Equal(2, waiting.Remaining);
        Assert.Equal(.5, waiting.Progress, 6);
        Assert.Equal(capacity, congested.Marches.Occupied(region), 6);
    }

    [Fact]
    public void ReplacementCargoCanChangePortsWithoutMovingLandedTroopsOrExistingShipments()
    {
        var governments = February.Value.Countries.ToDictionary(c => c.Id);
        foreach (var country in Scenario.Countries.Where(c => c.Regions.Length >= 4).Take(2))
        {
            var origin = country.Regions[0].Id;
            var closed = country.Regions[1].Id;
            var open = country.Regions[2].Id;
            var front = country.Regions[3].Id;
            CivilTerminal Port(string region) => new(region, region, "port", region, 0, 0, new(8000, 0, 0));
            var terminals = new[] { Port(origin), Port(closed), Port(open) };
            var scenario = Scenario with { CivilTransport = Scenario.CivilTransport! with { Terminals = [.. terminals] } };
            var calendar = new OverseasCalendar(scenario);
            var day = new MovementDay(scenario, new([], [], BufferRegions: [closed]), governments, scenario.Start, null, null);
            var campaign = new OverseasCampaign("sea/front", country.Id, [], [], [])
            {
                Operation = "Sealift",
                StagingRegion = open,
                LandingBattle = "front",
                Destination = front
            };
            var original = new OverseasLift("port", origin, 0, 1000, 0)
            {
                Onward = [closed],
                ReceivingTerminal = closed,
                VoyageDays = 30,
                LandingBattle = "front"
            };
            var unit = new ArmyFormation("column", origin, MilitaryBranch.Land, 1000,
                Mission: new(campaign.Id, front, true, original));
            var gateway = new OverseasCalendar.Gateway(terminals[2], country.Id, [open, open], 1);
            OverseasLift? Via(OverseasCalendar.Gateway? candidate) =>
                calendar.ResupplyRoute(country.Id, campaign, original, day, candidate);
            Assert.Null(Via(null));
            Assert.Null(Via(gateway with { HasCapacity = false }));
            Assert.Null(Via(gateway with { Road = [open, closed] }));
            var replacement = Assert.IsType<OverseasLift>(Via(gateway));
            var capacity = new BridgeTransport(0, 20000);
            day.Bridges[country.Id] = capacity;
            capacity.Reserve(unit, replacement);
            var pending = ImmutableArray.CreateBuilder<FreightShipment>();
            var previous = new FreightShipment(day.Date.AddDays(3), new(1, 0, 0, 0))
            {
                Sea = true,
                Leg = new(origin, closed, day.Date.AddDays(-1), 3, null)
            };
            pending.Add(previous);
            var voyage = CampaignFreight.Voyage([unit], unit.Personnel, capacity);
            var incoming = CampaignFreight.Dispatch(day, country.Id, [unit], voyage, new(2, 0, 0, 0), pending);
            Assert.Equal(0, incoming.Tons);
            Assert.Same(previous, pending[0]);
            var load = Assert.Single(pending.Skip(1));
            var leg = Assert.IsType<FreightLeg>(load.Leg);
            Assert.Equal(open, leg.ReceivingTerminal);
            Assert.Equal(leg.SailingDays + 2, voyage.Days);
            Assert.Equal(day.Date.AddDays(voyage.Days), load.Due);
            Assert.Same(original, unit.Mission!.Lift);
            Assert.True(DeploymentLogistics.PresentAt(unit, "front", front));
        }
    }

    [Fact]
    public void ClosingTheRoadBehindTroopsStillStopsTheFollowingConvoyAndResupply()
    {
        var governments = February.Value.Countries.ToDictionary(c => c.Id);
        foreach (var country in Scenario.Countries.Where(c => c.Regions.Length >= 3).Take(2))
        {
            var start = country.Regions[0].Id;
            var next = country.Regions[1].Id;
            var port = new CivilTerminal("dock", "Dock", "port", start, 0, 0, new(8000, 0, 0));
            var scenario = Scenario with { CivilTransport = Scenario.CivilTransport! with { Terminals = [port] } };
            var calendar = new OverseasCalendar(scenario);
            var bridge = new OverseasCampaign("bridge", country.Id, [], [], [])
            {
                StagingRegion = start,
                Destination = country.Regions[2].Id,
                Operation = "Sealift"
            };
            var lift = new OverseasLift("port", "base", 10, 100, 1)
            {
                Onward = [start, start, next],
                ReceivingTerminal = port.Id,
                Freight = new("base", port.Id, 10, 2)
            };
            MovementDay Roads(params string[] blocked) => new(scenario, new([], [], BufferRegions: [.. blocked]),
                governments, scenario.Start, null, null);
            var day = Roads(start);
            Assert.True(calendar.Reception(country.Id, bridge, lift, day));
            Assert.False(calendar.Reception(country.Id, bridge, lift, day, lift.Freight));
            Assert.False(calendar.Reception(country.Id, bridge, lift, day, resupply: true));
            Assert.False(calendar.Reception(country.Id, bridge, lift, Roads(next)));
            Assert.True(calendar.Reception(country.Id, bridge, lift, Roads(), lift.Freight));
            Assert.True(calendar.Reception(country.Id, bridge, lift, Roads(), resupply: true));
        }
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
    public void DiversionPreservesElapsedTimeAndDoesNotBookUnshippedEquipmentTwice()
    {
        var date = Scenario.Start;
        static CivilTerminal Terminal(string id, string mode, string region) =>
            new(id, id, mode, region, 0, 0, new(1, 1, 1));
        var regions = Scenario.Countries.SelectMany(c => c.Regions).Take(3).ToArray();
        var airport = Terminal("new", "airport", regions[2].Id);
        var port = Terminal("new-port", "port", regions[2].Id);
        var old = Terminal("old", "airport", regions[1].Id);
        var oldPort = Terminal("old-port", "port", regions[1].Id);
        // With no distance graph the air leg takes three days and sea twelve.
        var calendar = new OverseasCalendar(Scenario with
        {
            Security = Scenario.Security! with { FormationNetwork = null },
            CivilTransport = new([old, oldPort, airport, port, Terminal("base", "airport", regions[0].Id),
                Terminal("quay", "port", regions[0].Id)], [], null)
        });
        var lift = new OverseasLift("airport", "base", 10, 40, 4)
        {
            ReceivingTerminal = old.Id,
            Onward = ["a", "b"],
            VoyageDays = 5,
            Freight = new("quay", oldPort.Id, 0, 15)
        };
        var gateway = new OverseasCalendar.Gateway(airport, "host", ["via"], 0);
        var rerouted = calendar.Divert(lift, gateway, port, date);
        Assert.Equal(6, rerouted.Remaining);
        Assert.Equal(7, rerouted.VoyageDays);
        Assert.Equal(date, rerouted.AdvancedOn);
        Assert.Equal(14, rerouted.Freight!.Remaining);
        Assert.Equal(port.Id, rerouted.Freight.ReceivingTerminal);
        var shipped = lift with { Freight = lift.Freight! with { Loaded = 10, Remaining = 9 } };
        Assert.Equal(20, calendar.Divert(shipped, gateway, port, date).Freight!.Remaining);
        var shorter = calendar.Divert(shipped, gateway with { Terminal = old }, oldPort, date);
        Assert.Equal(3, shorter.Remaining);
        Assert.Equal(4, shorter.VoyageDays);
        Assert.Equal(8, shorter.Freight!.Remaining);
        var landed = shipped with { Remaining = 2 };
        Assert.Same(landed, calendar.Divert(landed, gateway, port, date));
        Assert.Same(shipped, calendar.Divert(shipped, gateway, null, date));
        var legacy = calendar.Divert(lift with { VoyageDays = 0 }, gateway, port, date);
        Assert.Equal(legacy.Remaining, legacy.VoyageDays);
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

        var full = continuing with { Cost = 60, HasCapacity = false };
        var distant = alternative with { Cost = 120 };
        var fresh = new OverseasCalendar.Arrival(null, today);
        fresh.Offer(full);
        fresh.Offer(distant);
        fresh.Offer(full);
        Assert.Equal(distant, fresh.Best);
        var moving = new OverseasCalendar.Arrival(lift, today);
        moving.Offer(distant);
        moving.Offer(full);
        Assert.Equal(full, moving.Best);
        var delayed = new OverseasCalendar.Arrival(lift, today.AddDays(1));
        delayed.Offer(full);
        delayed.Offer(distant);
        Assert.Equal(distant, delayed.Best);
        var reopened = new OverseasCalendar.Arrival(lift, today.AddDays(1));
        reopened.Offer(continuing);
        reopened.Offer(alternative with { HasCapacity = false });
        Assert.Equal(continuing, reopened.Best);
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
        Assert.True(airport.HasCapacity);
        Assert.False(revised.Single(e => e.Terminal.Mode == "airport").HasCapacity);
        Assert.True(revised.Single(e => e.Terminal.Mode == "port").HasCapacity);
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
        var undersized = request with { Commitment = 9.5 / force.ActivePersonnel!.Value };
        var support = calendar.SupportBridge(force, Day(active));
        Assert.False(support(undersized));
        Assert.True(support(request with { Commitment = 10.5 / force.ActivePersonnel.Value }));
        var waiting = calendar.Move(force, [], Day(active), policy, true, world.Date, events, [undersized]);
        var waitingRoster = ArmyFormations.For(waiting.Composition!);
        Assert.Equal(initial, waitingRoster.Sum(g => g.Personnel));
        Assert.DoesNotContain(waitingRoster, g => g.Mission?.Lift?.LandingBattle == request.BattleId);

        // Three closer runways share an isolated district without ground
        // formations. A fourth, supplied airport must still be considered.
        var isolated = origin == "US-ME" ? "US-NH" : "US-ME";
        var extra = Enumerable.Range(1, 3).Select(i => Terminal("airport") with
        { Id = $"00-away-{i}", RegionId = isolated, MonthlyCapacity = new(800000, 1, 1) });
        var expanded = scenario with
        {
            CivilTransport = scenario.CivilTransport! with { Terminals = [.. extra, .. scenario.CivilTransport.Terminals] }
        };
        var supplied = force with
        {
            Composition = ArmyFormations.Apply(force.Composition!, ArmyFormations.For(force.Composition!).Select(g =>
                g.Branch == MilitaryBranch.Land && g.RegionId == isolated ? g with { RegionId = origin, HomeRegionId = origin } : g), world.Date)
        };
        var departure = new MovementDay(expanded, active, governments, world.Date, null, null);
        departure.BeginMarches(world.Regions);
        var fallback = new OverseasCalendar(expanded).Move(supplied, [], departure, policy, true, world.Date, events, [request]);
        var rosterAfter = ArmyFormations.For(fallback.Composition!);
        Assert.Equal(initial, rosterAfter.Sum(g => g.Personnel));
        Assert.Contains(rosterAfter, g => g.Mission?.BattleId == "air/trial" && g.Mission.Lift?.Terminal == "air-origin");
        Assert.DoesNotContain(rosterAfter, g => g.Mission?.Lift?.Terminal.StartsWith("00-away-", StringComparison.Ordinal) == true);

        var usedRoad = false;
        var checkedSuppression = false;
        var aheadOfEquipment = false;
        var hiredShipping = false;
        for (var i = 0; i < 60; i++)
        {
            var day = new MovementDay(scenario, active, governments, world.Date.AddDays(i), null, null);
            day.BeginMarches(world.Regions);
            force = calendar.Move(force, [], day, policy, true, day.Date, events, [request]);
            var roster = ArmyFormations.For(force.Composition!);
            foreach (var trip in force.ReturningLift ?? [])
            {
                Assert.InRange(trip.CharteredSlots, 0, trip.Mode == "port" ? trip.Seats + trip.Freight : 0);
                hiredShipping |= trip.Terminal == "sea-origin" && trip.CharteredSlots > 0;
            }
            Assert.Equal(initial, roster.Sum(g => g.Personnel));
            Assert.All(day.Reservations.Values, r => Assert.InRange(r.Share, 0, .25));
            var column = roster.First(g => g.Mission?.BattleId == "air/trial");
            var flight = column.Mission!.Lift!;
            Assert.Equal("airport", flight.ReceivingTerminal);
            Assert.Equal("sea-origin", flight.Freight!.Terminal);
            Assert.Equal("port", flight.Freight.ReceivingTerminal);
            Assert.Equal(hub, flight.Onward!.Value[0]);
            usedRoad |= day.Marches!.Occupied(road) > 0;
            if (!checkedSuppression && flight.Approach == null && flight.RoadRegion != null)
            {
                var tomorrow = new MovementDay(scenario, active, governments, day.Date.AddDays(1), null, null);
                tomorrow.BeginMarches(world.Regions);
                var stopped = column with { SuppressedUntil = tomorrow.Date };
                var suppressed = force with { Composition = force.Composition! with { Formations = roster.Replace(column, stopped) } };
                var regrouped = calendar.Move(suppressed, [], tomorrow, policy, true, tomorrow.Date,
                    ImmutableArray.CreateBuilder<WorldEvent>(), [request]);
                var held = ArmyFormations.For(regrouped.Composition!).Single(g => g.Id == column.Id).Mission!.Lift!;
                Assert.False(held.Returning);
                Assert.Equal(flight.Remaining, held.Remaining);
                Assert.Equal(flight.RoadProgress, held.RoadProgress);
                checkedSuppression = true;
            }
            if (!aheadOfEquipment && flight.Arrived && !flight.Equipped)
            {
                aheadOfEquipment = true;
                // A saved detachment may still hold the line after losing
                // permission to fund new departures. Only freight already
                // aboard should move on the following day.
                var days = flight.Onward.Value.Length + 4;
                EquipmentConvoy WithoutFunding(int loaded)
                {
                    var cargo = flight.Freight with { Loaded = loaded, Remaining = days, RoadProgress = 0 };
                    var deployed = column with { Mission = column.Mission with { Lift = flight with { Freight = cargo } } };
                    var before = force with { Composition = force.Composition! with { Formations = roster.Replace(column, deployed) } };
                    var tomorrow = new MovementDay(scenario, active, governments, day.Date.AddDays(1), null, null);
                    tomorrow.BeginMarches(world.Regions);
                    var after = calendar.Move(before, [], tomorrow, null, true, tomorrow.Date,
                        ImmutableArray.CreateBuilder<WorldEvent>(), [request with { Condition = SuppliedLine() }]);
                    var held = ArmyFormations.For(after.Composition!).Single(g => g.Id == column.Id).Mission!.Lift!;
                    Assert.False(held.Returning);
                    Assert.Equal(loaded, held.Freight!.Loaded);
                    return held.Freight;
                }
                Assert.True(flight.Cargo > 0);
                Assert.Equal(days, WithoutFunding(0).Remaining);
                Assert.Equal(days - 1, WithoutFunding(flight.Cargo).Remaining);
            }
            if (!flight.Equipped) continue;
            Assert.True(usedRoad);
            Assert.True(checkedSuppression);
            Assert.True(aheadOfEquipment);
            Assert.True(hiredShipping);
            var recall = new MovementDay(scenario, revoked, governments, day.Date.AddDays(1), null, null);
            var next = calendar.Move(force, [], recall, policy, true, recall.Date, events, [request]);
            Assert.DoesNotContain(ArmyFormations.For(next.Composition!), g => g.Mission?.Lift?.LandingBattle == "trial");
            return;
        }
        Assert.Fail("Allied airlift and its sea freight did not complete their road transfer.");
    }
}
