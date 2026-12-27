using System.Collections.Immutable;
using System.Text.Json;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Theory]
    [InlineData("IRQ", "IQ-WA", "IQ-BG", "IQ-BA")]
    [InlineData("IND", "IN-HR", "IN-PB", "IN-RJ")]
    public void StagingAreasShareTheTransportOfTheDayBeforeAWar(string id, string home, string first, string second)
    {
        var world = February.Value;
        var date = world.Date;
        var state = world.Security! with { Disputes = [] };
        var source = state.Defense.Single(d => d.CountryId == id);
        var force = source with
        {
            ActivePersonnel = 8000,
            ApprovedMonthlyBudget = 500,
            Deployment = null,
            DeploymentSupply = null,
            Composition = ArmyFormations.Apply(source.Composition!,
                [new("motor", home, MilitaryBranch.Land, 360, Mobility: GroundMobility.Mechanized)], date)
        };
        var network = new FormationNetwork([new(home, first), new(home, second)]);
        var planner = new FormationDeployments(Scenario, network);
        var day = new MovementDay(Scenario, state, world.Countries.ToDictionary(c => c.Id), date, null, null);
        var order = new StagingOrder("opponent", first, false) { Additional = [second] };
        var policy = Scenario.Security!.Defense.Single(d => d.CountryId == id).Logistics!;
        var funded = DeploymentLogistics.FundedCapacity(force, policy, date, double.PositiveInfinity);
        ArmyFormation[] Stage(double ceiling)
        {
            var limited = policy with { DailyCostMillionsPerThousand = policy.DailyCostMillionsPerThousand * funded / ceiling };
            Assert.Equal((int)ceiling, DeploymentLogistics.MovementLimit(force, limited, date));
            var after = planner.Advance(force, state, [], true, date, ImmutableArray.CreateBuilder<WorldEvent>(), day, limited, order);
            var groups = ArmyFormations.For(after.Composition!);
            Assert.Equal(360, groups.Sum(g => g.Personnel));
            Assert.True(DeploymentLogistics.Dispatched(groups, date) <= (int)ceiling);
            return [.. groups.Where(FormationDeployments.Staged)];
        }
        Assert.Empty(Stage(1.25));
        Assert.Collection(Stage(150.25),
            g => Assert.Equal((first, 90), (g.Mission!.RegionId, g.Personnel)),
            g => Assert.Equal((second, 10), (g.Mission!.RegionId, g.Personnel)));
        Assert.Collection(Stage(300.25), g => Assert.Equal(90, g.Personnel), g => Assert.Equal(67, g.Personnel));
    }

    [Fact]
    public void CampaignStagingMovesRealTroopsOnlyInsideHomeAndRecallsThemAfterDeescalation()
    {
        var world = February.Value;
        var date = world.Date;
        var state = world.Security! with { OpinionCrises = [new("IND", "PAK", date, "crisis")], Disputes = [], Intelligence = [] };
        var countries = world.Countries.ToDictionary(c => c.Id);
        var definition = Scenario.Security!;
        var simulator = new SecuritySimulation(Scenario, definition);
        var deployments = new FormationDeployments(Scenario, definition.FormationNetwork!);
        var owners = ArmyFormations.RegionOwners(Scenario);
        var policy = definition.Defense.Single(d => d.CountryId == "IND").Logistics!;
        var initial = state.Defense.Single(d => d.CountryId == "IND");
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var day = new MovementDay(Scenario, state, countries, date, null, null);
        var order = Assert.Single(simulator.Preparations(state, day)).Value;
        Assert.False(order.Defensive);
        Assert.Equal("IND", owners[order.Region]);
        var groups = ArmyFormations.For(initial.Composition!)
            .Select(g => g with { Establishment = 2 * g.Personnel }).ToImmutableArray();
        initial = initial with { Composition = ArmyFormations.Apply(initial.Composition!, groups, date) };
        var force = deployments.Advance(initial, state, [], true, date, events, day, policy, order);
        var column = Assert.Single(ArmyFormations.For(force.Composition!), FormationDeployments.Staged);
        Assert.Equal(2 * column.Personnel, column.Establishment);
        Assert.Equal(groups.Sum(g => g.Establishment), ArmyFormations.For(force.Composition!).Sum(g => g.Establishment));
        Assert.All(column.Movement!.Route!.Value, r => Assert.Equal("IND", owners[r]));
        Assert.True(column.Personnel <= initial.ActivePersonnel * .06);
        Assert.Equal(groups.Sum(g => g.Personnel), ArmyFormations.For(force.Composition!).Sum(g => g.Personnel));
        Assert.Empty(state.Disputes);
        var peaceful = state with { OpinionCrises = null };
        var tomorrow = new MovementDay(Scenario, peaceful, countries, date.AddDays(1), null, null);
        Assert.Empty(simulator.Preparations(peaceful, tomorrow));
        force = deployments.Advance(force, peaceful, [], true, tomorrow.Date, events, tomorrow, policy);
        Assert.DoesNotContain(ArmyFormations.For(force.Composition!), FormationDeployments.Staged);
        Assert.Equal(groups.Sum(g => g.Establishment), ArmyFormations.For(force.Composition!).Sum(g => g.Establishment));
        Assert.Equal(groups.Sum(g => g.Personnel), ArmyFormations.For(force.Composition!).Sum(g => g.Personnel));
        var warning = new IntelligenceReport("PAK", "IND", "warning", date, date, 78, "GBR", "pact", date);
        var alert = peaceful with { Intelligence = [new("IND", 80, date, [warning])] };
        Assert.True(Assert.Single(simulator.Preparations(alert, tomorrow)).Value.Defensive);
        Assert.Empty(simulator.Preparations(alert, new(Scenario, alert, countries, date.AddDays(15), null, null)));
    }

    [Fact]
    public void CampaignExpeditionDevelopsOnlyWithEquipmentAndReliableDeliveries()
    {
        var ship = new OverseasLift("port", "dock", 20, 120, 0);
        Assert.Equal(1, OverseasCalendar.RouteFactor(14, false, 1));
        for (var i = 0; i < 140; i++) ship = ship with { SupplyDays = OverseasCalendar.SupplyDays(ship, 1, true) };
        Assert.Equal(120, ship.SupplyDays);
        Assert.Equal(ship, JsonSerializer.Deserialize<OverseasLift>(JsonSerializer.Serialize(ship)));
        var mature = OverseasCalendar.RouteFactor(ship.SupplyDays, false, 1);
        Assert.True(mature > OverseasCalendar.RouteFactor(ship.SupplyDays, true, 1));
        Assert.Equal(1, OverseasCalendar.RouteFactor(ship.SupplyDays, false, 0));
        Assert.Equal(113, OverseasCalendar.SupplyDays(ship, 1, false));
        Assert.Equal(113, OverseasCalendar.SupplyDays(ship, .4, true));
        Assert.Equal(0, OverseasCalendar.SupplyDays(ship with { Freight = new("port", null, 0, 3) }, 1, true));
        Assert.Equal(0, OverseasCalendar.SupplyDays(ship with { Returning = true }, 1, true));
    }

    [Fact]
    public void CampaignGroundCapacityChargesExpeditionsBySupplyLoadButKeepsTheBudgetLimit()
    {
        var force = February.Value.Security!.Defense.Single(d => d.CountryId == "USA") with { ApprovedMonthlyBudget = 100000 };
        var policy = new DeploymentLogisticsPolicy(1000, .1, .5, .8, 7, 7);
        var ship = new OverseasLift("port", "dock", 300, 1500, 0) { Sustainment = 2 };
        var group = new ArmyFormation("g", "from", MilitaryBranch.Land, 1200, Mission: new("war", "to", false, ship));
        double Room(DefenseState army, params ArmyFormation[] columns) =>
            DeploymentLogistics.Remaining(army, policy, Scenario.Start, columns, [], policy.MinimumCoverage).People();
        Assert.Equal(650, Room(force, group));
        Assert.Equal(50, Room(force, group with { Mission = group.Mission! with { Lift = ship with { Remaining = 2 } } }));
        Assert.Equal(0, Room(force with { ApprovedMonthlyBudget = .001 }, group));
        var demobilized = force with { ActivePersonnel = 0, Deployment = new(0, 0, 0, 0, []) };
        Assert.Equal(0, DeploymentLogistics.FundedStrength(demobilized, policy, Scenario.Start));
        Assert.Equal(0, DeploymentLogistics.MovementLimit(demobilized, policy, Scenario.Start));
        Assert.Equal(0, Room(demobilized));
    }

    [Fact]
    public void EstablishedSupplyLinesOnlyReduceTheLoadOfTheirOwnDestination()
    {
        var force = February.Value.Security!.Defense.Single(d => d.CountryId == "USA") with { ApprovedMonthlyBudget = 100000 };
        var policy = new DeploymentLogisticsPolicy(1000, .1, .5, .8, 7, 7);
        var front = new FormationFront("front", "near", force.CountryId, .5, false, true,
            SuppliedLine() with { Delivery = 1, Routes = 2 }, ActiveDays: 55);
        var veterans = new ArmyFormation("g", "from", MilitaryBranch.Land, 800, Mission: new("front", "near", false));
        var detachment = new ArmyFormation("d", "from", MilitaryBranch.Land, 600, Mission: new("second", "far", false));
        var room = DeploymentLogistics.Remaining(force, policy, Scenario.Start, [veterans, detachment],
            [front, front with { ActiveDays = 20 }], policy.MinimumCoverage);
        Assert.Equal(2, room.Rate("near"));
        Assert.Equal(1, room.Rate("far"));
        Assert.Equal(250, room.People(room.Rate("far")));
        Assert.Equal(500, room.People(room.Rate("near")));
        var after = room.Spend(300, room.Rate("near"));
        Assert.Equal(100, after.People(room.Rate("far")));
        Assert.Equal(0, after.Spend(100, room.Rate("far")).People(room.Rate("near")));
        Assert.Equal(0, DeploymentLogistics.Remaining(force, policy, Scenario.Start, [veterans, detachment], [front], 1).People(4));
        var outbound = veterans with { Mission = new("front", "near", false, new("port", "dock", 0, 800, 2)) };
        Assert.Equal(450, DeploymentLogistics.Remaining(force, policy, Scenario.Start, [outbound], [front],
            policy.MinimumCoverage).People());
    }

    [Fact]
    public void CampaignDeadlockReviewExcludesActiveAndUnexpiredFronts()
    {
        var date = February.Value.Date.AddDays(180);
        var war = CampaignAfterBattle(date, false, 120);
        var force = February.Value.Security!.Defense.Single(d => d.CountryId == "IRQ");
        force = force with { Governance = force.Governance! with { Authority = MilitaryAuthority.Civilian, CanAuthorize = false } };
        var front = war.Battles.Single() with { ClosedOn = null, CeasefireUntil = date.AddDays(-90), Score = 0 };
        war = war with { Battles = [front], Chronicle = war.Chronicle! with { QuietDays = 120 } };
        Assert.True(WarEffort.MandateStalled(war, force, date));
        Assert.False(WarEffort.MandateStalled(war, force, date.AddDays(-1)));
        Assert.False(WarEffort.MandateStalled(war with { Battles = [front, front with { Id = "other", CeasefireUntil = null }] }, force, date));
        Assert.False(WarEffort.MandateStalled(war, force with { Governance = force.Governance with { CanAuthorize = true } }, date));
    }

    [Fact]
    public void CampaignPreparationSurvivesARegularDayAndWorldRestore()
    {
        var engine = new WorldEngine(Scenario);
        var world = WorldEngine.BeginCrisis(February.Value, "IND", "PAK", null);
        var next = engine.Advance(world, true);
        var force = next.Security!.Defense.Single(d => d.CountryId == "IND");
        Assert.Contains(ArmyFormations.For(force.Composition!), FormationDeployments.Staged);
        Assert.True(engine.CanRestore(next));
        Assert.DoesNotContain(next.Security.Disputes, d => d.Opposes("IND", "PAK"));
    }

    private static DisputeState CampaignAfterBattle(DateOnly date, bool won, int elapsed, string region = "KW-JA")
    {
        var side = SuppliedLine();
        var end = date.AddDays(-elapsed);
        var battle = new BattleState("sector", region, "KWT", end.AddDays(-60), won ? 100 : -100, 60, 10, 10, [0],
            ClosedOn: end)
        { Line = new(end, "Holding", 0, 100, .4, 1, .2, .55, side, side, [new(1, 0, 0, 0)], 0, 0, 0) };
        var mandate = DelegateFor("IRQ", "IRQ") with
        { OpenToPeace = false, Primary = new("Territorial control", "KW-KU", 90, 0) };
        var h = new ConflictHistory(battle.OpenedOn, end, "Fighting", 60, 60, 1, 4, 40, 40, 20, [], [])
        { Strategy = new(date, [mandate, DelegateFor("KWT", "KWT")], [], Scale: "Major war") };
        return new("war", "war", "IRQ", "KWT", "", "", 0, 0, battle.OpenedOn, null, null, "", [battle],
            Chronicle: h, Initiator: "IRQ");
    }

    [Theory]
    [InlineData(true, 12)]
    [InlineData(false, 65)]
    public void CampaignReviewRequiresRealAccessAndNeverReplaysTheSameBattle(bool won, int elapsed)
    {
        var world = February.Value;
        var date = world.Date.AddDays(120);
        var war = CampaignAfterBattle(date, won, elapsed);
        var prior = war.Battles.Single();
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var field = new FieldOperations(Scenario, Scenario.Security!.FormationNetwork!);
        var state = world.Security! with
        {
            Disputes = [war],
            Occupations = won ? [new(prior.RegionId, "KWT", "IRQ", war.Id, war.Id, prior.Id, prior.ClosedOn!.Value)] : [],
            Defense = [.. world.Security.Defense.Select(f => f.CountryId == "IRQ" ? f with
                { Readiness = 80, Governance = f.Governance! with { Authority = MilitaryAuthority.Civilian, CanAuthorize = true } } : f)]
        };
        DisputeState Review(DisputeState w, SecurityState s) =>
            field.FollowUp(w, s, new(Scenario, s, world.Countries.ToDictionary(c => c.Id), date, null, null), events, []);
        Assert.Same(war, Review(war, state with { BufferRegions = [.. Scenario.Countries.Single(c => c.Id == "KWT").Regions.Select(r => r.Id)] }));
        if (won) Assert.Same(war, Review(war, state with { Occupations = [] }));
        var frozen = war with { Chronicle = war.Chronicle! with { Strategy = war.Chronicle.Strategy! with { FrozenSince = date } } };
        Assert.Same(frozen, Review(frozen, state));
        var next = Review(war, state);
        Assert.Equal(2, next.Battles.Length);
        Assert.Equal(prior, next.Battles[0]);
        Assert.NotEqual(prior.Id, next.Battles[1].Id);
        Assert.Equal(0, next.Battles[1].ActiveDays);
        if (won) Assert.NotEqual(prior.RegionId, next.Battles[1].RegionId);
        if (next.Battles[1].RegionId == prior.RegionId) Assert.Equal(prior.Id, next.Battles[1].PreviousBattleId);
        Assert.Same(next, Review(next, state));
        Assert.Single(events);

        // A more recent regional victory, an opening and a truce elsewhere
        // grant no rights and consume none of the lead country's staff.
        var foreign = prior with
        {
            Id = "foreign",
            RegionId = "PK-PB",
            Administrator = "PAK",
            LocalParties = new("IND", "PAK"),
            ClosedOn = date.AddDays(-2)
        };
        var paused = foreign with
        {
            Id = "paused",
            RegionId = "IN-PB",
            Administrator = "IND",
            ClosedOn = null,
            CeasefireUntil = date.AddDays(10),
            Score = 0
        };
        var other = paused with
        {
            Id = "active",
            RegionId = "PK-SD",
            Administrator = "PAK",
            OpenedOn = date,
            ActiveDays = 0,
            CeasefireUntil = null
        };
        var joint = war with
        {
            Battles = [prior, foreign, paused, other],
            Partners = [new("IND", "IRQ", "IRQ", war.WarSince!.Value, "Agreement", true),
                new("PAK", "KWT", "KWT", war.WarSince.Value, "Agreement", true)]
        };
        var advance = Review(joint, state with { Disputes = [joint] });
        Assert.Equal(5, advance.Battles.Length);
        Assert.Equal(next.Battles[1].RegionId, advance.Battles[^1].RegionId);
        Assert.Equal(next.Battles[1].Id, advance.Battles[^1].Id);
        var bound = joint with
        {
            Battles = joint.Battles.Add(paused with
            { Id = "own", RegionId = "IQ-BA", Administrator = "IRQ", LocalParties = null })
        };
        Assert.Same(bound, Review(bound, state with { Disputes = [bound] }));
        Assert.False(FieldOperations.ReviewAfterBattle(joint with
        {
            Battles = [foreign with { ClosedOn = prior.ClosedOn }]
        }, date));
    }

    [Fact]
    public void CampaignCaretakerCanMaintainHomeDefenceOnlyAfterAnExpiredTruce()
    {
        var state = February.Value.Security!;
        var date = February.Value.Date;
        var war = CampaignAfterBattle(date, false, 30);
        var battle = war.Battles.Single() with { ClosedOn = null, Score = 0, CeasefireUntil = date.AddDays(-14) };
        war = war with { Battles = [battle] };
        var a = state.Defense.Single(f => f.CountryId == "IRQ");
        a = a with { Governance = a.Governance! with { Authority = MilitaryAuthority.Civilian, CanAuthorize = true } };
        var b = state.Defense.Single(f => f.CountryId == "KWT");
        b = b with { Governance = b.Governance! with { Authority = MilitaryAuthority.Caretaker, CanAuthorize = false } };
        Assert.True(WarEffort.DefensiveRenewal(war, battle, a, b, date));
        Assert.False(WarEffort.DefensiveRenewal(war, battle, a, b, date.AddDays(-1)));
        Assert.False(WarEffort.DefensiveRenewal(war, battle with { Administrator = "IRQ" }, a, b, date));
        Assert.False(WarEffort.DefensiveRenewal(war, battle, a with { Governance = b.Governance }, b, date));
        Assert.False(WarEffort.DefensiveRenewal(war, battle, a, b with
        { Governance = b.Governance with { Authority = MilitaryAuthority.NoAuthority } }, date));
        Assert.False(WarEffort.DefensiveRenewal(war with { PeaceOn = date }, battle, a, b, date));
    }
}
