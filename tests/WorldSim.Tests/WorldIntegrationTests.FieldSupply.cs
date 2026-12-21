using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void FieldColumnsShareTheSameBottleneckEvenAcrossCountries()
    {
        FieldOperations.Column a = new("north", "ally", 60, [["depot", "pass"]]);
        FieldOperations.Column b = new("south", "home", 30, [["other", "pass"]]);
        FieldOperations.Column c = new("east", "home", 75, [["free"]]);
        double Capacity(string r) => r == "pass" ? 45 : 100;
        var sent = FieldOperations.Deliver([a, b, c], Capacity);
        Assert.Equal(30, sent[("north", "ally")]);
        Assert.Equal(15, sent[("south", "home")]);
        Assert.Equal(75, sent[("east", "home")]);
        var reversed = FieldOperations.Deliver([c, b, a], Capacity);
        foreach (var (key, amount) in sent) Assert.Equal(amount, reversed[key]);
    }

    [Fact]
    public void FieldSpareCorridorReceivesTheUnsentPartOfAColumn()
    {
        FieldOperations.Column a = new("north", "home", 80, [["blocked"], ["spare"]]);
        FieldOperations.Column b = new("south", "home", 60, [["spare"]]);
        var sent = FieldOperations.Deliver([a, b], r => r == "blocked" ? 0 : 125);
        Assert.Equal(125, sent.Values.Sum(), 9);
        Assert.InRange(sent[("north", "home")], 65, 80);
        Assert.InRange(sent[("south", "home")], 45, 60);
        var closed = FieldOperations.Deliver([a, b], _ => 0);
        Assert.All(closed.Values, load => Assert.Equal(0, load));
    }

    [Fact]
    public void FieldCorridorCapacityRespondsToQualityRailAndDamage()
    {
        var road = new RegionalTransport(70, 65, 0, 0, 100, null);
        var capacity = FieldOperations.Throughput(road, 1, 1);
        Assert.True(FieldOperations.Throughput(road with { MotorwayQuality = 25 }, 1, 1) < capacity);
        Assert.True(FieldOperations.Throughput(road with { RailAccess = 50, RailQuality = 80 }, 1, 1) > capacity);
        Assert.Equal(capacity * .4, FieldOperations.Throughput(road, .8, .5), 9);
        Assert.Equal(0, FieldOperations.Throughput(road, 1, 0));
    }

    [Fact]
    public void FieldCutRequiresEnemyActionAndNoDetour()
    {
        var graph = new Dictionary<string, string[]>
        {
            ["hub"] = ["bridge", "detour"],
            ["bridge"] = ["hub", "front"],
            ["detour"] = ["hub", "front"],
            ["front"] = ["bridge", "detour", "town"],
            ["town"] = ["front"],
            ["island"] = []
        };
        HashSet<string> Separated(HashSet<string> cuts) =>
            FieldOperations.Separated("hub", r => graph[r], _ => true, cuts);
        Assert.Empty(Separated([]));
        Assert.DoesNotContain("town", Separated(["bridge"]));
        var ring = Separated(["bridge", "detour"]);
        Assert.Contains("front", ring);
        Assert.Contains("town", ring);
        Assert.DoesNotContain("island", ring);
        Assert.DoesNotContain("front", Separated(["detour"]));
    }

    [Fact]
    public void FieldLossOfTheRearCutsOffEvenALocalDepotAndRecoveryReopensIt()
    {
        var engine = new WorldEngine(Scenario);
        var world = engine.Declare(engine.Create(), "RUS", "UKR", null);
        var state = world.Security!;
        var war = WorldEngine.Pair(Scenario, state, "RUS", "UKR")!;
        var country = Scenario.Countries.Single(c => c.Id == "UKR");
        var home = country.Regions.MaxBy(r => r.Population)!.Id;
        var area = country.Regions.Where(r => r.Id != home).Take(3).ToArray();
        var bridge = area[0].Id;
        var town = area[1].Id;
        var front = area[2].Id;
        var fields = new FieldOperations(Scenario, new([new(home, bridge), new(bridge, town), new(town, front)],
            Ports: [town]));
        var day = world.Date;
        MovementDay Traffic(SecurityState input) => new(Scenario, input, world.Countries.ToDictionary(c => c.Id),
            day, null, null);
        var blocked = state with
        {
            Occupations = [new(bridge, "UKR", "RUS", war.Id, war.ActiveWarId ?? war.Id, "rear", day)]
        };
        var cut = Traffic(blocked);
        foreach (var site in new[] { town, front })
        {
            var isolated = fields.LandAccess("UKR", site, cut, []);
            Assert.True(isolated.CutOff);
            Assert.Equal(0, isolated.Routes);
            Assert.InRange(isolated.Capacity, 0, .1);
            var restored = fields.LandAccess("UKR", site, Traffic(state), []);
            Assert.False(restored.CutOff);
            Assert.True(restored.Routes > 0);
        }

        var battle = war.Battles.Single() with { RegionId = town, Administrator = "UKR" };
        var side = war.SideA == "UKR" ? ConflictSide.A : ConflictSide.B;
        var forces = state.Defense.ToDictionary(d => d.CountryId);
        var participants = new[]
        {
            new BattleParticipation(war.SideA, ConflictSide.A, .01, 50, 50, null, 1000),
            new BattleParticipation(war.SideB, ConflictSide.B, .01, 50, 50, null, 1000)
        };
        var members = participants.ToLookup(_ => battle.Id);
        FieldFront Advance(SecurityState snapshot)
        {
            var traffic = Traffic(snapshot);
            fields.PlanSupply([(war, battle)], members, forces, traffic, null);
            var (line, _) = fields.Advance(war, battle, [.. participants], forces, traffic, snapshot, day,
                new(0, 0, 0, 0, 0, 0, 1, 0));
            battle = battle with { Line = line, ActiveDays = battle.ActiveDays + 1 };
            day = day.AddDays(1);
            return line;
        }
        var normal = Advance(state);
        var firstCut = Advance(blocked);
        var continued = Advance(blocked);
        var relief = Advance(state);
        Assert.Equal("Land blockade", firstCut.Phase);
        Assert.Equal(2, continued.Side(side).CutOffDays);
        Assert.True(continued.Side(side).Delivery < normal.Side(side).Delivery);
        Assert.Equal("Land access restored", relief.Phase);
        Assert.Equal(0, relief.Side(side).CutOffDays);
        Assert.True(relief.Side(side).Delivery > continued.Side(side).Delivery);
    }

    [Fact]
    public void FieldWeekdayUsesTheActualRegionalRoadAndRailNetwork()
    {
        var engine = new WorldEngine(Scenario);
        var opening = engine.Create();
        var battle = WorldEngine.Pair(Scenario, opening.Security!, "ETH", "ERI")!.Battles.Single();
        FieldForce Run(double quality)
        {
            var site = opening.Regions.Single(r => r.Id == battle.RegionId);
            var modified = site with { Transport = new(quality, quality, quality, quality, 100, null) };
            var next = engine.Advance(opening with { Regions = opening.Regions.Replace(site, modified) }, false);
            Assert.NotEqual(1, next.Date.Day);
            var report = Assert.Single(next.Security!.BattleUpdates, u => u.BattleId == battle.Id);
            return Assert.IsType<FieldFront>(report.Line).Left;
        }
        var weak = Run(0);
        var strong = Run(100);
        Assert.Equal(weak.Committed, strong.Committed);
        Assert.True(weak.Congestion > 0);
        Assert.Equal(0, strong.Congestion);
        Assert.True(strong.Delivery > weak.Delivery);
        Assert.Equal(0, weak.CutOffDays);
        Assert.Equal(.25, FieldOperations.LoadFactor(0, null));
        Assert.Equal(1, FieldOperations.LoadFactor(1, null));
        Assert.True(FieldOperations.LoadFactor(1, weak) < FieldOperations.LoadFactor(1, null));
        Assert.True(FieldOperations.LoadFactor(.12, weak) < FieldOperations.LoadFactor(.65, weak));
    }

    [Fact]
    public void FieldSupplyPlansSharedLoadsBeforeResolvingEitherBattle()
    {
        var engine = new WorldEngine(Scenario);
        var world = engine.Declare(engine.Create(), "RUS", "UKR", null);
        var state = world.Security!;
        var war = WorldEngine.Pair(Scenario, state, "RUS", "UKR")!;
        var hub = Scenario.Countries.Single(c => c.Id == "UKR").Regions.MaxBy(r => r.Population)!.Id;
        var first = war.Battles.Single() with { RegionId = hub, Id = "one", MandatedIntensity = BattleIntensity.High };
        var second = first with { Id = "two" };
        var members = new[] { first, second }.SelectMany(battle => new[]
        {
            (battle.Id, Entry: new BattleParticipation("UKR", ConflictSide.B, .25, 50, 50, null, 15000)),
            (battle.Id, Entry: new BattleParticipation("RUS", ConflictSide.A, .1, 50, 50, null, 1000))
        }).ToLookup(row => row.Id, row => row.Entry);
        var force = state.Defense.Single(d => d.CountryId == "UKR") with { Stores = null };
        var defense = new Dictionary<string, DefenseState> { ["UKR"] = force };
        var fields = new FieldOperations(Scenario, Scenario.Security!.FormationNetwork!);
        var traffic = new MovementDay(Scenario, state, world.Countries.ToDictionary(c => c.Id), world.Date, null, null);
        var observed = world.Regions.Single(r => r.Id == hub) with { Transport = new(0, 0, 0, 0, 0, null) };
        fields.PlanSupply([(war, first), (war, second)], members, defense, traffic, [observed]);
        var a = traffic.Supplies[(first.Id, "UKR")];
        var b = traffic.Supplies[(second.Id, "UKR")];
        Assert.Equal([hub], Assert.IsType<string[]>(a.Route));
        Assert.Equal(a.Route, b.Route);
        Assert.Equal(a, b with { Route = a.Route });
        Assert.InRange(a.Congestion, .39, .7);
        Assert.Equal(1, a.Congestion + a.Capacity, 9);
        Assert.False(a.CutOff);
    }
}
