using System.Collections.Immutable;
using System.Text.Json;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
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
        var influence = FieldOperations.Influence([("here", 100)], r => r == "here" ? ["locked", "open"] : ["next"],
            r => r != "locked");
        Assert.DoesNotContain("locked", influence.Keys);
        Assert.Equal(42, influence["open"], 6);
        Assert.Equal(17.64, influence["next"], 6);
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
