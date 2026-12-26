using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void FormationTravelBatchAgreesAtCapacityAndRoundingBoundaries()
    {
        double[] supply = [.. Enumerable.Range(0, 131).Select(i => i / 130d)];
        double[] held = [.. supply.Select((x, i) => i % 3 == 0 ? x * .25 : i % 5 == 0 ? .25 : .01)];
        double[] handling = [.. supply.Select((_, i) => i * 4096d)];
        var expected = supply.Select((x, i) => Math.Floor(Math.Max(0, .25 * x - held[i]) * handling[i])).ToArray();
        foreach (var simd in new[] { false, true })
        {
            using var mode = new NumericBatch.Scope(simd);
            var actual = supply.ToArray();
            NumericBatch.LiftCapacity(actual, held, handling);
            Assert.Equal(expected, actual);
        }
    }

    [Fact]
    public void FormationTravelRespectsCompetingReservationsAndThePlanningSnapshot()
    {
        var world = February.Value;
        var day = new MovementDay(Scenario, world.Security!, world.Countries.ToDictionary(c => c.Id),
            world.Date, null, null);
        var sites = Scenario.CivilTransport!.Terminals.Where(t => t.Mode == "port").Take(180).ToArray();
        var ranked = new Dictionary<string, int>();
        day.RankTerminals(sites, ranked);
        var terminal = sites.First(t => ranked[t.Id] > 4);
        var opening = ranked[terminal.Id];
        Assert.Equal(opening, day.Available(terminal));
        day.Reserve(terminal, 1e9, "first");
        Assert.Equal(0, day.Available(terminal));
        Assert.Equal(opening, ranked[terminal.Id]);
        day.RankTerminals(sites, ranked);
        Assert.Equal(0, ranked[terminal.Id]);
        Assert.Equal(0, day.Load(terminal, 42, "second"));
        var closed = day.ClosedForPlanning();
        Assert.All(world.Regions, r => Assert.Equal(day.Blocked(r.Id), closed.Contains(r.Id)));
    }

    [Fact]
    public void FormationTravelEmbarkationKeepsStableTiesAfterPartialLoads()
    {
        var ranks = new OverseasCalendar.EmbarkationRanks(null);
        ArmyFormation Unit(string id, int people) => new(id, "a", MilitaryBranch.Land, people);
        var first = Unit("z", 300);
        var next = Unit("a", 200);
        var last = Unit("c", 200);
        ranks.Add(first);
        ranks.Add(next);
        ranks.Add(last);
        Assert.Equal([first, next, last], ranks.Ranked("port", false).ToArray());
        Assert.Equal([first, next, last], ranks.Ranked("second", true).ToArray());
        var smaller = first with { Personnel = 200 };
        ranks.Update(first, smaller);
        Assert.Equal([smaller, next, last], ranks.Ranked("port", false).ToArray());
        ranks.Update(smaller, smaller with { Personnel = 99 });
        ranks.Update(last, null);
        Assert.Equal(["a", "z"], ranks.Ranked("port", false).Select(u => u.Id).ToArray());
        Assert.Equal(["a", "z"], ranks.Ranked("second", true).Select(u => u.Id).ToArray());
    }

    [Fact]
    public void FirstReliefPrefersAnEarlierArrivalAndRetainsTheOriginalPortAsFallback()
    {
        var ranks = new OverseasCalendar.EmbarkationRanks(null);
        var local = new ArmyFormation("local", "west", MilitaryBranch.Land, 500);
        ranks.Add(local with { Id = "detached", Personnel = 20 });
        ranks.Add(local);
        ranks.Add(local with { Id = "other", RegionId = "south", Personnel = 150 });
        ranks.Add(local with { Id = "small", RegionId = "north", Personnel = 21 });
        var ready = ranks.AtPort(g => OverseasCalendar.Embarkable(g, 0, .25, true));
        Assert.Same(local, ready["west"]);
        Assert.False(ready.ContainsKey("north"));
        static CivilTerminal Port(string region) => new(region, region, "port", region, 0, 0, new(1, 0, 0));
        CivilTerminal[] sites = [Port("north"), Port("west"), Port("south")];
        static int Days(CivilTerminal t) => t.RegionId switch { "north" => 18, "west" => 21, _ => 28 };
        Assert.False(OverseasCalendar.EarlierRelief(sites, 0, 3, ready, Days));
        Assert.True(OverseasCalendar.EarlierRelief(sites, 0, 86, ready, Days));
        Assert.Equal(["west", "north", "south"], sites.Select(t => t.Id));
        Assert.False(OverseasCalendar.EarlierRelief(sites, 0, 0, ready, Days));
        ranks.Update(local, null);
        Assert.False(ranks.AtPort(g => OverseasCalendar.Embarkable(g, 0, .25, true)).ContainsKey("west"));
    }

    [Fact]
    public void MarchFieldRepairsAsymmetricCostsWithoutChangingTieBreaks()
    {
        int[][] graph = [[2, 1], [3, 0], [3, 0], [2, 1]];
        var toll = 1d;
        var detour = 1d;
        var field = new MarchField(3, r => graph[r], (from, to) => (from, to) switch
        {
            (1, 3) => toll,
            (2, 3) => detour,
            (3, _) => 5,
            _ => 1
        });
        Assert.Equal([0, 1, 3], field.Path(0)!);
        toll = 2;
        field.Changed(1);
        Assert.Equal([0, 2, 3], field.Path(0)!);
        detour = double.PositiveInfinity;
        field.Changed(2);
        Assert.Equal([2, 0, 1, 3], field.Path(2)!);
        detour = 2;
        field.Changed(3);
        Assert.Equal([0, 1, 3], field.Path(0)!);
        detour = .5;
        field.Changed(3);
        Assert.Equal([0, 2, 3], field.Path(0)!);
    }

    [Fact]
    public void MarchFieldReopensAnUnreachableIslandAcrossPages()
    {
        int[] Neighbours(int i) => i == 2048 ? [1] : i == 1 ? [0, 2048] : [1];
        var closed = true;
        var field = new MarchField(0, Neighbours, (a, b) => closed && a == 2048 ? double.PositiveInfinity : 1);
        Assert.Null(field.Path(2048));
        closed = false;
        field.Changed(2048);
        Assert.Equal([2048, 1, 0], Assert.IsType<int[]>(field.Path(2048)));
        closed = true;
        field.Changed(2048);
        Assert.Null(field.Path(2048));
    }

    [Fact]
    public void BattlePlanningScalesWithIndependentJobsAndCoalitionSize()
    {
        Assert.Equal(1, SecuritySimulation.PlanningWorkers(100, 800, 1));
        Assert.Equal(1, SecuritySimulation.PlanningWorkers(2, 100, 4));
        Assert.Equal(1, SecuritySimulation.PlanningWorkers(6, 12, 4));
        Assert.Equal(2, SecuritySimulation.PlanningWorkers(6, 26, 4));
        Assert.Equal(4, SecuritySimulation.PlanningWorkers(80, 200, 16));
    }
}
