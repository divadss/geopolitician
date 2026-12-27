using System.Collections.Immutable;
using System.Text.Json;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void FieldSupplyPreservesGlobalTiesAcrossTwoDisconnectedDepotNetworks()
    {
        // Splitting the two networks changes the cheapest residual path at a
        // tie, despite there being no physical road between them.
        List<FieldOperations.Column> columns =
        [
            new("0", "A", 6.8, [["d", "u"]], Priority: 3),
            new("4", "A", 6.8, [["d", "v"]], Priority: 4),
            new("5", "B", 8.5, [["c", "w"], ["b", "w"]], Priority: 4),
            new("6", "A", 10.2, [["e", "x"], ["f", "x"]], Priority: 4),
            new("8", "B", 6.8, [["b", "y"], ["a", "y"]], Priority: 4),
            new("9", "B", 5.1, [["b", "z"]], Priority: 2)
        ];
        double Capacity(string region) => region switch
        {
            "d" or "b" or "w" => 6.5,
            "u" or "v" => 3 * 1.3,
            "c" or "e" => 5.2,
            _ => 2.6
        };
        int Cost(string[] path) => path[0] switch { "d" => 5, "b" or "f" => 4, _ => 2 };
        var firstWave = new Dictionary<(string, string), double>();
        FieldOperations.RouteColumns(columns, Capacity, Cost,
            (column, path, volume) => firstWave.TryAdd((column.Battle, path[0]), volume));
        Assert.Equal(3.976470588235294, firstWave[("5", "c")]);
        Assert.Equal(.8021276595744681, firstWave[("8", "b")]);
    }

    [Fact]
    public void OperationPlannerRepairsFlowWhenTheOnlyAvailableDepotIsNeededElsewhere()
    {
        var flow = new MinCostFlow(6);
        flow.Add(0, 1, 100);
        flow.Add(0, 2, 100);
        var cheap = flow.Add(1, 3, 100, 1);
        var alternate = flow.Add(2, 3, 100, 3);
        var constrained = flow.Add(1, 4, 100, 2);
        flow.Add(3, 5, 100);
        flow.Add(4, 5, 100);
        Assert.Equal(200, flow.Solve(0, 5));
        Assert.Equal(0, cheap.Sent);
        Assert.Equal(100, alternate.Sent);
        Assert.Equal(100, constrained.Sent);
    }

    [Fact]
    public void OperationPlannerPreservesCorridorsThroughSharedBottlenecks()
    {
        FieldOperations.Column a = new("A", "A", 100, [["port", "pass"], ["rail", "pass"]]);
        FieldOperations.Column b = new("B", "B", 100, [["port", "pass"]]);
        var used = new Dictionary<string, double>();
        var deliveries = FieldOperations.RouteColumns([a, b], r => r == "pass" ? 150 : 100, _ => 1,
            (column, path, volume) =>
            {
                Assert.Contains(path, column.Paths);
                foreach (var r in path) used[r] = used.GetValueOrDefault(r) + volume;
            });
        Assert.Equal(150, deliveries.Values.Sum(), 7);
        Assert.Equal(150, used["pass"], 7);
        Assert.InRange(used["rail"], 1, 100);
        Assert.InRange(used["port"], 1, 100);
    }

    [Fact]
    public void OperationPlannerRepairsSharedDistanceFieldAfterClosureAndReopening()
    {
        var graph = new Dictionary<int, int[]>
        {
            [0] = [1, 2],
            [1] = [0, 3],
            [2] = [0, 3],
            [3] = [1, 2]
        };
        bool shut = false;
        var field = new MarchField(3, r => graph[r], (r, n) =>
            shut && (r == 1 || n == 1) ? double.PositiveInfinity : r == 2 ? 4 : 1);
        Assert.Equal([0, 1, 3], field.Path(0)!);
        shut = true;
        field.Changed(1);
        Assert.Equal([0, 2, 3], field.Path(0)!);
        Assert.Null(field.Path(1));
        shut = false;
        field.Changed(1);
        Assert.Equal([1, 3], field.Path(1)!);
        Assert.Equal([0, 1, 3], field.Path(0)!);
    }

    [Fact]
    public void OperationPlannerInfluenceAndReportsRespectBarriersAndTime()
    {
        var date = Scenario.Start;
        var network = new FormationRoutes(Scenario, new([new("here", "locked"), new("here", "open"),
            new("here", "open"), new("open", "next"), new("locked", "next"), new("next", "far"),
            new("here", "island", SeaCrossing: true), new("here", "sea", FleetOnly: true)])).Network;
        using var influence = new FieldOperations.PressureMap(network, [("here", 100)], r => r != "locked");
        Assert.Equal(0, influence["locked"]);
        Assert.Equal(42, influence["open"], 6);
        Assert.Equal(17.64, influence["next"], 6);
        Assert.Equal(0, influence["far"]);
        Assert.Equal(0, influence["island"]);
        Assert.Equal(0, influence["sea"]);
        Assert.Equal(100, influence["here"]);
        Parallel.For(0, 16, i =>
        {
            using var observer = new FieldOperations.PressureMap(network, [("here", 100), ("here", -10), ("next", 5)],
                region => region != "open" || i % 2 == 0);
            Assert.Equal(i % 2 == 0 ? 39.9 : 0, observer["open"], 6);
            Assert.Equal(39.9, observer["locked"], 6);
            Assert.Equal(20.876, observer["next"], 6);
        });
        Assert.Equal(0, influence["locked"]);
        IntelligenceService service = new("A", 60, date, [new("B", "A", "Activity", date, date, 90, "Ally", "pact")]);
        var current = FieldOperations.Confidence(service, "B", date);
        Assert.True(current > FieldOperations.Confidence(service, "C", date));
        Assert.True(current > FieldOperations.Confidence(service, "B", date.AddDays(60)));
        Assert.True(current > FieldOperations.Confidence(service, "B", date.AddDays(-1)));
    }

    [Fact]
    public void OperationPlannerRepairsOnlyTomorrowAndStopsAfterTwoWeeks()
    {
        var world = February.Value;
        var state = world.Security!;
        var home = "IQ-BG";
        var first = "IQ-BA";
        var second = "IQ-MU";
        var goal = "KW-JA";
        var day = new MovementDay(Scenario, state, world.Countries.ToDictionary(c => c.Id), world.Date, null, null);
        day.BeginMarches(null);
        var board = day.Marches!;
        var tomorrow = new List<string>();
        board.Book(new("probe", home, MilitaryBranch.Land, 50),
            new(goal, world.Date.AddDays(15), "probe", Route: [home, first, second, goal], LegArrivalDays: [0, 1, 14, 15]), tomorrow.Add);
        Assert.Equal([first], tomorrow);
        Assert.True(board.Congestion(second, 14) > 0);
        Assert.Equal(0, board.Congestion(goal, 15));
    }

    [Fact]
    public void OperationPlannerSharesSlotsAndAvoidsAReservedCorridor()
    {
        var world = February.Value;
        var state = world.Security!;
        var home = "IQ-BG";
        var first = "IQ-BA";
        var second = "IQ-MU";
        var goal = "KW-JA";
        var day = new MovementDay(Scenario, state, world.Countries.ToDictionary(c => c.Id), world.Date, null, null);
        day.BeginMarches(null);
        var board = day.Marches!;
        var cap = board.Capacity(first);
        Assert.True(cap > 0);
        Assert.Equal(.8 * cap, board.Passage(first, .8 * cap), 6);
        Assert.Equal(.2 * cap, board.Passage(first, cap), 6);
        Assert.Equal(0, board.Passage(first, 1));
        var routes = new FormationRoutes(Scenario, new([new(home, first), new(home, second), new(first, goal), new(second, goal)],
            DistanceScale: .001));
        var group = new ArmyFormation("column", home, MilitaryBranch.Land, (int)cap);
        var router = new MarchRouter(routes, ArmyFormations.RegionOwners(Scenario), day, goal, _ => true, true);
        var path = router.Route(group)!;
        var booked = path.Regions[1];
        board.Book(group, new(goal, world.Date.AddDays(1), "other", Route: path.Regions, LegArrivalDays: [0, 1, 1]));
        router.Changed(booked);
        Assert.DoesNotContain(booked, router.Route(group)!.Regions);
        Assert.DoesNotContain(booked, router.Coordinate(group, path)!.Regions);
    }

    [Fact]
    public void OperationPlannerRefinesLongRoutesAndRejectsClosedGateways()
    {
        var world = February.Value;
        var day = new MovementDay(Scenario, world.Security!, world.Countries.ToDictionary(c => c.Id), world.Date, null, null);
        var routes = new FormationRoutes(Scenario, new([new("IQ-BG", "IQ-BA"), new("IQ-BA", "IR-10"),
            new("IR-10", "KW-JA"), new("IQ-BG", "KW-FA"), new("KW-FA", "KW-JA")], DistanceScale: 5));
        var group = new ArmyFormation("column", "IQ-BG", MilitaryBranch.Land, 1000);
        var owners = ArmyFormations.RegionOwners(Scenario);
        var open = new MarchRouter(routes, owners, day, "KW-JA", _ => true, true, (_, to, _) => to != "KW-FA");
        var selected = open.Coordinate(group, null);
        Assert.NotNull(selected);
        Assert.Equal(["IQ-BG", "IQ-BA", "IR-10", "KW-JA"], selected.Regions.ToArray());
        var closed = new MarchRouter(routes, owners, day, "KW-JA", r => r != "IR-10", true,
            (_, to, _) => to != "KW-FA");
        Assert.Null(closed.Coordinate(group, null));
    }

    [Fact]
    public void ReinforcementsAssembleAtHomeUnlessTheyCanRelieveAnUrgentFrontInTime()
    {
        var world = February.Value;
        var state = world.Security!;
        var front = new FormationFront("first", "KW-JA", "IRQ", .5, false, true, SuppliedLine(), Reinforce: true);
        var force = state.Defense.Single(d => d.CountryId == "IRQ") with
        {
            ActivePersonnel = 1000,
            ApprovedMonthlyBudget = 500,
            Operations = new(world.Date, .25, [
                new(front.BattleId, front.RegionId, true, 90, 50, 50, "Deploy", false, false, 1, null)])
        };
        int March(int home, int attached, FormationFront request, double distance = .01, int capacity = 1000)
        {
            var network = new FormationNetwork([new("IQ-BG", request.RegionId)], DistanceScale: distance);
            var deployment = new FormationDeployments(Scenario, network);
            var day = new MovementDay(Scenario, state, world.Countries.ToDictionary(c => c.Id), world.Date, null, null);
            var groups = ImmutableArray.CreateBuilder<ArmyFormation>();
            groups.Add(new("parent", "IQ-BG", MilitaryBranch.Land, home));
            if (attached > 0) groups.Add(new("old", "IQ-BA", MilitaryBranch.Land, attached, HomeRegionId: "IQ-BG",
                DetachmentOf: "parent", Mission: new("other", "IQ-BA", true)));
            return deployment.AllocateGround(force, groups, [request], [request.RegionId], day, _ => false,
                capacity, world.Date, _ => 500).Sum(o => o.People);
        }
        Assert.Equal(0, March(259, 741, front));
        Assert.Equal(10, March(260, 740, front));
        Assert.Equal(9, March(12, 0, front));
        Assert.Equal(9, March(259, 741, front with { RegionId = "IQ-BA", Reinforce = false }));
        Assert.Equal(9, March(259, 741, front with { Limited = true }));
        Assert.Equal(9, March(259, 741, front with { AidRequested = 9 }));
        Assert.Equal(9, March(259, 741, front with { Urgency = .42 }));
        Assert.Equal(0, March(259, 741, front with { Urgency = .42 }, 10));
        Assert.Equal(0, March(259, 741, front with { Urgency = .42, Reinforce = false }));
        // The parent can spare a full squad. The final transport share cannot.
        Assert.Equal(0, March(500, 500, front, capacity: 9));
        Assert.Equal(10, March(500, 500, front, capacity: 10));
        Assert.Equal(9, March(500, 500, front with { AidRequested = 9 }, capacity: 9));
        Assert.Equal(0, March(500, 500, front with { Urgency = .42 }, 10, capacity: 9));
        Assert.Equal(9, March(500, 500, front with { RegionId = "IQ-BA", Reinforce = false }, capacity: 9));
    }

    [Fact]
    public void ReinforcementChecksEveryDetachmentOfTheParentOnThatFront()
    {
        var world = February.Value;
        var state = world.Security!;
        var today = world.Date;
        var day = new MovementDay(Scenario, state, world.Countries.ToDictionary(c => c.Id), today, null, null);
        var network = new FormationNetwork([new("IQ-BG", "KW-JA")]);
        var field = new FieldOperations(Scenario, network);
        var force = state.Defense.Single(d => d.CountryId == "IRQ") with { ActivePersonnel = 10000, ApprovedMonthlyBudget = 500 };
        var front = new FormationFront("first", "KW-JA", "IRQ", .8, false, true, Objective: true, Opponent: "KWT");
        var ordered = field.Plan(force, [front], state, day);
        var deployment = new FormationDeployments(Scenario, network);
        var parent = new ArmyFormation("one", "IQ-BG", MilitaryBranch.Land, 9000);
        var old = new ArmyFormation("old", "KW-JA", MilitaryBranch.Land, 500, Mission: new("first", "KW-JA", false),
            DetachmentOf: parent.Id);
        var sent = old with { Id = "sent", Movement = new("KW-JA", today.AddDays(1), "move", StartedOn: today) };
        var sea = old with { Id = "sea", Mission = new("first", "KW-JA", false, new("port", "dock", 0, 500, 3)) };
        int Count(bool reinforce, params ArmyFormation[] columns)
        {
            var groups = ImmutableArray.CreateBuilder<ArmyFormation>();
            groups.Add(parent);
            groups.AddRange(columns);
            var roster = new FormationDeployments.DispatchRoster(groups, today);
            Assert.Equal(columns.Sum(c => (long)c.Personnel), roster.Detached(parent.Id));
            int Dispatch(FormationDeployments.DispatchRoster? index) =>
                deployment.AllocateGround(ordered, groups, [front with { Reinforce = reinforce }],
                    ["KW-JA"], day, _ => false, 10000, today, _ => 8000, roster: index).Count;
            var count = Dispatch(roster);
            Assert.Equal(Dispatch(null), count);
            return count;
        }
        Assert.Equal(0, Count(false, old));
        Assert.Equal(1, Count(true, old));
        Assert.Equal(0, Count(true, sent, old));
        Assert.Equal(0, Count(true, old, sea));
        var recalled = sea with { Mission = sea.Mission! with { Lift = sea.Mission.Lift! with { Returning = true } } };
        Assert.Equal(1, Count(false, recalled));
        Assert.Equal(1, Count(true, old, recalled));
        Assert.Equal(0, Count(true, sent, recalled));
        Assert.Equal(1, Count(true, old, sent with { Mission = new("other", "KW-JA", false) }));
    }

    [Fact]
    public void OperationPlannerOrdersAreStableAndReserveSurvivesTwoFronts()
    {
        var world = February.Value;
        var state = world.Security!;
        var force = state.Defense.Single(d => d.CountryId == "IRQ") with { ActivePersonnel = 10000, ApprovedMonthlyBudget = 500 };
        var network = new FormationNetwork([new("IQ-BG", "KW-JA"), new("IQ-BG", "KW-FA")]);
        var field = new FieldOperations(Scenario, network);
        var day = new MovementDay(Scenario, state, world.Countries.ToDictionary(c => c.Id), world.Date, null, null);
        var a = new FormationFront("first", "KW-JA", "IRQ", .8, false, true, Objective: true, Opponent: "KWT");
        var b = a with { BattleId = "second", RegionId = "KW-FA", Objective = false };
        var ordered = field.Plan(force, [a, b], state, day);
        var plan = ordered.Operations!;
        Assert.Equal("first", Assert.Single(plan.Orders, o => o.Main).Battle);
        Assert.Equal(1, plan.Orders.Sum(o => o.Share), 8);
        Assert.Equal(JsonSerializer.Serialize(plan), JsonSerializer.Serialize(field.Plan(force, [b, a], state, day).Operations));
        FormationFront[] requests = [b with { Limited = true }, a with { Commitment = 0 }, b, a, b with { Urgency = .9 }];
        var original = requests.ToArray();
        Assert.Equal(JsonSerializer.Serialize(plan), JsonSerializer.Serialize(field.Plan(force, requests, state, day).Operations));
        Assert.Equal(original, requests);
        Assert.Same(ordered, field.Plan(ordered, [a, b], state, day));
        Assert.NotSame(ordered, field.Plan(ordered, [a with { Urgency = .9 }, b], state, day));
        var demobilized = field.Plan(ordered with { ActivePersonnel = 0 }, [a, b], state, day);
        Assert.Null(demobilized.Operations);
        Assert.Null(demobilized.Command);
        Assert.Same(demobilized, field.Plan(demobilized, [a, b], state, day));
        var saved = JsonSerializer.Deserialize<OperationPlan>(JsonSerializer.Serialize(plan));
        Assert.Equal(plan.Orders.ToArray(), saved!.Orders.ToArray());
        var units = ImmutableArray.CreateBuilder<ArmyFormation>();
        units.Add(new("one", "IQ-BG", MilitaryBranch.Land, 10000));
        var orders = new FormationDeployments(Scenario, network).AllocateGround(ordered, units, [a, b],
            ["KW-JA", "KW-FA"], day, _ => false, 10000, day.Date, _ => 8000);
        Assert.Equal(2, orders.Count);
        Assert.True(orders.Single(o => o.Front == a).People > orders.Single(o => o.Front == b).People);
        Assert.InRange(orders.Sum(o => o.People), 1, 10000 - (int)Math.Ceiling(plan.Reserve * 10000));
    }

    [Theory]
    [InlineData("IRQ", "IQ-BG", "IQ-BA", "KW-JA", "KW-FA")]
    [InlineData("IND", "IN-PB", "IN-RJ", "PK-PB", "PK-SD")]
    public void TwoFrontsReceiveTheirTransportSharesBeforeUsingSpareCapacity(
        string country, string west, string east, string first, string second)
    {
        var world = February.Value;
        var state = world.Security!;
        var network = new FormationNetwork([new(west, first), new(east, second)]);
        var deployments = new FormationDeployments(Scenario, network);
        var singleSource = new FormationDeployments(Scenario, new FormationNetwork([new(west, first), new(west, second)]));
        var a = new FormationFront("first", first, country, .5, false, true);
        var b = new FormationFront("second", second, country, .5, false, true);
        var force = state.Defense.Single(d => d.CountryId == country) with
        {
            ActivePersonnel = 2000,
            ApprovedMonthlyBudget = 500,
            Deployment = new(0, 0, 0, 2000, []),
            Operations = new(world.Date, .25, [
                new(a.BattleId, first, true, 90, 50, 50, "Deploy", false, false, .5, null),
                new(b.BattleId, second, false, 70, 50, 50, "Deploy", false, false, .5, null)])
        };
        (int First, int Second) March(int slots, int support, int secondNeed = 1000,
            double freight = double.PositiveInfinity, double westRate = 1, double eastRate = 1, int detached = 0,
            int firstNeed = 1000, bool sameParent = false)
        {
            var day = new MovementDay(Scenario, state, world.Countries.ToDictionary(c => c.Id), world.Date, null, null);
            var units = ImmutableArray.CreateBuilder<ArmyFormation>();
            units.Add(new("heavy", west, MilitaryBranch.Land, 1000 - detached, Mobility: GroundMobility.Mechanized));
            units.Add(new("light", east, MilitaryBranch.Land, 1000 - detached, Mobility: GroundMobility.Infantry));
            if (detached > 0)
            {
                units.Add(new("heavy-post", first, MilitaryBranch.Land, detached, HomeRegionId: west,
                    Mobility: GroundMobility.Mechanized, Mission: new("old", first, true), DetachmentOf: "heavy"));
                units.Add(new("light-post", second, MilitaryBranch.Land, detached, HomeRegionId: east,
                    Mobility: GroundMobility.Infantry, Mission: new("old", second, true), DetachmentOf: "light"));
            }
            var planner = sameParent ? singleSource : deployments;
            var orders = planner.AllocateGround(force, units, [a, b], [first, second], day, _ => false,
                slots, day.Date, f => f == b ? secondNeed : firstNeed,
                support: new(support, freight, new Dictionary<string, double> { [first] = westRate, [second] = eastRate }));
            Assert.True(orders.Sum(o => o.People * DeploymentLogistics.Load(units[o.Index])) <= slots + 1e-7);
            Assert.True(orders.Sum(o => o.People) <= support);
            Assert.True(orders.Sum(o => o.People / (o.Front == a ? westRate : eastRate)) <= freight + 1e-7);
            return (orders.Where(o => o.Front == a).Sum(o => o.People), orders.Where(o => o.Front == b).Sum(o => o.People));
        }
        Assert.Equal((230, 300), March(690, 2000));
        Assert.Equal((160, 160), March(690, 320));
        Assert.Equal((750, 750), March(2250, 2000));
        Assert.Equal((437, 30), March(690, 2000, 30));
        Assert.Equal((400, 200), March(3000, 2000, freight: 400, westRate: 2));
        Assert.Equal((200, 400), March(3000, 2000, freight: 400, eastRate: 2));
        Assert.Equal((740, 30), March(3000, 2000, 30, 400, 2));
        Assert.Equal((306, 200), March(690, 2000, freight: 400, westRate: 2));
        // Two half-squads on different routes cannot reinforce one another.
        Assert.Equal((10, 0), March(690, 10, detached: 100));
        Assert.Equal((10, 10), March(690, 20, detached: 100));
        // The first sector has room for only half a squad. It can't borrow
        // troops at another base, but a common parent can send ten to the second.
        Assert.Equal((0, 0), March(690, 10, detached: 100, firstNeed: 5));
        Assert.Equal((0, 10), March(690, 10, detached: 100, firstNeed: 5, sameParent: true));
        Assert.Equal((0, 0), March(690, 10, 9, detached: 100, firstNeed: 5, sameParent: true));
        Assert.Equal((0, 0), March(690, 10, freight: 9, detached: 100, firstNeed: 5, sameParent: true));
    }

    [Theory]
    [InlineData("IRQ", "IQ-BG", "IQ-BA")]
    [InlineData("IND", "IN-PB", "IN-RJ")]
    public void OverlappingFrontsShareTheirGarrisonAndTheSameSupplyCorridor(string country, string region, string origin)
    {
        var world = February.Value;
        var state = world.Security!;
        var network = new FormationNetwork([new(origin, region)]);
        var deployment = new FormationDeployments(Scenario, network);
        var a = new FormationFront("first", region, country, .5, false, true);
        var b = new FormationFront("second", region, country, .5, false, true);
        var force = state.Defense.Single(d => d.CountryId == country) with
        {
            ActivePersonnel = 1400,
            ApprovedMonthlyBudget = 500,
            Deployment = null,
            DeploymentSupply = null,
            Operations = new(world.Date, .25, [
                new(a.BattleId, region, true, 90, 50, 50, "Deploy", false, false, .5, null),
                new(b.BattleId, region, false, 70, 50, 50, "Deploy", false, false, .5, null)])
        };
        var groups = ImmutableArray.CreateBuilder<ArmyFormation>();
        groups.Add(new("local-b", region, MilitaryBranch.Land, 101));
        groups.Add(new("local-a", region, MilitaryBranch.Land, 299));
        groups.Add(new("remote", origin, MilitaryBranch.Land, 1000));

        (int LocalA, int LocalB, int MarchA, int MarchB) Dispatch(int room, int needA = 500, int needB = 500)
        {
            var day = new MovementDay(Scenario, state, world.Countries.ToDictionary(c => c.Id), world.Date, null, null);
            var orders = deployment.AllocateGround(force, groups, [a, b], [region], day, _ => false,
                1000, world.Date, f => f == a ? needA : needB, regionalRoom: _ => room);
            foreach (var group in orders.GroupBy(o => o.Index))
                Assert.InRange(group.Sum(o => o.People), 1, groups[group.Key].Personnel);
            Assert.Distinct(orders.Select(o => (o.Index, o.Front.BattleId)));
            int Count(FormationFront front, bool local) =>
                orders.Where(o => o.Front == front && (o.Route.Days == 0) == local).Sum(o => o.People);
            return (Count(a, true), Count(b, true), Count(a, false), Count(b, false));
        }
        Assert.Equal((200, 200, 150, 150), Dispatch(300));
        Assert.Equal((200, 200, 300, 300), Dispatch(1000));
        Assert.Equal((100, 300, 0, 0), Dispatch(0, 250, 750));
        Assert.Equal((0, 400, 0, 100), Dispatch(300, 0));
        groups[1] = groups[1] with { RestUntil = world.Date.AddDays(1) };
        Assert.Equal((51, 50, 150, 150), Dispatch(300));
    }

    [Fact]
    public void OperationPlannerWithdrawalRequiresAnExitAndProtectsTheHomeFront()
    {
        var depleted = new FieldForce(900, 600, .1, .1, .2, .2, .9, .5, 0, 0, .5, .5, 0, 0, 11, 0, 1, 50, .5, 0, 0, 0, 0, 0, 0);
        var f = new FormationFront("battle", "region", "A", .2, true, true, depleted, ActiveDays: 30);
        Assert.Equal("Withdraw", FieldOperations.Decompose(f, false, false, true, true));
        Assert.Equal("Resupply", FieldOperations.Decompose(f, true, false, true, true));
        Assert.Equal("Resupply", FieldOperations.Decompose(f with { Condition = depleted with { Routes = 0 } },
            false, false, true, true));
    }
}
