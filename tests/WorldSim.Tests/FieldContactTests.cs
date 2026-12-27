using System.Collections.Immutable;
using WorldSim.Core;
using WorldSim.Data;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed class FieldContactTests
{
    [Theory]
    [InlineData(1, 100, 1, .32)]
    [InlineData(3, 0, 1, .32)]
    [InlineData(3, 100, 0, .4)]
    [InlineData(3, 100, 1, .25)]
    public void WeeklyReserveChoicesRetainTheSeededPlanAcrossOtherCommands(int count, int confidence,
        double supply, double expected)
    {
        var date = new DateOnly(2000, 1, 1);
        var orders = Enumerable.Range(0, count).Select(i =>
            new FrontOrder($"b{i}", "region", i == 0, 1, confidence, 45, "Advance", true, false, 1d / count, null)).ToArray();
        Assert.Equal(expected, ReserveSearch.Choose(42, date, "A", orders, supply));
        ReserveSearch.Choose(5, date.AddDays(1), "B", orders, 1 - supply);
        Assert.Equal(expected, ReserveSearch.Choose(42, date, "A", orders, supply));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OpeningStoresAreSharedOnlyBySuppliedFrontsAgainstThePreparedOpponent(bool reverse)
    {
        var scenario = ScenarioLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "scenarios", "10-m4-laboratory.json"));
        var world = new WorldEngine(scenario).Create();
        var date = world.Date.AddDays(1);
        var network = scenario.Security!.FormationNetwork!;
        var field = new FieldOperations(scenario, network with { Links = [new("ARV-02", "LYD-01")] });
        var home = new BattleState("defence", "ARV-02", "ARV", date, 0, 0, 0, 0, []);
        var border = home with { Id = "border", RegionId = "LYD-01", Administrator = "LYD" };
        var war = new DisputeState("war", "war", "ARV", "LYD", "", "", 0, 0, date, null, null, "", [home, border],
            Initiator: "LYD", Partners: [new("VES", "LYD", "LYD", date, "Joint declaration", true)]);
        var state = world.Security! with { Disputes = [war] };
        var force = state.Defense.Single(d => d.CountryId == "ARV") with
        {
            Assembly = new("LYD", world.Date, ["ARV-02"], 600, 300, 200)
        };
        var countries = world.Countries.ToDictionary(c => c.Id);
        var day = new MovementDay(scenario, state, countries, date, null, null);
        var blocked = new MovementDay(scenario, state with { BufferRegions = ["ARV-02"] }, countries, date, null, null);
        field.ReserveOpening(force, war, border, ConflictSide.A, 600, blocked, []);
        Assert.Null(blocked.OpeningStores);
        field.ReserveOpening(force, war, home with { ActiveDays = 1 }, ConflictSide.A, 500, day, []);
        field.ReserveOpening(force, war, home with { LocalParties = new("ARV", "VES") }, ConflictSide.A, 500, day, []);
        field.ReserveOpening(force, war, border with { RegionId = "VES-01" }, ConflictSide.A, 500, day, []);
        Assert.Null(day.OpeningStores);
        foreach (var b in reverse ? war.Battles.Reverse() : war.Battles)
            field.ReserveOpening(force, war, b, ConflictSide.A, b == home ? 900 : 600, day, []);
        var issue = Assert.Single(day.OpeningStores!).Value;
        issue.Divide();
        Assert.Equal(360, issue.For(home.Id));
        Assert.Equal(240, issue.For(border.Id));
        var updates = ImmutableArray.CreateBuilder<BattleDay>();
        updates.Add(new(home.Id, date, "Active", 0, 0, 1, null, "", Calculation: new(0, 0, 0, 0, 0, 0, 1, 0)));
        updates.Add(new(border.Id, date, "Suspended", 0, 0, 0, null, ""));
        var part = Assert.Single(FieldOperations.SettleOpening([force], day.OpeningStores!, updates));
        Assert.Equal(force.Assembly with { Stores = 240, Equipment = 120, Ammunition = 80 }, part.Assembly);
        updates[1] = updates[1] with { Calculation = updates[0].Calculation };
        Assert.Null(Assert.Single(FieldOperations.SettleOpening([force], day.OpeningStores!, updates)).Assembly);
    }

    [Fact]
    public void AlliedSupportRespectsCommandRangeWithoutAbandoningExistingPositions()
    {
        var scenario = ScenarioLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "scenarios", "10-m4-laboratory.json"));
        var world = new WorldEngine(scenario).Create();
        var date = world.Date;
        var network = scenario.Security!.FormationNetwork!;
        // The laboratory has public ferries. Restrict its sea lanes to the
        // fleet for this case and provide one accessible land crossing.
        var roads = network with
        {
            Links = [.. network.Links.Select(l => l.SeaCrossing ? l with { FleetOnly = true } : l),
                new("ARV-02", "LYD-01")]
        };
        var field = new FieldOperations(scenario, roads);
        var first = new BattleState("near", "LYD-01", "LYD", date, 0, 0, 0, 0, [0]);
        var second = first with { Id = "island", RegionId = "VES-01", Administrator = "VES" };
        var war = new DisputeState("war", "war", "LYD", "VES", "", "", 0, 0, date, null, null, "", [first, second],
            Initiator: "LYD", Partners: [new("ARV", "LYD", "LYD", date, "Joint declaration", true)]);
        var force = world.Security!.Defense.Single(d => d.CountryId == "ARV");
        var unit = new ArmyFormation("reserve", "ARV-02", MilitaryBranch.Land, 2000);
        var near = new FormationFront("near", "LYD-01", "ARV", .1, false, true, Effort: 1, Principal: false);
        var island = near with { BattleId = "island", RegionId = "VES-01", Objective = true };
        string[] Select(FormationFront other, ImmutableArray<ArmyFormation> units, bool closed = false,
            ImmutableArray<CoalitionMandate>? standing = null)
        {
            var national = force with
            {
                ActivePersonnel = 2000,
                Composition = new([], [], null, "test", EvidenceStatus.Estimated, Formations: units)
            };
            var snapshot = world.Security with { Defense = [national], Disputes = [war], BufferRegions = closed ? ["LYD-01"] : null };
            var traffic = new MovementDay(scenario, snapshot, world.Countries.ToDictionary(c => c.Id), date, null, null);
            var guard = near with { CountryId = "LYD", Principal = true };
            var escort = other with { CountryId = "VES", Principal = true };
            FormationFront[] buffer = [near, guard, other, escort];
            ArraySegment<FormationFront>[] requests = [new(buffer, 0, 2), new(buffer, 2, 2)];
            field.ConcentrateSupport(requests, i => (war, war.Battles[i], i == 1 ? standing : null),
                new Dictionary<string, DefenseState> { ["ARV"] = national }, traffic, null);
            Assert.Equal(guard, requests[0][^1]);
            Assert.Equal(escort, requests[1][^1]);
            return requests.SelectMany(r => r).Where(f => f.CountryId == "ARV").Select(f => f.BattleId).ToArray();
        }

        Assert.Equal(["near"], Select(island, [unit]));
        Assert.Empty(Select(island, [unit], closed: true));
        Assert.Equal(["island"], Select(island with { Principal = true }, [unit]));
        Assert.Equal(["island"], Select(island, [unit], standing: [new("ARV", ConflictSide.A, date, null, .1, "Guard")]));
        Assert.Equal(["near"], Select(island, [unit], standing: [new("ARV", ConflictSide.A, date, date, .1, "Guard")]));
        Assert.Equal(["island"], Select(island, [unit with { Mission = new("island", "VES-01", false) }]));
        field = new FieldOperations(scenario, network);
        Assert.Equal(["island"], Select(island, [unit]));
    }

    [Fact]
    public void ABlockedOrDivertedMarchDoesNotCoverAFront()
    {
        var date = new DateOnly(2000, 3, 10);
        var battle = new BattleState("sector", "front", "B", date, 0, 0, 0, 0, [0]);
        var war = new DisputeState("war", "war", "A", "B", "", "", 0, 0, date, null, null, "", [battle]);
        var order = new FormationMovement("front", date.AddDays(4), "march", MarchPurpose.Deployment);
        var unit = new ArmyFormation("column", "base", MilitaryBranch.Land, 100, order, Mission: new("sector", "front", false));
        bool EnRoute(ArmyFormation group, bool includePresent = false) => FieldOperations.EnRoute(war,
            new("A", 100, 0, 0, 60, Composition: new([], [], null, "test", default, Formations: [group])), includePresent);
        Assert.True(EnRoute(unit));
        Assert.Equal(4, DeploymentLogistics.IncomingDays(unit, date));
        var delayed = unit with { Movement = order with { Waiting = "Rest", WaitingDays = 1 } };
        Assert.True(EnRoute(delayed));
        Assert.Equal(0, DeploymentLogistics.IncomingDays(delayed, date));
        Assert.False(EnRoute(unit with { Movement = order with { Waiting = "Destination access suspended", WaitingDays = 1 } }));
        Assert.False(EnRoute(unit with { Movement = order with { Waiting = "Corridor at capacity", WaitingDays = 7 } }));
        var diverted = unit with { Movement = order with { DestinationRegionId = "other" } };
        Assert.False(EnRoute(diverted));
        Assert.Equal(0, DeploymentLogistics.IncomingDays(diverted, date));
        Assert.False(EnRoute(unit with { Movement = null }, true));
        var landed = unit with
        {
            Movement = null,
            Mission = new("fleet", "front", false, new OverseasLift("port", "base", 10, 110, 0) { LandingBattle = "sector" })
        };
        Assert.False(EnRoute(landed));
        Assert.True(EnRoute(landed, true));
        Assert.False(EnRoute(landed with { Mission = landed.Mission! with { RegionId = "other" } }, true));
        Assert.False(EnRoute(landed with { Mission = landed.Mission! with { Lift = landed.Mission.Lift! with { Returning = true } } }, true));
    }

    [Theory]
    [InlineData(1, 0)]
    [InlineData(0, 1)]
    [InlineData(1, 1)]
    [InlineData(3, 0)]
    [InlineData(0, 3)]
    [InlineData(3, 1)]
    [InlineData(1, 3)]
    [InlineData(3, 1000)]
    [InlineData(1000, 3)]
    public void OnlyPresentTroopsMoveAndOnlyOpposedSectorsReportCombat(int left, int right)
    {
        var scenario = ScenarioLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "scenarios", "10-m4-laboratory.json"));
        var world = new WorldEngine(scenario).Create();
        var date = world.Date.AddDays(1);
        var state = world.Security!;
        var fields = new FieldOperations(scenario, scenario.Security!.FormationNetwork!);
        var prior = new FieldForce(4000, 2500, .68, .87, .8, .8, .2, .5, 0, 0, .5, .5, 0, 0, 0, 0, 2, 50, .5, 0, 0, 0, 0, 0, 0);
        var sector = new ContactSector(.4, .6, .1, .2)
        {
            Hours = 3,
            EngagedA = 100,
            EngagedB = 120,
            Intensity = .7,
            Momentum = .08
        };
        var battle = new BattleState("sector", "ARV-02", "ARV", world.Date, 0, 20, 10, 10, [0])
        {
            Line = new(world.Date, "Holding", 0, 100, .4, 1, .2, .55, prior, prior, [sector, sector, sector], 0, 0, 0)
        };
        var history = new ConflictHistory(world.Date, world.Date, "Fighting", 60, 60, 1, 4, 40, 40, 20, [], [])
        { Strategy = new(date, [], [], Scale: "Major war") };
        var war = new DisputeState("war", "war", "ARV", "LYD", "", "", 0, 0, world.Date,
            null, null, "", [battle], Chronicle: history, Initiator: "LYD");
        var forces = state.Defense.ToDictionary(f => f.CountryId);
        var participants = ImmutableArray.CreateBuilder<BattleParticipation>();
        foreach (var (id, side, n) in new[] { ("ARV", ConflictSide.A, left), ("LYD", ConflictSide.B, right) })
        {
            if (n == 0) continue;
            var force = forces[id];
            forces[id] = force with
            {
                Composition = force.Composition! with
                {
                    Formations = [new("troops", battle.RegionId, MilitaryBranch.Land, n, Mission: new(battle.Id, battle.RegionId, false))]
                }
            };
            participants.Add(new(id, side, n / (double)force.ActivePersonnel!.Value, 50, 50, null, n));
        }
        var snapshot = state with { Defense = [.. forces.Values], Disputes = [war] };
        var day = new MovementDay(scenario, snapshot, world.Countries.ToDictionary(c => c.Id), date, null, null);
        fields.PlanSupply([(war, battle)], participants.ToLookup(_ => battle.Id), forces, day, null);
        var (line, result) = fields.Advance(war, battle, [.. participants], forces, day, snapshot, date,
            new(0, 0, 0, 0, 0, 0, 1, 0));

        Assert.Equal(line.Left.Engaged, line.Sectors.Sum(s => s.EngagedA));
        Assert.Equal(line.Right.Engaged, line.Sectors.Sum(s => s.EngagedB));
        if (left >= 1000 || right >= 1000)
        {
            Assert.Contains(line.Sectors, s => s.Hours > 0 && s.EngagedA > 0 && s.EngagedB > 0);
            var free = Assert.Single(line.Sectors, s => s.EngagedA == 0 || s.EngagedB == 0);
            Assert.Equal(0, free.Hours);
            Assert.Equal(0, free.Intensity);
            Assert.True((free.EngagedA - free.EngagedB) * (free.A - free.B - (sector.A - sector.B)) > 0);
            return;
        }
        Assert.All(line.Sectors, s => Assert.Equal(0, s.Hours));
        var empty = line.Sectors.Where(s => s.EngagedA + s.EngagedB == 0).ToArray();
        Assert.NotEmpty(empty);
        Assert.All(empty, s =>
        {
            Assert.Equal((sector.A, sector.B), (s.A, s.B));
            Assert.Equal((sector.WorksA, sector.WorksB), (s.WorksA, s.WorksB));
            Assert.Equal(0, s.Intensity);
        });
        if (left + right <= 2)
        {
            Assert.False(FieldOperations.HasAction(war, battle, line));
            Assert.Equal(0, line.Left.Engaged + line.Right.Engaged);
            Assert.Equal(0, result.BaseChange);
        }
        else
        {
            Assert.True(FieldOperations.HasAction(war, battle, line));
            Assert.InRange(Math.Abs(result.BaseChange), .00001, 10 * (1 - empty.Length / (double)line.Sectors.Length));
            Assert.Equal(Math.Sign(left - right), Math.Sign(result.BaseChange));
            Assert.Contains(line.Sectors, s => (left - right) * (s.A - s.B - (sector.A - sector.B)) > 0);
        }
    }
}
