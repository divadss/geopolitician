using System.Collections.Immutable;
using System.Text.Json;
using WorldSim.Core;
using WorldSim.Data;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed class FormationTravelTests
{
    [Fact]
    public void CorridorProofExpiresWhenStationAccessOrTheDestinationChanges()
    {
        var world = new WorldEngine(_scenario).Create();
        var routes = new FormationRoutes(_scenario, new FormationNetwork([
            new("ARV-02", "ARV-01"), new("ARV-01", "LYD-01")]));
        var index = new FormationTravel.CorridorIndex();
        var unit = new ArmyFormation("column", "ARV-02", MilitaryBranch.Land, 50);
        ImmutableArray<string> path = ["ARV-02", "ARV-01", "LYD-01"];
        HashSet<string> stations = ["ARV-01"];
        bool Recheck(int offset = 0, params string[] blocked)
        {
            var day = new MovementDay(_scenario, world.Security! with { BufferRegions = [.. blocked] },
                world.Countries.ToDictionary(c => c.Id), world.Date, null, null);
            index.Refresh(day, stations);
            return index.Covers(routes, unit, path, offset, stations, day);
        }
        Assert.True(Recheck());
        Assert.True(Recheck());
        stations.Clear();
        Assert.False(Recheck());
        Assert.True(Recheck(1));
        Assert.False(Recheck(1, "LYD-01"));
        stations.Add("ARV-01");
        Assert.True(Recheck());
        Assert.False(Recheck(0, "ARV-01"));
    }

    [Fact]
    public void ForecastMatchesFullRebookingAfterSplitsLossesAndRouteChanges()
    {
        var world = new WorldEngine(_scenario).Create();
        var governments = world.Countries.ToDictionary(item => item.Id);
        var force = world.Security!.Defense[0];
        var forecast = new MarchBoard.Forecast();
        var movement = new FormationMovement("LYD-01", world.Date.AddDays(4), "order",
            Route: ["ARV-02", "ARV-01", "LYD-01"], LegArrivalDays: [0, 1, 4]);
        var unit = new ArmyFormation("column", "ARV-02", MilitaryBranch.Land, 50, movement);
        void Check(params ArmyFormation[] groups)
        {
            var updated = force with { Composition = force.Composition! with { Formations = [.. groups] } };
            var state = world.Security with { Defense = [updated] };
            var day = new MovementDay(_scenario, state, governments, world.Date, null, null);
            day.BeginMarches(null);
            var expected = day.Marches!;
            day.BeginMarches(null, forecast);
            foreach (var region in new[] { "LYD-01", "ARV-01" })
                for (int i = 1; i <= MarchBoard.Horizon; i++)
                    Assert.Equal(expected.Congestion(region, i), day.Marches!.Congestion(region, i));
            day.Marches!.Book(unit, movement);
        }
        Check(unit);
        Check(unit, unit with { Id = "ally", Personnel = 15 });
        Check(unit with { Personnel = 21 });
        Check(unit with { Movement = movement with { LegIndex = 1 } });
        Check(unit with { Movement = movement with { Waiting = "No open route with transit permission" } });
        Check(unit);
        Check(unit with { Movement = movement with { Waiting = "Destination access suspended" } });
        Check(unit with { Movement = movement with { Route = ["ARV-02", "LYD-01"], LegArrivalDays = null } });
        Check(unit with { Movement = movement with { LegArrivalDays = [0, 2, 20] } });
        Check();
    }

    [Fact]
    public void ShortfallRetainsScalarRoundingAcrossVectorTails()
    {
        double[] input = [.. Enumerable.Range(0, 131).Select(i => i / 130d)];
        foreach (var enabled in new[] { true, false })
        {
            using var mode = new NumericBatch.Scope(enabled);
            var values = (double[])input.Clone();
            NumericBatch.Shortfall(values, 12);
            Assert.Equal(input.Select(x => BitConverter.DoubleToInt64Bits((1 - x) * 12)),
                values.Select(BitConverter.DoubleToInt64Bits));
        }
    }

    private readonly Scenario _scenario = ScenarioLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "scenarios", "10-m4-laboratory.json"));

    [Fact]
    public void FixedSiteDistancesAndGridMatchOrderedScanAcrossDateLineAndPoles()
    {
        var network = new FormationNetwork([], DistanceScale: .7, SeaRegions:
        [
            new("east", 179.99, 89.9, 179, 89, 180, 90), new("west", -179.99, 89.9, -180, 89, -179, 90),
            new("south", -179.99, -89.9, -180, -90, -179, -89), new("twin", -179.99, 89.9, -180, 89, -179, 90)
        ]);
        var routes = new FormationRoutes(_scenario, network);
        string[] sites = ["west", "south", "twin", "ARV-02", "ARV-01", "LYD-01", "VES-01", "east", "LYD-02"];
        var km = new double[sites.Length];
        using var mode = new NumericBatch.Scope(true);
        var slots = sites.ToDictionary(site => site, _ => 1);
        var grid = new FormationRoutes.SiteGrid(routes, sites);
        foreach (var target in sites)
        {
            routes.DistancesTo(target, sites, km);
            Assert.Equal(sites.Select(s => BitConverter.DoubleToInt64Bits(routes.Distance(s, target))),
                km.Select(BitConverter.DoubleToInt64Bits));
            slots[target] = 0;
            double Distance(string site) => routes.Distance(site, target);
            foreach (var radius in km)
            {
                var expected = sites.Where(s => slots[s] > 0 && Distance(s) <= radius).MinBy(Distance);
                Assert.Equal(expected, grid.Nearest(target, radius, slots, Distance));
            }
            slots[target] = 1;
        }
    }

    [Fact]
    public void RouteGraphPreservesParallelEdgesAndIsolatesNetworks()
    {
        var network = new FormationNetwork([new("ARV-01", "ARV-02"), new("ARV-01", "ARV-02", true)]);
        var routes = new FormationRoutes(_scenario, network);
        var graph = routes.Network;
        Assert.Same(graph, new FormationRoutes(_scenario, network).Network);
        Assert.NotSame(graph, new FormationRoutes(_scenario, network with { Links = [] }).Network);
        Assert.Equal(2, graph["ARV-01"].Count);
        Assert.Equal([graph.Ids["ARV-02"]], graph.Adjacent(graph.Ids["ARV-01"]).ToArray());
        Assert.True(graph["LYD-02"].AsSpan().IsEmpty);
    }

    [Fact]
    public void FailedLandSearchIsSharedOnlyWithinTheSameFrontAndTransitRules()
    {
        var routes = new FormationRoutes(_scenario, new FormationNetwork([
            new("ARV-02", "ARV-01"), new("ARV-01", "VES-01"),
            new("VES-01", "LYD-01"), new("LYD-02", "LYD-01")]));
        var accessible = new HashSet<string> { "ARV-01", "ARV-02", "LYD-02" };
        var checks = 0;
        bool Transit(string region)
        {
            checks++;
            return accessible.Contains(region);
        }

        var foot = new ArmyFormation("walking", "ARV-02", MilitaryBranch.Land, 1000);
        var motor = foot with { RegionId = "ARV-01", Mobility = GroundMobility.Mechanized };
        var blocked = routes.LandRoutesTo("LYD-01", accessible, Transit, true, _scenario.Start);
        Assert.Null(blocked(foot));
        var afterSearch = checks;
        Assert.True(afterSearch > 0);
        Assert.Null(blocked(motor));
        Assert.Equal(afterSearch, checks);
        Assert.NotNull(blocked(foot with { RegionId = "LYD-02" }));

        var tomorrow = _scenario.Start.AddDays(1);
        var open = routes.LandRoutesTo("LYD-01", accessible, _ => true, true, tomorrow);
        var expected = routes.Find(motor, "LYD-01", accessible, _ => true, true, tomorrow)!;
        var actual = open(motor)!;
        Assert.Same(actual, open(motor with { Id = "second", Personnel = 500 }));
        var walking = motor with { Mobility = null };
        var direct = routes.Find(walking, "LYD-01", accessible, _ => true, true, tomorrow)!;
        Assert.Equal(direct.Days, open(walking)!.Days);
        Assert.NotSame(actual, open(walking));
        Assert.Equal(expected.Days, actual.Days);
        Assert.Equal(expected.Regions.ToArray(), actual.Regions.ToArray());

        var closed = routes.LandRoutesTo("LYD-01", accessible, _ => true, false, tomorrow);
        Assert.Null(closed(motor));
        Assert.Equal(0, closed(foot with { RegionId = "LYD-01" })!.Days);
    }

    [Fact]
    public void SailingTreesRespectNetworkChangesAndIndependentDestinations()
    {
        var network = new FormationNetwork([
            new("sea-a", "sea-b", SeaCrossing: true, SeaDistanceKm: 800),
            new("sea-b", "sea-c", SeaCrossing: true, SeaDistanceKm: 900),
            new("sea-a", "sea-c", SeaCrossing: true, SeaDistanceKm: 2000)],
            SeaRegions: [new("sea-a", 0, 0, -1, -1, 1, 1), new("sea-b", 6, 0, 5, -1, 7, 1),
                new("sea-c", 12, 0, 11, -1, 13, 1)]);
        var routes = new FormationRoutes(_scenario, network);
        Assert.Equal(800, routes.SailingDistance("sea-a", "sea-b"));
        Assert.Equal(1700, routes.SailingDistance("sea-a", "sea-c"));
        var changed = new FormationRoutes(_scenario, network with { Links = network.Links.RemoveAt(1) });
        Assert.Equal(2000, changed.SailingDistance("sea-a", "sea-c"));
        Assert.Equal(1700, routes.SailingDistance("sea-a", "sea-c"));
    }

    [Fact]
    public void SailingUsesTheFirstParallelCrossingForLengthAndPolarCostsOnlyForRouting()
    {
        var network = new FormationNetwork([
            new("sea-a", "sea-b", SeaCrossing: true, SeaDistanceKm: 1600),
            new("sea-a", "sea-b", SeaCrossing: true, SeaDistanceKm: 500),
            new("sea-b", "sea-c", SeaCrossing: true, SeaDistanceKm: 700),
            new("sea-a", "sea-c", SeaCrossing: true, SeaDistanceKm: 1500)],
            SeaRegions: [new("sea-a", 0, 68, -1, 67, 1, 69), new("sea-b", 6, 68, 5, 67, 7, 69),
                new("sea-c", 12, 68, 11, 67, 13, 69), new("sea-d", 16, 68, 15, 67, 17, 69)]);
        var routes = new FormationRoutes(_scenario, network);
        Assert.Equal(2300, routes.SailingDistance("sea-a", "sea-c"));
        Assert.Equal(routes.Distance("sea-d", "sea-a"), routes.SailingDistance("sea-d", "sea-a"));
        var shared = new FormationRoutes(_scenario, network);
        Assert.Equal(new SeaPosition("sea-a", "sea-b", 1150d / 1600),
            shared.SailingLeg(new("sea-a", "sea-c", .5)));
        var polar = network with
        {
            SeaRegions = network.SeaRegions!.Value.SetItem(1, new("sea-b", 6, 71, 5, 70, 7, 72))
        };
        Assert.Equal(1500, new FormationRoutes(_scenario, polar).SailingDistance("sea-a", "sea-c"));
        Assert.Equal(2300, routes.SailingDistance("sea-a", "sea-c"));
    }

    [Fact]
    public void ShortSeaPassagesUseNavigableLegsAndPortApproachesButNearbyShoresStayLocal()
    {
        var network = new FormationNetwork([
            new("ARV-01", "sea-a", true, true, SeaDistanceKm: 120),
            new("sea-a", "sea-b", true, true, SeaDistanceKm: 520),
            new("sea-b", "ARV-02", true, true, SeaDistanceKm: 160)],
            DistanceScale: .25, SeaRegions: [new("sea-a", -27, 43, -28, 42, -26, 44),
                new("sea-b", -23, 35, -24, 34, -22, 36)]);
        var routes = new FormationRoutes(_scenario, network);
        Assert.True(routes.Distance("ARV-01", "ARV-02") < 450);
        Assert.Equal(routes.Distance("ARV-01", "ARV-02"), routes.SailingDistance("ARV-01", "ARV-02"));
        Assert.Equal(120, routes.SailingDistance("ARV-01", "sea-a"));
        Assert.Equal(160, routes.SailingDistance("sea-b", "ARV-02"));
        Assert.Equal(520, routes.SailingDistance("sea-a", "sea-b"));
        Assert.Equal(640, routes.SailingDistance("ARV-01", "sea-b"));
        Assert.Equal(0, routes.Distance("sea-a", new SeaPosition("ARV-01", "sea-b", 120d / 640)));
        Assert.Equal(0, routes.Distance("sea-b", new SeaPosition("sea-a", "ARV-02", 520d / 680)));
        Assert.Equal(680, routes.SailingDistance("sea-a", "ARV-02"));
    }

    [Theory]
    [InlineData(2)]
    [InlineData(12)]
    [InlineData(160)]
    public void ConcurrentSailingPositionsAndDistancesUseTheSameCourse(int legs)
    {
        var cells = Enumerable.Range(0, legs + 1).Select(i =>
            new SeaRegion($"sea-{i}", i, 0, i - .5, -.5, i + .5, .5)).ToImmutableArray();
        var links = Enumerable.Range(0, legs).Select(i =>
            new FormationLink(cells[i].Id, cells[i + 1].Id, true, true, SeaDistanceKm: 150)).ToImmutableArray();
        var network = new FormationNetwork(links, SeaRegions: cells);
        var routes = new FormationRoutes(_scenario, network);
        var shared = new FormationRoutes(_scenario, network);
        var start = cells[0].Id;
        var end = cells[^1].Id;
        var middle = new SeaPosition(start, end, .5);
        var expected = new SeaPosition(cells[legs / 2 - 1].Id, cells[legs / 2].Id, 1);
        Assert.Equal(150d * legs, routes.SailingDistance(start, end));
        Parallel.For(0, 32, i =>
        {
            if (i % 2 == 0) Assert.Equal(expected, shared.SailingLeg(middle));
            else Assert.Equal(150d * legs, routes.SailingDistance(start, end));
        });
        Assert.Equal(expected, routes.SailingLeg(middle));
        Assert.Equal(150d * legs, shared.SailingDistance(start, end));
    }

    [Fact]
    public void ConcurrentSailingTreesKeepSeparateOriginsAfterEviction()
    {
        const int count = 260;
        var cells = Enumerable.Range(0, count).Select(i =>
            new SeaRegion($"offshore-{i}", i - 130, 0, i - 130.5, -.5, i - 129.5, .5)).ToImmutableArray();
        var links = Enumerable.Range(1, count - 1).Select(i =>
            new FormationLink(cells[i - 1].Id, cells[i].Id, true, true, SeaDistanceKm: 150)).ToImmutableArray();
        var network = new FormationNetwork(links, SeaRegions: cells);
        var routes = new FormationRoutes(_scenario, network);
        var shared = new FormationRoutes(_scenario, network);
        // More origins than fit in the tree cache. Change the destination on
        // every pass so a saved voyage cannot mask a corrupted predecessor.
        for (int pass = 0; pass < 3; pass++)
        {
            int offset = 76 + 2 * pass;
            Parallel.For(0, count, start =>
            {
                var end = (start + offset) % count;
                var from = cells[start].Id;
                var to = cells[end].Id;
                Assert.Equal(150d * Math.Abs(end - start), routes.SailingDistance(from, to));
                var middle = cells[(end + start) / 2].Id;
                Assert.Equal(0, shared.Distance(middle, new SeaPosition(from, to, .5)));
            });
        }
    }

    [Fact]
    public void FieldSupplyUsesTheBookedSailingLegAndOnlyTheTroopsAssignedToTheLine()
    {
        var network = new FormationNetwork([
            new("ARV-01", "west", true, true, SeaDistanceKm: 120),
            new("west", "middle", true, true, SeaDistanceKm: 4000),
            new("LYD-01", "middle", true, true, SeaDistanceKm: 150),
            new("middle", "east", true, true, SeaDistanceKm: 5000),
            new("VES-01", "east", true, true, SeaDistanceKm: 180)],
            SeaRegions: [new("west", -28, 42.5, -29, 42, -27, 43), new("middle", 0, 42.5, -1, 42, 1, 43),
                new("east", 26, 40.5, 25, 40, 27, 41)]);
        CivilTerminal Port(string region) => new(region, region, "port", region, 0, 0, new(8000, 0, 0));
        var scenario = _scenario with
        {
            CivilTransport = _scenario.CivilTransport! with { Terminals = [Port("ARV-01"), Port("LYD-01"), Port("VES-01")] }
        };
        var field = new FieldOperations(scenario, network);
        var sea = new OverseasLift("port", "ARV-01", 0, 1000, 0)
        {
            LandingBattle = "front",
            VoyageDays = 17,
            ReceivingTerminal = "VES-01",
            Onward = ["VES-01", "VES-01"]
        };
        Assert.Equal(9300d, field.SupplyPassage(sea, "VES-02"));
        Assert.Equal(9300d, field.SupplyPassage(sea with { ReceivingTerminal = null }, "VES-01"));
        Assert.Equal(5330d, field.SupplyPassage(sea with { Refuelling = new("LYD-01", 8) }, "VES-02"));
        Assert.Null(field.SupplyPassage(sea with { ReceivingTerminal = "unknown" }, "VES-02"));

        var battle = new BattleState("front", "VES-02", "VES", scenario.Start, 0, 0, 0, 0, [0]);
        var member = new BattleParticipation("ARV", ConflictSide.A, .5, 80, 80, DeployedPersonnel: 1000);
        var byAir = new ArmyFormation("A", "ARV-01", MilitaryBranch.Land, 900,
            Mission: new("air/front", "VES-02", false, new("airport", "field", 0, 900, 0) { LandingBattle = "front" }));
        var bySea = new ArmyFormation("B", "ARV-01", MilitaryBranch.Land, 1000, Mission: new("sea/front", "VES-02", false, sea));
        var force = new DefenseState("ARV", 12000, 0, 10, 85,
            Composition: new([], [], 0, "", EvidenceStatus.Unknown, Formations: [bySea, byAir]));
        var day = new MovementDay(scenario, new([force], []), new Dictionary<string, CountryState>(), scenario.Start, null, null);
        FieldOperations.LiftSupport Review() => FieldOperations.Issue(force, battle, member, [], [bySea, byAir], default,
            scenario.Start, null, [], [], 1, 1, day: day, transport: field).Lift;
        var delivery = Review();
        Assert.Equal(.9, delivery.ByAir);
        Assert.Equal(.9, delivery.AirDelivery);
        Assert.Equal(.1, delivery.BySea);
        var fleet = day.Fleet(force);
        Assert.Equal(.1 * (.45 + .55 * ConflictRecoveryCalendar.Reach(9300, fleet, 1)), delivery.SeaDelivery, 10);
        var capacity = new BridgeTransport(5000, 5000);
        day.Bridges["ARV"] = capacity;
        capacity.Reserve(byAir, null);
        capacity.Reserve(bySea, sea with { ReceivingTerminal = "LYD-01" });
        var changed = Review();
        Assert.Equal(0, changed.AirDelivery);
        Assert.Equal(.1 * (.45 + .55 * ConflictRecoveryCalendar.Reach(4270, fleet, 1)), changed.SeaDelivery, 10);
    }

    [Fact]
    public void TerminalLocationsAreSharedOnlyWithinTheSameScenario()
    {
        var terminal = new CivilTerminal("dock", "Dock", "port", "ARV-01", 0, 0, new(100, 0, 0));
        var first = _scenario with { CivilTransport = _scenario.CivilTransport! with { Terminals = [terminal] } };
        var second = first with
        {
            CivilTransport = first.CivilTransport! with { Terminals = [terminal with { RegionId = "ARV-02" }] }
        };
        var locations = ScenarioIndex.For(first).Terminals;
        Assert.Same(locations, ScenarioIndex.For(first).Terminals);
        Assert.Equal("ARV-02", ScenarioIndex.For(second).Terminals[terminal.Id].RegionId);
        Assert.Same(terminal, locations[terminal.Id]);
    }

    [Fact]
    public void ObservationChecksTheCurrentSnapshotEvenWhenRegionOrderChanges()
    {
        var regions = new WorldEngine(_scenario).Create().Regions;
        var index = ScenarioIndex.For(_scenario);
        var first = regions[0];
        var last = regions[^1];
        Assert.Same(first, index.Observation(regions, first.Id));
        var changed = first with { };
        Assert.Same(changed, index.Observation([last, changed], first.Id));
        Assert.Same(last, index.Observation([last], last.Id));
        Assert.Null(index.Observation([last], first.Id));
        Assert.Null(index.Observation(null, last.Id));
    }

    [Fact]
    public void EmbarkationCannotUseSeaTransportToReachTheDeparturePort()
    {
        var routes = new FormationRoutes(_scenario, new FormationNetwork([
            new("ARV-02", "ARV-01"), new("ARV-01", "LYD-01", SeaCrossing: true),
            new("LYD-02", "LYD-01")]));
        var accessible = new HashSet<string> { "ARV-01", "ARV-02", "LYD-01", "LYD-02" };
        var unit = new ArmyFormation("walking", "ARV-02", MilitaryBranch.Land, 50);
        var approach = routes.LandRoutesTo("LYD-01", accessible, accessible.Contains, false, _scenario.Start, landOnly: true);
        Assert.Null(approach(unit));
        Assert.Null(approach(unit with { RegionId = "ARV-01", Mobility = GroundMobility.Mechanized }));
        var near = unit with { RegionId = "LYD-02" };
        var direct = routes.Find(near, "LYD-01", accessible, date: _scenario.Start, open: (_, _, mode) => mode != "Sea")!;
        var actual = approach(near)!;
        Assert.Equal(direct.Regions.ToArray(), actual.Regions.ToArray());
        Assert.Equal(direct.LegArrivalDays!.Value.ToArray(), actual.LegArrivalDays!.Value.ToArray());
        Assert.NotNull(routes.LandRoutesTo("LYD-01", accessible, accessible.Contains, false, _scenario.Start)(unit));
    }

    [Theory]
    [InlineData("ARV-01")]
    [InlineData("LYD-01")]
    public void FrontAccessDoesNotOverrideABlockedLegOrBorder(string closed)
    {
        var world = new WorldEngine(_scenario).Create();
        var owners = ArmyFormations.RegionOwners(_scenario);
        var routes = new FormationRoutes(_scenario, new FormationNetwork([
            new("ARV-02", "ARV-01"), new("ARV-01", "LYD-01")]));
        var travel = new FormationTravel(_scenario, routes);
        var group = new ArmyFormation("column", "ARV-02", MilitaryBranch.Land, 50,
            new("LYD-01", world.Date.AddDays(3), "test", MarchPurpose.Deployment, ["ARV-02", "ARV-01", "LYD-01"]));
        var state = world.Security! with { BufferRegions = [closed] };
        var traffic = new MovementDay(_scenario, state, world.Countries.ToDictionary(c => c.Id), world.Date, null, null);
        var stations = traffic.Stations(owners, "ARV");
        var transit = new TransitAccess(traffic, "ARV", stations, owners, traffic.Controllers, [], false);
        var held = travel.Advance("ARV", group, group.Movement!, true, stations, transit, traffic, world.Date,
            1, .001, ImmutableArray.CreateBuilder<WorldEvent>(), out _);
        Assert.Equal("ARV-02", held.RegionId);
        Assert.Equal(1, held.Movement!.WaitingDays);
        Assert.Equal(0, held.Movement.DistanceKm);
    }

    [Fact]
    public void MissingOriginRestartsAtTheActualPositionAndCannotSkipABlockedCrossing()
    {
        var world = new WorldEngine(_scenario).Create();
        var owners = ArmyFormations.RegionOwners(_scenario);
        var routes = new FormationRoutes(_scenario, new FormationNetwork([
            new("ARV-02", "ARV-01"), new("ARV-01", "LYD-01")]));
        var travel = new FormationTravel(_scenario, routes);
        var state = world.Security! with { BufferRegions = ["ARV-01"] };
        var traffic = new MovementDay(_scenario, state, world.Countries.ToDictionary(c => c.Id), world.Date, null, null);
        var stations = traffic.Stations(owners, "ARV");
        var transit = new TransitAccess(traffic, "ARV", stations, owners, traffic.Controllers, [], false);
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var movement = new FormationMovement("LYD-01", world.Date, "test", MarchPurpose.Deployment,
            ["ARV-01", "LYD-01"], LegProgress: .75);
        ArmyFormation Advance(string origin) => travel.Advance("ARV",
            new("unit", origin, MilitaryBranch.Land, 50, movement), movement, true, stations, transit,
            traffic, world.Date, 1, .001, events, out _);
        var held = Advance("ARV-02");
        Assert.Equal("ARV-02", held.RegionId);
        Assert.Equal(["ARV-02"], held.Movement!.Route!.Value.ToArray());
        Assert.Equal(0, held.Movement.LegProgress);
        Assert.False(FormationTravel.HasPassage(held.Movement));
        Assert.True(held.Movement.ArrivesOn > world.Date);
        var arrived = Advance("LYD-01");
        Assert.Equal("LYD-01", arrived.RegionId);
        Assert.Null(arrived.Movement);
        Assert.Single(events, e => e.Type == "army_arrived");

        var stale = movement with { Route = ["ARV-02", "ARV-01", "LYD-01"] };
        var corrected = travel.Advance("ARV",
            new("unit", "ARV-01", MilitaryBranch.Land, 50, stale) { SuppressedUntil = world.Date }, stale, true,
            stations, transit, traffic, world.Date, 1, .001, events, out _);
        Assert.Equal(1, corrected.Movement!.LegIndex);
        Assert.Equal(0, corrected.Movement.LegProgress);
        Assert.Equal("ARV-01", corrected.RegionId);
    }

    [Fact]
    public void DamagedBackupPortSharesItsRemainingCapacityAcrossMarchesAndExpeditions()
    {
        var world = new WorldEngine(_scenario).Create();
        var date = world.Date;
        var days = DateTime.DaysInMonth(date.Year, date.Month);
        var main = new CivilTerminal("main", "Main", "port", "ARV-01", 0, 0, new(800 * days, 0, 0));
        var backup = main with { Id = "backup", MonthlyCapacity = new(80 * days, 0, 0) };
        var receiver = main with { Id = "destination", RegionId = "LYD-01" };
        var scenario = _scenario with
        {
            GlobalCalibration = true,
            CivilTransport = _scenario.CivilTransport! with { Terminals = [main, backup, receiver] },
            Security = _scenario.Security! with
            {
                TransportRestrictions = [new("shut", "case", main.Id, date, date.AddDays(2), 1)]
            }
        };
        var defender = world.Security!.Defense[0] with { Disruptions = [new(main.RegionId, date, .5, 0)] };
        var state = world.Security with { Defense = [defender], Transport = new([new("shut", true, date, null)], []) };
        var day = new MovementDay(scenario, state, world.Countries.ToDictionary(c => c.Id), date, null, null);
        var travel = new FormationTravel(scenario, new(scenario, new FormationNetwork(
            [new(main.RegionId, receiver.RegionId, true)], DistanceScale: .025)));
        var owners = ArmyFormations.RegionOwners(scenario);
        var stations = owners.Keys.ToHashSet();
        var transit = new TransitAccess(day, "ARV", stations, owners, day.Controllers, [], false);
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var order = new FormationMovement(receiver.RegionId, date.AddDays(1), "trip", Route: [main.RegionId, receiver.RegionId]);
        ArmyFormation Sail(string id) => travel.Advance("ARV",
            new(id, main.RegionId, MilitaryBranch.Land, 1000, order), order, false, stations, transit, day,
            date, 1, .000001, events, out _);

        Assert.Equal(0, day.Available(main));
        Assert.Equal(10, day.Available(backup));
        Assert.Equal(4, day.Load(backup, 4, "expedition"));
        Assert.Equal(6, day.Available(backup));
        var before = day.Available(receiver);
        var column = Sail("first");
        Assert.Equal(.006, column.Movement!.LegProgress, 9);
        Assert.Equal(0, day.Available(backup));
        Assert.Equal(before - 6, day.Available(receiver));
        Assert.Equal(0, day.Load(backup, 4, "other"));
        var waiting = Sail("second");
        Assert.Equal(0, waiting.Movement!.DistanceKm);
        Assert.Equal("Corridor at capacity", waiting.Movement.Waiting);
        Assert.Equal(before - 6, day.Available(receiver));
        Assert.DoesNotContain(main.Id, day.Reservations.Keys);
    }

    [Theory]
    [InlineData(0, 0, 0, .5)]
    [InlineData(2, 0, 0, .5)]
    [InlineData(8, 0, 0, .5)]
    [InlineData(8, 1, 0, .25)]
    [InlineData(8, 0, .5, .25)]
    [InlineData(8, 2, 0, 0)]
    [InlineData(8, 0, 0, .325, 1)]
    public void WarshipsShareBerthTimeWithoutEmbarkingTheirOwnCrewAsPassengers(
        int passengers, int alreadyLoaded, double damage, double expected, double interdiction = 0)
    {
        var world = new WorldEngine(_scenario).Create();
        var date = world.Date;
        var days = DateTime.DaysInMonth(date.Year, date.Month);
        var origin = new CivilTerminal("dock", "Dock", "port", "ARV-02", 0, 0, new(passengers * days, 0, 0));
        var destination = origin with { Id = "berth", RegionId = "ARV-01", MonthlyCapacity = new(0, 0, 0) };
        var scenario = _scenario with
        {
            GlobalCalibration = true,
            CivilTransport = _scenario.CivilTransport! with { Terminals = [origin, destination] }
        };
        var defender = world.Security!.Defense[0] with
        {
            Disruptions = [new(origin.RegionId, date, damage, 0)],
            Approaches = new MaritimePressure(date, 0, interdiction)
            {
                Ports = [new(origin.Id, origin.RegionId, 0, interdiction, 0, 0, 0, 0)]
            }
        };
        var day = new MovementDay(scenario, world.Security with { Defense = [defender] },
            world.Countries.ToDictionary(c => c.Id), date, null, null);
        var travel = new FormationTravel(scenario, new(scenario, new FormationNetwork(
            [new(origin.RegionId, destination.RegionId, SeaCrossing: true, SeaDistanceKm: 5)])));
        var owners = ArmyFormations.RegionOwners(scenario);
        var stations = owners.Keys.ToHashSet();
        var transit = new TransitAccess(day, "ARV", stations, owners, day.Controllers, [], false);
        var order = new FormationMovement(destination.RegionId, date, "fleet", Route: [origin.RegionId, destination.RegionId]);
        var fleet = new ArmyFormation("ships", origin.RegionId, MilitaryBranch.Navy, 20_000, order);
        Assert.Equal(alreadyLoaded, day.Load(origin, alreadyLoaded, "transport"));
        var sailing = travel.Advance("ARV", fleet, order, false, stations, transit, day, date, 1, .000001,
            ImmutableArray.CreateBuilder<WorldEvent>(), out _);
        Assert.Equal(expected, sailing.Movement!.LegProgress, 10);
        Assert.Equal(.25, day.Reservations[origin.Id].Share, 10);
        Assert.Equal(expected / 2, day.Reservations.GetValueOrDefault(destination.Id).Share, 10);
        Assert.Equal(0, day.Load(origin, 1, "other"));
        Assert.Equal(0, day.MarchSeats(origin, fleet: true), 10);
    }

    [Fact]
    public void SmallAirfieldAccumulatesLoadingTimeWithoutSellingTheSameSeatTwice()
    {
        var world = new WorldEngine(_scenario).Create();
        var first = world.Date;
        var days = DateTime.DaysInMonth(first.Year, first.Month);
        var origin = new CivilTerminal("small", "Small", "airport", "ARV-02", 0, 0, new(2 * days, 0, 0));
        var destination = origin with { Id = "large", RegionId = "ARV-01", MonthlyCapacity = new(100 * days, 0, 0) };
        var scenario = _scenario with
        {
            GlobalCalibration = true,
            CivilTransport = _scenario.CivilTransport! with { Terminals = [origin, destination] }
        };
        var travel = new FormationTravel(scenario, new(scenario, new FormationNetwork([],
            Airfields: [origin.RegionId, destination.RegionId], DistanceScale: .025)));
        var owners = ArmyFormations.RegionOwners(scenario);
        var stations = owners.Keys.ToHashSet();
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var governments = world.Countries.ToDictionary(c => c.Id);
        var order = new FormationMovement(destination.RegionId, first, "trip", Route: [origin.RegionId, destination.RegionId]);
        var unit = new ArmyFormation("crew", origin.RegionId, MilitaryBranch.Air, 2, order);
        for (var i = 0; i < 4; i++)
        {
            var date = first.AddDays(i);
            var day = new MovementDay(scenario, world.Security!, governments, date, null, null);
            var transit = new TransitAccess(day, "ARV", stations, owners, day.Controllers, [], false);
            Assert.Equal(0, day.Available(origin));
            Assert.Equal(.5, day.MarchSeats(origin));
            unit = travel.Advance("ARV", unit, unit.Movement!, false, stations, transit, day,
                date, 1, .000001, events, out _);
            Assert.Equal(.25, day.Reservations[origin.Id].Share, 10);
            Assert.Equal(0, day.MarchSeats(origin));
            Assert.Equal(0, day.Load(origin, 1, "other"));
            if (i == 3) break;
            Assert.Equal((i + 1) * .25, unit.Movement!.LegProgress, 10);
            Assert.Equal(first.AddDays(3), unit.Movement.ArrivesOn);
            Assert.Equal(origin.RegionId, unit.RegionId);
        }
        Assert.Null(unit.Movement);
        Assert.Equal(destination.RegionId, unit.RegionId);
        Assert.Equal(2, unit.Personnel);
        Assert.Single(events, e => e.Type == "army_arrived");
    }

    [Fact]
    public void FullTerminalClosureStopsTravelAndReopeningResumesIt()
    {
        var world = new WorldEngine(_scenario).Create();
        var scenario = _scenario with
        {
            Security = _scenario.Security! with
            {
                TransportRestrictions = [new("shut", "case", "north-coast-port", world.Date, world.Date.AddDays(2), 1)]
            }
        };
        var travel = new FormationTravel(scenario, new(scenario, scenario.Security!.FormationNetwork!));
        var governments = world.Countries.ToDictionary(item => item.Id);
        var owners = ArmyFormations.RegionOwners(scenario);
        var stations = owners.Keys.ToHashSet();
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var group = new ArmyFormation("passengers", "ARV-01", MilitaryBranch.Land, 50,
            new("LYD-01", world.Date.AddDays(3), "test", Route: ["ARV-01", "LYD-01"]));
        var state = world.Security! with { Transport = new([new("shut", true, world.Date, null)], []) };
        for (var i = 1; i <= 2; i++)
        {
            var date = world.Date.AddDays(i);
            var traffic = new MovementDay(scenario, state, governments, date, null, null);
            var transit = new TransitAccess(traffic, "ARV", stations, owners, new Dictionary<string, string>(), [], false);
            group = travel.Advance("ARV", group, group.Movement!, false, stations, transit, traffic, date, 1, .001, events, out _);
            if (i == 1)
            {
                Assert.NotNull(group.Movement!.Waiting);
                Assert.Equal(0, group.Movement.DistanceKm);
            }
        }
        Assert.Null(group.Movement!.Waiting);
        Assert.True(group.Movement.DistanceKm > 0);
    }

    [Fact]
    public void JourneyUsesReachedRegionAfterRestartAndReroutesOnlyRemainingLegs()
    {
        var world = new WorldEngine(_scenario).Create();
        var scenario = _scenario with { GlobalCalibration = true };
        var network = new FormationNetwork([new("ARV-02", "ARV-01"), new("ARV-01", "LYD-01", true),
            new("LYD-01", "LYD-02"), new("ARV-01", "VES-01", true), new("VES-01", "LYD-02")], DistanceScale: .025);
        var routes = new FormationRoutes(scenario, network);
        var travel = new FormationTravel(scenario, routes);
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var governments = world.Countries.ToDictionary(item => item.Id);
        var owners = ArmyFormations.RegionOwners(scenario);
        var date = scenario.Start;
        var allowed = owners.Keys.ToHashSet();
        var group = new ArmyFormation("walking", "ARV-02", MilitaryBranch.Land, 1000,
            new("LYD-02", date.AddDays(10), "test", Route: ["ARV-02", "ARV-01", "LYD-01", "LYD-02"], StartedOn: date));
        var charges = new MovementCosts();
        var day = Step();
        Assert.Equal("ARV-02", group.Home);
        Assert.Equal("ARV-01", group.RegionId);
        Assert.Equal(1, group.Movement!.LegIndex);
        Assert.Equal("Sea", group.Movement.Mode);
        Assert.InRange(group.Movement.LegProgress, .001, .999);
        Assert.True(group.Fatigue > 0);
        Assert.True(group.Movement.Costs!.Civil > 0);
        Assert.Contains("north-coast-port", day.Reservations.Keys);
        var exposure = new ConflictTransportCalendar(scenario, []).Advance(world.Security!, governments, date, events, day);
        Assert.Contains(exposure.Transport!.Exposure, item => item.TerminalId == "north-coast-port" && item.LostCapacityDays > 0);
        group = JsonSerializer.Deserialize<ArmyFormation>(JsonSerializer.Serialize(group, ScenarioLoader.JsonOptions), ScenarioLoader.JsonOptions)!;
        var distance = group.Movement!.DistanceKm;
        allowed.Remove("LYD-01");
        allowed.Remove("VES-01");
        Step();
        Assert.Equal("ARV-01", group.RegionId);
        Assert.NotNull(group.Movement!.Waiting);
        Assert.Equal(distance, group.Movement.DistanceKm);
        Step();
        Assert.Single(events, item => item.Type == "army_waiting");
        allowed.Add("VES-01");
        Step();
        Assert.Equal(1, group.Movement!.Reroutes);
        Assert.Equal(["ARV-02", "ARV-01", "VES-01", "LYD-02"], group.Movement.Route!.Value.ToArray());
        Assert.Null(group.Movement.Waiting);
        Assert.True(group.Movement.DistanceKm > distance);
        for (var i = 0; i < 30 && group.Movement is not null; i++) Step();
        Assert.Equal("LYD-02", group.RegionId);
        Assert.Equal("LYD-02", group.Home);
        Assert.Null(group.Movement);
        Assert.True(group.RestUntil > date);
        Assert.Single(events, item => item.Type == "army_arrived");

        MovementDay Step()
        {
            date = date.AddDays(1);
            var traffic = new MovementDay(scenario, world.Security!, governments, date, null, null);
            var access = new TransitAccess(traffic, "ARV", allowed, owners, new Dictionary<string, string>(), [], false);
            group = travel.Advance("ARV", group, group.Movement!, false, allowed, access, traffic, date, .1, .000001, events, out var cost);
            Assert.InRange(cost.Total, 0, .1);
            charges = charges.Add(cost);
            if (group.Movement != null) Assert.Equal(charges, group.Movement.Costs);
            return traffic;
        }
    }

    [Fact]
    public void RegroupingRetainsTheApprovedDiversionWithoutSpendingOrMovingTwice()
    {
        var world = new WorldEngine(_scenario).Create();
        var scenario = _scenario with { GlobalCalibration = true };
        var network = new FormationNetwork([new("ARV-02", "ARV-01"), new("ARV-01", "LYD-01", true),
            new("LYD-01", "LYD-02"), new("ARV-01", "VES-01", true), new("VES-01", "LYD-02")], DistanceScale: .025);
        var travel = new FormationTravel(scenario, new(scenario, network));
        var governments = world.Countries.ToDictionary(item => item.Id);
        var owners = ArmyFormations.RegionOwners(scenario);
        var allowed = owners.Keys.ToHashSet();
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var date = world.Date;
        var unit = new ArmyFormation("walking", "ARV-02", MilitaryBranch.Land, 1000,
            new("LYD-02", date.AddDays(1), "test", Route: ["ARV-02", "ARV-01", "LYD-01", "LYD-02"], StartedOn: date));
        Step();
        var partial = unit.Movement!;
        Assert.Equal("ARV-01", unit.RegionId);
        Assert.InRange(partial.LegProgress, .001, .999);
        Assert.True(partial.ArrivesOn > date);

        allowed.Remove("LYD-01");
        allowed.Remove("VES-01");
        var blocked = Step();
        Assert.Equal(partial.LegProgress, unit.Movement!.LegProgress);
        Assert.False(FormationTravel.HasPassage(unit.Movement));
        blocked.BeginMarches(null);
        var booked = new List<string>();
        blocked.Marches!.Book(unit, unit.Movement, booked.Add);
        Assert.Empty(booked);
        Assert.Equal(0, blocked.Marches.Congestion("LYD-01", 1));

        allowed.Add("VES-01");
        unit = unit with { SuppressedUntil = date.AddDays(2) };
        var fatigue = unit.Fatigue;
        for (var i = 0; i < 2; i++)
        {
            var stopped = Step();
            Assert.Empty(stopped.Reservations);
            Assert.Equal(fatigue, unit.Fatigue);
            Assert.Equal("Regrouping", unit.Movement!.Waiting);
            Assert.Equal(["ARV-02", "ARV-01", "VES-01", "LYD-02"], unit.Movement.Route!.Value.ToArray());
            Assert.Equal(1, unit.Movement.LegIndex);
            Assert.Equal(0, unit.Movement.LegProgress);
            Assert.Equal(partial.DistanceKm, unit.Movement.DistanceKm);
            Assert.Equal(partial.Costs, unit.Movement.Costs);
            Assert.Equal(1, unit.Movement.Reroutes);
            unit = JsonSerializer.Deserialize<ArmyFormation>(JsonSerializer.Serialize(unit, ScenarioLoader.JsonOptions),
                ScenarioLoader.JsonOptions)!;
        }
        for (int i = 0; i < 30 && unit.Movement != null; i++) Step();
        Assert.Null(unit.Movement);
        Assert.Equal("LYD-02", unit.RegionId);
        Assert.Single(events, e => e.Type == "army_rerouted");
        Assert.Single(events, e => e.Type == "army_arrived");

        MovementDay Step()
        {
            date = date.AddDays(1);
            var day = new MovementDay(scenario, world.Security!, governments, date, null, null);
            var access = new TransitAccess(day, "ARV", allowed, owners, new Dictionary<string, string>(), [], false);
            unit = travel.Advance("ARV", unit, unit.Movement!, false, allowed, access, day, date, .1, .000001, events, out var cost);
            if (unit.Movement?.Waiting != null) Assert.Equal(0, cost.Total);
            if (unit.Movement is { } march && FormationTravel.HasPassage(march))
            {
                var plan = march.LegArrivalDays!.Value;
                Assert.Equal(march.Route!.Value.Length, plan.Length);
                Assert.True(plan[march.LegIndex + 1] > plan[march.LegIndex]);
                Assert.Equal(date.AddDays(plan[^1] - plan[march.LegIndex]), march.ArrivesOn);
            }
            return day;
        }
    }

    [Fact]
    public void ExpiredTransitRequiresAFreshDecisionAndCannotOverrideNewRestrictions()
    {
        var world = new WorldEngine(_scenario).Create();
        var owners = ArmyFormations.RegionOwners(_scenario);
        var day = world.Date.AddDays(14);
        var expired = new TransitPermit("VES", "Paid", day);
        TransitAccess Request(double consent, double budget, bool returning = false)
        {
            var governments = world.Countries.ToDictionary(item => item.Id);
            governments["ARV"] = governments["ARV"] with { BudgetBalance = budget };
            var relations = ImmutableDictionary<string, BilateralScore>.Empty.Add("ARV+VES", new(0, consent));
            var traffic = new MovementDay(_scenario, world.Security! with { DiplomaticRelations = relations },
                governments, day, null, null);
            Assert.Null(traffic.Permission("ARV", "VES", returning, expired));
            return new(traffic, "ARV", ["ARV-01", "ARV-02"], owners, traffic.Controllers, [], returning, [expired]);
        }
        var paid = Request(35, 1);
        Assert.True(paid.Allowed("VES-01"));
        Assert.True(paid.Paid("VES-01"));
        Assert.Equal(expired with { Until = day.AddDays(14) }, Assert.Single(paid.Used(["VES-01"])));
        Assert.False(Request(35, -1).Allowed("VES-01"));
        Assert.False(Request(-20, 1).Allowed("VES-01"));
        Assert.False(Request(15, 1).Allowed("VES-01"));
        Assert.Equal("Humanitarian return", Assert.Single(Request(15, 1, true).Used(["VES-01"])).Basis);
        Assert.Equal("Single journey", Assert.Single(Request(50, -1).Used(["VES-01"])).Basis);
    }

    [Theory]
    [InlineData("ARV", "LYD-01", MilitaryBranch.Air)]
    [InlineData("ARV", "LYD-01", MilitaryBranch.Navy)]
    [InlineData("LYD", "ARV-02", MilitaryBranch.Air)]
    [InlineData("LYD", "ARV-02", MilitaryBranch.Navy)]
    public void SupportUsesAnOpenBaseInRangeBeforeMovingCrews(string country, string sector, MilitaryBranch branch)
    {
        var world = new WorldEngine(_scenario).Create();
        var date = world.Date.AddDays(1);
        var a = country + "-01";
        var b = country + "-02";
        var network = new FormationNetwork([new(a, b, SeaCrossing: true, FleetOnly: true)], [a, b], [a, b]);
        var routes = new FormationRoutes(_scenario, network);
        var (home, near) = routes.Distance(a, sector) > routes.Distance(b, sector) ? (a, b) : (b, a);
        var range = branch == MilitaryBranch.Air ? 340 : 260;
        var field = new CivilTerminal("gate", "Gate", branch == MilitaryBranch.Air ? "airport" : "port", near,
            0, 0, new(10000, 0, 0));
        var scenario = _scenario with
        {
            CivilTransport = _scenario.CivilTransport! with { Terminals = [field] },
            Security = _scenario.Security! with { TransportRestrictions = [new("shut", "case", field.Id, date, date.AddDays(1), 1)] }
        };
        var crew = new ArmyFormation("crew", home, branch, 100);
        var source = world.Security!.Defense.Single(f => f.CountryId == country);
        ArmyFormation Assign(double scale, bool closed = false, bool damaged = false)
        {
            var force = source with
            {
                Composition = source.Composition! with { Formations = [crew] },
                Bases = damaged ? [new(near, date, .7)] : null,
                Disruptions = damaged ? [new(near, date, 1, 0)] : null
            };
            var state = world.Security with
            {
                Defense = [force],
                Disputes = [],
                Transport = new([new("shut", closed, date, null)], [])
            };
            var day = new MovementDay(scenario, state, world.Countries.ToDictionary(c => c.Id), date, null, null);
            var result = new FormationDeployments(scenario, network with { DistanceScale = scale })
                .Advance(force, state, [new("front", sector, country, 1, true, true)], true, date,
                    ImmutableArray.CreateBuilder<WorldEvent>(), day, null);
            return Assert.Single(ArmyFormations.For(result.Composition!));
        }

        var local = Assign(.99 * range / routes.Distance(home, sector));
        Assert.Equal("front", local.Mission!.BattleId);
        Assert.Null(local.Movement);
        var shift = 2 * range / (routes.Distance(home, sector) + routes.Distance(near, sector));
        Assert.Equal(near, Assign(shift).Movement!.DestinationRegionId);
        Assert.Null(Assign(shift, closed: true).Mission);
        Assert.Null(Assign(shift, damaged: true).Mission);
        Assert.Null(Assign(1.01 * range / routes.Distance(near, sector)).Mission);
    }

    [Theory]
    [InlineData(MilitaryBranch.Air)]
    [InlineData(MilitaryBranch.Navy)]
    public void BlockedSupportCannotTieUpAFrontIndefinitely(MilitaryBranch branch)
    {
        var world = new WorldEngine(_scenario).Create();
        var state = world.Security! with { BufferRegions = ["LYD-01"] };
        var owners = ArmyFormations.RegionOwners(_scenario);
        var countries = world.Countries.ToDictionary(c => c.Id);
        var network = new FormationNetwork([new("ARV-01", "LYD-01", SeaCrossing: true, FleetOnly: true)],
            Airfields: ["ARV-01", "LYD-01"], Ports: ["ARV-01", "LYD-01"]);
        var travel = new FormationTravel(_scenario, new(_scenario, network));
        var stations = owners.Keys.ToHashSet();
        var group = new ArmyFormation("crew", "ARV-01", branch, 120,
            new("LYD-01", world.Date.AddDays(3), "test", MarchPurpose.Deployment, ["ARV-01", "LYD-01"]),
            Mission: new("fight", "LYD-02", false));
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        for (var n = 1; n <= DeploymentLogistics.ReinforcementHorizon; n++)
        {
            var date = world.Date.AddDays(n);
            var day = new MovementDay(_scenario, state, countries, date, null, null);
            var transit = new TransitAccess(day, "ARV", stations, owners, new Dictionary<string, string>(), [], false);
            group = travel.Advance("ARV", group, group.Movement!, false, stations, transit, day, date, 1, .001,
                events, out var cost);
            Assert.Equal(0, cost.Total);
            Assert.Equal("ARV-01", group.RegionId);
            Assert.Equal(120, group.Personnel);
            if (n < DeploymentLogistics.ReinforcementHorizon) Assert.Equal(n, group.Movement!.WaitingDays);
        }
        Assert.Null(group.Movement);
        Assert.Null(group.Mission);
        Assert.Equal(world.Date.AddDays(DeploymentLogistics.ReinforcementHorizon + 2), group.RestUntil);
        Assert.Single(events, e => e.Type == "army_move_cancelled");
    }

    [Theory]
    [InlineData(MarchPurpose.Deployment)]
    [InlineData(MarchPurpose.Transfer)]
    [InlineData(MarchPurpose.Return)]
    public void OnlyAnAutomaticDeploymentIsReleasedWhenTheForeignDestinationIsUnavailable(MarchPurpose purpose)
    {
        var world = new WorldEngine(_scenario).Create();
        var owners = ArmyFormations.RegionOwners(_scenario);
        var routes = new FormationRoutes(_scenario, new([new("ARV-02", "ARV-01"), new("ARV-01", "LYD-01")]));
        var travel = new FormationTravel(_scenario, routes);
        var group = new ArmyFormation("column", "ARV-02", MilitaryBranch.Land, 50,
            new("LYD-01", world.Date.AddDays(3), "test", purpose, ["ARV-02", "ARV-01", "LYD-01"],
                LegProgress: .4, Waiting: "Rest", WaitingDays: 2), "ARV-01",
            Mission: purpose == MarchPurpose.Deployment ? new("battle", "LYD-01", false) : null);
        var state = world.Security! with { BufferRegions = ["ARV-01"] };
        var countries = world.Countries.ToDictionary(c => c.Id);
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        for (var n = 1; n <= DeploymentLogistics.ReinforcementHorizon; n++)
        {
            var date = world.Date.AddDays(n);
            var day = new MovementDay(_scenario, state, countries, date, null, null);
            var stations = day.Stations(owners, "ARV");
            var transit = new TransitAccess(day, "ARV", stations, owners, day.Controllers, [], purpose == MarchPurpose.Return);
            group = travel.Advance("ARV", group, group.Movement!, purpose == MarchPurpose.Deployment, stations,
                transit, day, date, 1, .001, events, out var cost);
            Assert.Equal(0, cost.Total);
            Assert.Equal("ARV-02", group.RegionId);
            Assert.Equal("ARV-01", group.Home);
            Assert.Equal(50, group.Personnel);
            if (n < DeploymentLogistics.ReinforcementHorizon || purpose != MarchPurpose.Deployment)
            {
                Assert.Equal(n, group.Movement!.WaitingDays);
                Assert.Equal(.4, group.Movement.LegProgress);
            }
        }
        Assert.Single(events, e => e.Type == "army_waiting");
        if (purpose == MarchPurpose.Deployment)
        {
            Assert.Null(group.Movement);
            Assert.Null(group.Mission);
            Assert.Single(events, e => e.Type == "army_move_cancelled");
        }
        else Assert.DoesNotContain(events, e => e.Type == "army_move_cancelled");
    }

    [Fact]
    public void CutOffReturnColumnsCanStandDownAtHomeButNotAtAForeignStop()
    {
        var world = new WorldEngine(_scenario).Create();
        var countries = world.Countries.ToDictionary(c => c.Id);
        var original = world.Security!.Defense.Single(d => d.CountryId == "ARV");
        const string home = "ARV-01", local = "ARV-02", foreign = "VES-01", middle = "LYD-01";
        var deployments = new FormationDeployments(_scenario, new FormationNetwork(
            [new(local, middle), new(foreign, middle), new(middle, home)]));
        var horizon = DeploymentLogistics.ReinforcementHorizon;
        var date = world.Date.AddDays(horizon);
        ArmyFormation Return(string origin, int priorDays, bool open, string? phase = null, bool truce = false)
        {
            var movement = new FormationMovement(home, date.AddDays(3), "return", MarchPurpose.Return,
                [origin, middle, home], StartedOn: world.Date, LegProgress: .4, WaitingDays: priorDays,
                Waiting: "No open route with transit permission");
            var unit = new ArmyFormation("returning", origin, MilitaryBranch.Land, 60, movement, home);
            var battle = new BattleState("sector", local, "ARV", world.Date, 0, 0, 0, 0, [0],
                CeasefireUntil: truce ? date.AddDays(1) : null);
            var war = new DisputeState("war", "War", "ARV", "LYD", "", "", 0, 0, world.Date, null, null, "", [battle]);
            var force = original with
            {
                ActivePersonnel = unit.Personnel,
                ApprovedMonthlyBudget = 500,
                Composition = original.Composition! with { Formations = [unit] },
                Operations = phase == null ? null : new(date, 0, [new(battle.Id, local, true, 80, 80, 50, phase, false, false, 1, null)])
            };
            var security = world.Security with
            {
                Defense = [force],
                Disputes = phase == null ? [] : [war],
                BufferRegions = open ? [] : [middle],
                Stations = new([], [new("ARV", "LYD", middle, world.Date, date.AddYears(1), "access", null, 65, 0),
                    new("ARV", "VES", foreign, world.Date, date.AddYears(1), "access", null, 65, 0)], [])
            };
            var day = new MovementDay(_scenario, security, countries, date, null, null);
            var events = ImmutableArray.CreateBuilder<WorldEvent>();
            var updated = deployments.Advance(force, security, phase == null ? [] :
                [new(battle.Id, local, "ARV", 1, false, true)], true, date, events, day, null);
            var result = Assert.Single(ArmyFormations.For(updated.Composition!));
            Assert.Equal(60, result.Personnel);
            if (!open) Assert.Equal(0, updated.Travel?.Accrued.Total ?? 0);
            Assert.Equal(!open && origin == local && priorDays + 1 == horizon && !truce && phase != "Withdraw",
                events.Any(e => e.Type == "army_move_cancelled"));
            return result;
        }

        Assert.Equal(horizon - 1, Return(local, horizon - 2, false).Movement!.WaitingDays);
        Assert.Equal(horizon, Return(foreign, horizon - 1, false).Movement!.WaitingDays);
        var rested = Return(local, horizon - 1, false);
        Assert.Null(rested.Movement);
        Assert.Equal(local, rested.RegionId);
        Assert.Equal(local, rested.Home);
        Assert.Equal(date.AddDays(2), rested.RestUntil);
        var resumed = Return(local, horizon - 1, true);
        Assert.Equal(home, resumed.Home);
        Assert.True(resumed.RegionId != local || resumed.Movement!.LegProgress > .4);
        var defending = Return(local, horizon - 1, false, "Defend");
        Assert.Null(defending.Movement);
        Assert.Equal(home, defending.Home);
        Assert.Equal(new FormationMission("sector", local, true), defending.Mission);
        Assert.Null(Return(local, horizon - 1, false, "Withdraw").Mission);
        Assert.Null(Return(local, horizon - 1, false, "Defend", truce: true).Mission);
    }

    [Fact]
    public void TransitIsSeparateFromStationingAndExpiresOrCanBeRevoked()
    {
        var world = new WorldEngine(_scenario).Create();
        var governments = world.Countries.ToDictionary(item => item.Id);
        var owners = ArmyFormations.RegionOwners(_scenario);
        var stations = new HashSet<string> { "ARV-01", "ARV-02" };
        var routes = new FormationRoutes(_scenario, new([new("ARV-01", "VES-01"), new("VES-01", "ARV-02")]));
        var group = new ArmyFormation("test", "ARV-01", MilitaryBranch.Land, 100);
        var day = Day(70);
        var transit = new TransitAccess(day, "ARV", stations, owners, new Dictionary<string, string>(), [], false);
        var path = routes.Find(group, "ARV-02", stations, transit: transit.Allowed)!;
        var permit = Assert.Single(transit.Used(path.Regions));
        Assert.Equal("Temporary", permit.Basis);
        Assert.Equal(permit, Assert.Single(transit.Used(["ARV-01", "VES-01", "VES-01", "ARV-02"], first: 1, skipLast: 1)));
        Assert.Empty(transit.Used(["VES-01", "ARV-01", "VES-01"], first: 1, skipLast: 1));
        Assert.Null(routes.Find(group, "VES-01", stations, transit: transit.Allowed));
        Assert.Null(Day(70, 30).Permission("ARV", "VES", false, permit));
        Assert.Null(Day(-30).Permission("ARV", "VES", false, permit));
        Assert.Equal("Single journey", Day(50).Permission("ARV", "VES", false, null)?.Basis);
        Assert.Equal("Paid", Day(35).Permission("ARV", "VES", false, null)?.Basis);
        Assert.Null(Day(15).Permission("ARV", "VES", false, null));
        Assert.Equal("Humanitarian return", Day(15).Permission("ARV", "VES", true, null)?.Basis);

        MovementDay Day(double consent, int elapsed = 0)
        {
            var relations = ImmutableDictionary<string, BilateralScore>.Empty.Add("ARV+VES", new(0, consent));
            return new(_scenario, world.Security! with { DiplomaticRelations = relations }, governments, world.Date.AddDays(elapsed), null, null);
        }
    }

    [Fact]
    public void PausedColumnKeepsItsLongerRestOrderAndStillAccountsForTrafficOnItsCurrentLeg()
    {
        var world = new WorldEngine(_scenario).Create();
        var scenario = _scenario with { GlobalCalibration = true };
        var network = new FormationNetwork([new("ARV-02", "ARV-01")], DistanceScale: 3);
        var travel = new FormationTravel(scenario, new(scenario, network));
        var governments = world.Countries.ToDictionary(item => item.Id);
        var owners = ArmyFormations.RegionOwners(scenario);
        var allowed = owners.Keys.ToHashSet();
        var date = world.Date.AddDays(1);
        var column = new ArmyFormation("walking", "ARV-02", MilitaryBranch.Land, 1000,
            new("ARV-01", date.AddDays(4), "test", Route: ["ARV-02", "ARV-01"], LegProgress: .4),
            Fatigue: 85, RestUntil: date.AddDays(9));
        var other = column with { Id = "passing", Personnel = 180000, Fatigue = 0, RestUntil = null };
        var quiet = Step(column);
        var busy = Step(column, other);
        Assert.Equal(column.RestUntil, busy.RestUntil);
        Assert.Equal(65, busy.Fatigue);
        Assert.True(busy.Movement!.ArrivesOn > quiet.Movement!.ArrivesOn);
        Assert.True(quiet.Movement.ArrivesOn >= column.RestUntil);
        Assert.Equal(busy.Movement.ArrivesOn, date.AddDays(busy.Movement.LegArrivalDays!.Value[^1]));
        var suppressed = column with { Fatigue = 30, RestUntil = null, SuppressedUntil = date.AddDays(2) };
        var regrouping = Step(suppressed, other);
        Assert.Equal(suppressed.Fatigue, regrouping.Fatigue);
        Assert.True(regrouping.Movement!.ArrivesOn > Step(suppressed).Movement!.ArrivesOn);

        ArmyFormation Step(ArmyFormation group, params ArmyFormation[] traffic)
        {
            var force = world.Security!.Defense[0];
            force = force with { Composition = force.Composition! with { Formations = [group, .. traffic] } };
            var day = new MovementDay(scenario, world.Security with { Defense = [force] },
                governments, date, null, null);
            var transit = new TransitAccess(day, "ARV", allowed, owners, new Dictionary<string, string>(), [], false);
            var after = travel.Advance("ARV", group, group.Movement!, false, allowed, transit, day, date, 1, .000001,
                ImmutableArray.CreateBuilder<WorldEvent>(), out var cost);
            Assert.Equal(0, cost.Total);
            Assert.Equal(.4, after.Movement!.LegProgress);
            return after;
        }
    }

    [Fact]
    public void TrafficFurtherAlongTheRouteDelaysArrivalButNotTheFirstLeg()
    {
        var world = new WorldEngine(_scenario).Create();
        var scenario = _scenario with { GlobalCalibration = true };
        var network = new FormationNetwork([new("ARV-02", "ARV-01"), new("ARV-01", "LYD-01")], DistanceScale: 3);
        var travel = new FormationTravel(scenario, new(scenario, network));
        var governments = world.Countries.ToDictionary(item => item.Id);
        var owners = ArmyFormations.RegionOwners(scenario);
        var allowed = owners.Keys.ToHashSet();
        var date = world.Date.AddDays(1);
        var column = new ArmyFormation("walking", "ARV-02", MilitaryBranch.Land, 1000,
            new("LYD-01", date.AddDays(4), "test", Route: ["ARV-02", "ARV-01", "LYD-01"]), Fatigue: 45);
        var other = new ArmyFormation("passing", "ARV-01", MilitaryBranch.Land, 180000,
            new("LYD-01", date.AddDays(8), "other", Route: ["ARV-01", "LYD-01"]));
        var quiet = Step();
        var busy = Step(other);

        Assert.Equal(0, busy.LegIndex);
        Assert.True(busy.LegProgress > 0);
        Assert.Equal(quiet.LegProgress, busy.LegProgress);
        Assert.Equal(quiet.LegArrivalDays!.Value[1], busy.LegArrivalDays!.Value[1]);
        Assert.True(busy.ArrivesOn > quiet.ArrivesOn);
        Assert.Equal(busy.ArrivesOn, date.AddDays(busy.LegArrivalDays.Value[2] - busy.LegArrivalDays.Value[0]));

        FormationMovement Step(params ArmyFormation[] traffic)
        {
            var force = world.Security!.Defense[0];
            force = force with { Composition = force.Composition! with { Formations = [column, .. traffic] } };
            var day = new MovementDay(scenario, world.Security with { Defense = [force] },
                governments, date, null, null);
            var transit = new TransitAccess(day, "ARV", allowed, owners, day.Controllers, [], false);
            return travel.Advance("ARV", column, column.Movement!, true, allowed, transit, day, date, 1, .000001,
                ImmutableArray.CreateBuilder<WorldEvent>(), out _).Movement!;
        }
    }

    [Fact]
    public void MarchTrafficFollowsTheCurrentLegIncludingCounterflowAndIgnoresOtherRoutes()
    {
        var world = new WorldEngine(_scenario).Create();
        var scenario = _scenario with { GlobalCalibration = true };
        var governments = world.Countries.ToDictionary(item => item.Id);
        var single = world.Security!.Defense[0];
        var column = new ArmyFormation("column", "ARV-01", MilitaryBranch.Land, 2500,
            new("ARV-02", world.Date.AddDays(3), "test", Route: ["ARV-01", "ARV-02"]));
        double Pace(params ArmyFormation[] groups)
        {
            var force = single with { Composition = single.Composition! with { Formations = [column, .. groups] } };
            var day = new MovementDay(scenario, world.Security with { Defense = [force] },
                governments, world.Date, null, null);
            return day.Pace(column, "ARV-02", 60, null, 1).Today;
        }
        var other = column with { Id = "other", Personnel = 50000 };
        var uncongested = Pace();
        var congested = Pace(other);
        Assert.True(congested < uncongested);
        Assert.Equal(uncongested, Pace(other with { Branch = MilitaryBranch.Air }));
        Assert.Equal(uncongested, Pace(other with
        {
            Movement = other.Movement! with { Route = ["ARV-01", "LYD-01", "ARV-02"] }
        }));
        Assert.Equal(congested, Pace(other with
        {
            RegionId = "ARV-02",
            Movement = new("ARV-01", world.Date.AddDays(3), "opposite",
                Route: ["LYD-01", "ARV-02", "ARV-01"], LegIndex: 1)
        }));
        Assert.Equal(congested, Pace(other with { Movement = other.Movement! with { Route = null } }));
    }

    [Fact]
    public void SortiesRequireAUsableBaseAndValidAccessToItsCurrentController()
    {
        var date = _scenario.Start;
        var routes = new FormationRoutes(_scenario, new FormationNetwork([], Airfields: ["VES-01"]));
        var control = new Dictionary<string, string>();
        Assert.False(routes.CanUseAirfield("ARV", "ARV-01", date, control, null));
        Assert.True(routes.CanUseAirfield("ARV", "ARV-02", date, control, null));
        Assert.True(routes.CanUseAirfield("ARV", "VES-01", date, control, null));
        Assert.False(routes.CanUseAirfield("ARV", "VES-01", date.AddYears(1), control, null));
        Assert.False(routes.CanUseAirfield("LYD", "VES-01", date, control, null));
        control["VES-01"] = "LYD";
        Assert.False(routes.CanUseAirfield("ARV", "VES-01", date, control, null));
        Assert.False(routes.CanUseAirfield("VES", "VES-01", date, control, null));
        Assert.True(routes.CanUseAirfield("LYD", "VES-01", date, control, null));
        Assert.False(routes.CanUseAirfield("LYD", "VES-01", date, control, ["VES-01"]));
    }

    [Fact]
    public void AnAirAgreementCannotGrantMoreRightsThanTheHostStillHas()
    {
        var date = _scenario.Start;
        var routes = new FormationRoutes(_scenario, new FormationNetwork([], Airfields: ["VES-01"]));
        var security = new WorldEngine(_scenario).Create().Security! with { Disputes = [] };
        var permit = new StationAgreement("LYD", "VES", "VES-01", date, date.AddYears(1), "base", null, 60, 0);
        bool Sortie(StationAgreement agreement, string? captor = null)
        {
            var control = new Dictionary<string, string>();
            if (captor != null) control[permit.Region] = captor;
            return routes.CanUseAirfield(permit.Guest, permit.Region, date, control, null,
                security with { Stations = new([], [agreement], []) });
        }

        Assert.True(Sortie(permit));
        Assert.False(Sortie(permit with { Air = false }));
        Assert.False(Sortie(permit with { Capacity = 0 }));
        Assert.False(Sortie(permit with { Support = 49 }));
        Assert.False(Sortie(permit with { Ended = date }));
        Assert.False(Sortie(permit, "ARV"));
    }

    [Theory]
    [InlineData("ARV", "ARV-02")]
    [InlineData("LYD", "LYD-01")]
    public void ReturningDetachmentsKeepTheirServiceAndEquipmentAfterReorganisation(string country, string home)
    {
        var world = new WorldEngine(_scenario).Create();
        var date = world.Date.AddDays(1);
        var parent = new ArmyFormation("home", home, MilitaryBranch.Land, 100) { Establishment = 120 };
        var returning = parent with { Id = "ordinary", DetachmentOf = parent.Id, Personnel = 15, Establishment = 20 };
        var reserve = returning with { Id = "reserve", ServiceType = "Reserve" };
        var regular = returning with { Id = "professional", ServiceType = "Professional" };
        var mechanized = returning with { Id = "armour", Mobility = GroundMobility.Mechanized };
        var crew = returning with { Id = "crew", EquipmentPurchaseId = Guid.Parse("4791dc68-8288-4efb-9057-e911bb61134e") };
        var force = world.Security!.Defense.Single(f => f.CountryId == country);
        force = force with
        {
            Composition = force.Composition! with { Formations = [parent, returning, reserve, regular, mechanized, crew] }
        };
        var security = world.Security with { Defense = [force], Disputes = [] };
        var day = new MovementDay(_scenario, security, world.Countries.ToDictionary(c => c.Id), date, null, null);
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var result = new FormationDeployments(_scenario, new FormationNetwork([])).Advance(force, security, [], true, date,
            events, day, null);
        var roster = ArmyFormations.For(result.Composition!);
        Assert.Equal(175, roster.Sum(g => g.Personnel));
        Assert.Equal(220, roster.Sum(g => g.Establishment));
        Assert.Equal(parent with { Personnel = 115, Establishment = 140 }, Assert.Single(roster, g => g.Id == parent.Id));
        foreach (var group in new[] { reserve, regular, mechanized, crew })
            Assert.Contains(group with { DetachmentOf = null }, roster);
        Assert.Single(events, e => e.Type == "army_formations_merged");
    }

    [Theory]
    [InlineData(true, false, false)]
    [InlineData(false, true, true)]
    public void RebasingAircraftRequiresAirRightsRegardlessOfLandRights(bool land, bool air, bool arrives)
    {
        var world = new WorldEngine(_scenario).Create();
        var date = world.Date.AddDays(1);
        var network = new FormationNetwork([], Airfields: ["ARV-02", "LYD-01"], DistanceScale: .1);
        var permit = new StationAgreement("ARV", "LYD", "LYD-01", world.Date, date.AddYears(1), "base", null, 60, 0)
        {
            Land = land,
            Air = air
        };
        var flight = new ArmyFormation("crew", "ARV-02", MilitaryBranch.Air, 20,
            new("LYD-01", date, "air-transfer", Route: ["ARV-02", "LYD-01"]));
        var force = world.Security!.Defense.Single(f => f.CountryId == "ARV");
        force = force with { Composition = force.Composition! with { Formations = [flight] } };
        var security = world.Security with { Defense = [force], Disputes = [], Stations = new([], [permit], []) };
        var day = new MovementDay(_scenario, security, world.Countries.ToDictionary(c => c.Id), date, null, null);
        var result = new FormationDeployments(_scenario, network).Advance(force, security, [], true, date,
            ImmutableArray.CreateBuilder<WorldEvent>(), day, null);
        var crew = Assert.Single(ArmyFormations.For(result.Composition!));
        Assert.Equal(arrives ? "LYD-01" : "ARV-02", crew.RegionId);
        if (!arrives) Assert.Equal("Destination access suspended", crew.Movement!.Waiting);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(20)]
    public void BaseAndTransitRightsStopOnJoiningAnEnemyCoalition(int additionalMembers)
    {
        var world = new WorldEngine(_scenario).Create();
        var governments = world.Countries.ToDictionary(item => item.Id);
        var owners = ArmyFormations.RegionOwners(_scenario);
        var routes = new FormationRoutes(_scenario, new FormationNetwork([], Airfields: ["VES-01"]));
        var on = _scenario.Start.AddDays(1);
        var accession = new WarPartner("ARV", "LYD", "LYD", on, "alliance", false);
        var war = new DisputeState("war", "war", "LYD", "VES", "", "", 0, 0, world.Date, null, null, "", [],
            Partners: [accession, .. Enumerable.Range(0, additionalMembers)
                .Select(i => accession with { CountryId = $"ally-{i}" })]);
        var permit = new StationAgreement("ARV", "VES", "VES-01", world.Date, on.AddYears(1), "base", null, 60, 0);
        var depot = new Station("depot", "ARV", "VES-01", "VES", MilitaryBranch.Land, 1000, 900, 0,
            .9, "Active", false, 0, 0, 0, 50, []);
        var state = world.Security! with { Stations = new([depot], [permit], []), Disputes = [war] };
        Check(world.Date, state, true);
        Check(on, state, false);
        Check(on, state with { Disputes = [war with { PeaceOn = on }] }, true);
        Check(on, state with { Disputes = [war with { Partners = [accession with { Ally = "VES" }] }] }, true);
        Check(on, state with { BufferRegions = [permit.Region], Disputes = [] }, false);

        void Check(DateOnly date, SecurityState security, bool expected)
        {
            var day = new MovementDay(_scenario, security, governments, date, null, null);
            var stations = day.Stations(owners, permit.Guest);
            Assert.Equal(expected, stations.Contains(permit.Region));
            Assert.Equal(expected, day.StationAccess(permit.Guest, permit.Host, permit.Region));
            Assert.Equal(expected, day.Depots(permit.Guest).Contains(permit.Region));
            Assert.Equal(expected, AirCampaignCalendar.MayStage(security, permit, date));
            Assert.Equal(expected, routes.CanUseAirfield(permit.Guest, permit.Region, date, day.Controllers, null, security));
            var transit = new TransitAccess(day, permit.Guest, stations, owners, day.Controllers, [], false);
            Assert.Equal(expected, transit.Allowed(permit.Region));
        }
    }

    [Fact]
    public void ALongMarchCrossesSeasonsInTheDirectionOfItsHemisphere()
    {
        var world = new WorldEngine(_scenario).Create();
        var governments = world.Countries.ToDictionary(item => item.Id);
        var scenario = _scenario with { GlobalCalibration = true };
        var january = new MovementDay(scenario, world.Security!, governments, new(2000, 1, 15), null, null);
        var july = new MovementDay(scenario, world.Security!, governments, new(2000, 7, 15), null, null);
        var group = new ArmyFormation("walking", "ARV-02", MilitaryBranch.Land, 1000);
        foreach (var latitude in new[] { -60d, 0, 60 })
        {
            var start = january.Pace(group, "ARV-01", latitude, null, 1).Seasonal;
            var later = july.Pace(group, "ARV-01", latitude, null, 1).Seasonal;
            Assert.Equal(start, january.ForecastPace(start, latitude, 0, 2));
            Assert.Equal(later, january.ForecastPace(start, latitude, 181, 2), 8);
            var longLeg = january.ForecastPace(start, latitude, 0, 182);
            Assert.InRange(longLeg, Math.Min(start, later), Math.Max(start, later));
            Assert.Equal(Math.Sign(latitude), Math.Sign(longLeg - start));
        }
    }

    [Fact]
    public void TomorrowDoesNotInheritTodaysStorm()
    {
        var world = new WorldEngine(_scenario).Create();
        var governments = world.Countries.ToDictionary(item => item.Id);
        var scenario = _scenario with { GlobalCalibration = true };
        var group = new ArmyFormation("test", "ARV-01", MilitaryBranch.Land, 1000);
        var speeds = Enumerable.Range(0, 60).Select(offset =>
            new MovementDay(scenario, world.Security!, governments, world.Date.AddDays(offset), null, null)
                .Pace(group, "ARV-02", 0, null, 1)).ToArray();
        var expected = Assert.Single(speeds.Select(s => s.Seasonal).Distinct());
        Assert.Contains(speeds, s => s.Today < expected);
        Assert.Contains(speeds, s => s.Today > expected);
    }

    [Theory]
    [InlineData("Foot", 69)]
    [InlineData("Road", 73)]
    [InlineData("Rail", 76)]
    public void AForcedRestDelaysOnlyTheUnfinishedPartOfTheMarch(string mode, double fatigue)
    {
        var firstDay = 1 - fatigue / 200;
        Assert.Equal(0, FormationTravel.MarchDays(0, 1, 80, mode));
        Assert.Equal(1, FormationTravel.MarchDays(firstDay, 1, fatigue, mode), 8);
        Assert.Equal(4, FormationTravel.MarchDays(firstDay + .8, 1, fatigue, mode), 8);
        Assert.Equal(3, FormationTravel.MarchDays(.8, 1, 80, mode), 8);
        Assert.Equal(1, FormationTravel.MarchDays(.15, .12, 0, mode), 8);
        Assert.True(FormationTravel.MarchDays(45, 1, 0, mode) > 45);
    }

    [Fact]
    public void SeasonFundingCongestionAndFatigueAffectTravelInCalibratedWorld()
    {
        var world = new WorldEngine(_scenario).Create();
        var governments = world.Countries.ToDictionary(item => item.Id);
        var scenario = _scenario with { GlobalCalibration = true };
        var group = new ArmyFormation("test", "ARV-01", MilitaryBranch.Land, 1000,
            new("ARV-02", world.Date.AddDays(3), "test", Route: ["ARV-01", "ARV-02"]));
        var day = new MovementDay(scenario, world.Security!, governments, world.Date, null, null);
        var pace = day.Pace(group, "ARV-02", 60, null, 1).Today;
        Assert.True(day.Pace(group, "ARV-02", -60, null, 1).Today > pace);
        Assert.True(day.Pace(group, "ARV-02", 60, null, 0).Today < pace);
        Assert.True(day.Pace(group with { Fatigue = 70 }, "ARV-02", 60, null, 1).Today < pace);
        var force = world.Security!.Defense[0];
        var busy = force with { Composition = force.Composition! with { Formations = [group, group with { Id = "other" }] } };
        var traffic = new MovementDay(scenario, world.Security with { Defense = [busy] }, governments, world.Date, null, null);
        Assert.True(traffic.Pace(group, "ARV-02", 60, null, 1).Today < pace);
        Assert.Equal(pace, traffic.Pace(group, "ARV-02", 60, null, 1, departure: "LYD-01").Today);
        var passing = group with { RegionId = "LYD-01" };
        Assert.True(traffic.Pace(passing, "ARV-02", 60, null, 1, departure: "ARV-01").Today <
            traffic.Pace(group, "ARV-02", 60, null, 1).Today);
    }
}
