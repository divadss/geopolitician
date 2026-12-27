using System.Collections.Immutable;
using System.Text.Json;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void DeploymentSharesOnePoolAndChargesTheOfficerShortageOnce()
    {
        var date = February.Value.Date.AddDays(180);
        var defenses = February.Value.Security!.Defense.ToDictionary(f => f.CountryId);
        var force = defenses["IRQ"];
        var war = CampaignAfterBattle(date, false, 60);
        var strategy = war.Chronicle!.Strategy!;
        var exhausted = strategy.Members[0] with { Exhaustion = 75, OfficerShortage = .8 };
        var other = war with
        {
            Id = "second",
            Chronicle = war.Chronicle with { Strategy = strategy with { Members = [exhausted, strategy.Members[1]] } },
            Battles = [war.Battles[0] with { Id = "other" }]
        };
        var sectors = new FormationFront[] { new("sector", "KW-JA", "IRQ", .5, false, true),
            new("other", "KW-KU", "IRQ", .5, false, true) };
        var plan = ForcePlanning.Review(force, [war, other], sectors, defenses, date)!;
        Assert.Equal(2, plan.Theatres.Length);
        Assert.True(plan.Theatres.Sum(t => t.Allocated) <= plan.CommandLimit);
        Assert.True(plan.Theatres.Sum(t => t.Allocated) + plan.Home + plan.Strategic + plan.OtherMissions <= force.ActivePersonnel);
        Assert.True(plan.Theatres.Single(t => t.War == "war").Requested > plan.Theatres.Single(t => t.War == "second").Requested);
        Assert.All(plan.Theatres, t => Assert.Equal(t.Allocated, Assert.Single(t.Sectors).Personnel));
        var stored = JsonSerializer.Deserialize<DefenseState>(JsonSerializer.Serialize(force with { Deployment = plan }))!;
        Assert.Equal(plan.CommandLimit, stored.Deployment!.CommandLimit);
        Assert.Null(ForcePlanning.Review(stored, [], [], defenses, date));
    }

    [Fact]
    public void DeploymentDoesNotGiveTheSameTransportSlotsToPassengersAndCargo()
    {
        var date = Scenario.Start;
        var march = new FormationMovement("destination", date.AddDays(3), "march", MarchPurpose.Deployment, StartedOn: date);
        var group = new ArmyFormation("column", "home", MilitaryBranch.Land, 100, march, Mobility: GroundMobility.Mechanized);
        Assert.Equal(150, DeploymentLogistics.Dispatched([group], date));
        Assert.Equal(0, DeploymentLogistics.Dispatched([group], date.AddDays(1)));
        Assert.True(DeploymentLogistics.Load(group) > DeploymentLogistics.Load(group with { Mobility = GroundMobility.Infantry }));
        Assert.Equal(100, ForcePlanning.Echelon(500, 100));
    }

    [Fact]
    public void DeploymentReplacementsMustArriveBeforeJoiningTheLine()
    {
        var target = new ArmyFormation("veterans", "front", MilitaryBranch.Land, 2500,
            Mission: new("fight", "front", false), DetachmentOf: "base")
        { Experience = .6 };
        var cohort = target with
        {
            Id = "march",
            Personnel = 800,
            DetachmentOf = "replacement/home/200001",
            Experience = 0,
            Movement = new("front", Scenario.Start.AddDays(3), "march")
        };
        var roster = ImmutableArray.Create(target, cohort).ToBuilder();
        Assert.False(FormationDeployments.Refill(roster));
        roster[1] = cohort with { Movement = null };
        Assert.True(FormationDeployments.Refill(roster));
        Assert.Equal(3000, roster[0].Personnel);
        Assert.Equal(.5, roster[0].Experience, 8);
        Assert.Equal(3300, roster.Sum(g => g.Personnel));
    }

    [Theory]
    [InlineData("Reserve", "Mobilized")]
    [InlineData("Mobilized", "Reserve")]
    [InlineData("Conscript", "Professional")]
    [InlineData(null, "Conscript")]
    public void ReplacementsFillOnlyVacantPostsOfTheirOwnService(string? service, string other)
    {
        var date = Scenario.Start;
        var first = new ArmyFormation("first", "front", MilitaryBranch.Land, 80,
            Mission: new("fight", "front", false), DetachmentOf: "base", Fatigue: 20)
        {
            Experience = .75,
            Establishment = 100,
            ServiceType = service,
            SuppressedUntil = date.AddDays(3)
        };
        var second = first with { Id = "second", DetachmentOf = "other", Personnel = 180, Establishment = 200 };
        var column = first with
        {
            Id = "new",
            DetachmentOf = "replacement/home/200001",
            Personnel = 75,
            Establishment = 90,
            Experience = 0,
            Fatigue = 70,
            RestUntil = date.AddDays(2),
            SuppressedUntil = date,
            DispersedUntil = date.AddDays(1)
        };
        var mismatch = first with { Id = "different", ServiceType = other, Personnel = 1 };
        var full = first with { Id = "full", Personnel = 20, Establishment = 20 };
        var roster = ImmutableArray.Create(mismatch, full, first, second, column).ToBuilder();
        Assert.True(FormationDeployments.Refill(roster));
        Assert.Equal(mismatch, roster[0]);
        Assert.Equal(full, roster[1]);
        Assert.Equal(100, roster[2].Personnel);
        Assert.Equal(100, roster[2].Establishment);
        Assert.Equal(.6, roster[2].Experience, 8);
        Assert.Equal(30, roster[2].Fatigue);
        Assert.Equal(first.SuppressedUntil, roster[2].SuppressedUntil);
        Assert.Equal(column.DispersedUntil, roster[2].DispersedUntil);
        Assert.Equal(column.RestUntil, roster[2].RestUntil);
        Assert.Equal(200, roster[3].Personnel);
        Assert.Equal(column with { Personnel = 35, Establishment = 42 }, roster[4]);
        Assert.False(FormationDeployments.Refill(roster));
        Assert.Equal(356, roster.Sum(g => g.Personnel));
    }

    [Fact]
    public void RecalledTroopsAreUnavailableButNoLongerReinforceTheFront()
    {
        var world = February.Value;
        var date = world.Date.AddDays(180);
        var defenses = world.Security!.Defense.ToDictionary(f => f.CountryId);
        var force = defenses["IRQ"];
        var war = CampaignAfterBattle(date, false, 60);
        var front = new FormationFront("sector", "KW-JA", force.CountryId, .5, false, true);
        var ship = new OverseasLift("port", "dock", 0, 100, 4) { LandingBattle = front.BattleId };
        var column = new ArmyFormation("return", "home", MilitaryBranch.Land, 100,
            Mission: new(war.Id, front.RegionId, false, ship));
        ForceBudget Plan(ArmyFormation unit) => ForcePlanning.Review(force with
        {
            Composition = force.Composition! with { Formations = [unit] }
        }, [war], [front], defenses, date)!;

        var returning = column with { Mission = column.Mission! with { Lift = ship with { Returning = true } } };
        Assert.Equal(0, Plan(column).OtherMissions);
        Assert.Equal(100, Plan(returning).OtherMissions);
        Assert.True(DeploymentLogistics.IsAway(returning));
        Assert.Null(DeploymentLogistics.CommittedMission(returning));
        Assert.Equal(0, DeploymentLogistics.IncomingDays(returning, date));
        Assert.Equal(4, DeploymentLogistics.IncomingDays(column, date));
        Assert.Equal(0, Plan(returning with { Mission = null }).OtherMissions);
    }

    [Fact]
    public void DeploymentTracksLoadingTransitAndArrivalWithoutDoubleCounting()
    {
        var world = February.Value;
        var force = world.Security!.Defense.Single(f => f.CountryId == "IRQ");
        var war = CampaignAfterBattle(world.Date.AddDays(180), false, 60);
        var theatre = new TheatreBudget("war", "Major", 400, 400, 0, [new("sector", 400)], 0, null);
        var plan = new ForceBudget(1000, 1000, 0, 500, [theatre]);
        var groups = new ArmyFormation[] {
            new("lift", "home", MilitaryBranch.Land, 300, Mission: new("war", "shore", false, new("port", "dock", 80, 120, 4))),
            new("line", "KW-JA", MilitaryBranch.Land, 100, Mission: new("sector", "KW-JA", false))
        };
        var unit = force with { Deployment = plan, Composition = ArmyFormations.Apply(force.Composition!, groups, world.Date) };
        var accounts = new ForcePlanning.Accounts(world.Security with { Disputes = [war], BattleUpdates = [] }, world.Date);
        var charged = accounts.Close(unit, null);
        var report = Assert.Single(charged.Deployment!.Theatres);
        Assert.Equal(400, report.Assigned);
        Assert.Equal(180, report.Waiting);
        Assert.Equal(120, report.Travelling);
        Assert.Equal(100, report.Reserve);
        Assert.Equal("Transport queue", report.Constraint);
    }

    [Fact]
    public void CasualtiesReduceCommittedStrengthWithoutRefundingTheDeparturesOfTheDay()
    {
        var date = new DateOnly(2000, 3, 10);
        var battle = new BattleState("sector", "north", "B", date, 0, 0, 0, 0, [0]);
        var war = new DisputeState("war", "war", "A", "B", "", "", 0, 0, date, null, null, "", [battle]);
        var column = new ArmyFormation("column", "south", MilitaryBranch.Land, 350,
            new("north", date.AddDays(3), "march", MarchPurpose.Deployment, StartedOn: date),
            Mission: new("sector", "north", false));
        var line = new ArmyFormation("guard", "north", MilitaryBranch.Land, 100,
            Mission: new("sector", "north", false));
        var morning = new MilitaryCompositionState([], [], null, "test", default, Formations: [column, line]);
        var force = new DefenseState("A", 450, null, 1, 60, Composition: morning)
        {
            Deployment = new(0, 0, 0, 450, [new("war", "Major", 450, 450, 0, [new("sector", 450)], 0, null)],
                MovementCapacity: 1000)
        };
        var accounts = new ForcePlanning.Accounts(new([force], [war], []), date);
        var after = force with
        {
            ActivePersonnel = 275,
            Composition = morning with { Formations = [column with { Personnel = 200 }, line with { Personnel = 75 }] }
        };
        var balance = accounts.Close(after, null, morning).Deployment!;
        var budget = Assert.Single(balance.Theatres);
        Assert.Equal(275, budget.Assigned);
        Assert.Equal(200, budget.Travelling);
        Assert.Equal(75, budget.Front + budget.Second + budget.Reserve + budget.Rear);
        Assert.Equal(DeploymentLogistics.Dispatched([column, line], date), balance.MovementUsed);
        Assert.True(balance.MovementUsed > budget.Travelling);
        Assert.Equal(450, budget.Allocated);
    }

    [Fact]
    public void SharedCampaignChargesOnlyItsOwnReportsAndRoundsEachFrontSeparately()
    {
        var date = new DateOnly(2000, 3, 10);
        var line = SuppliedLine() with { Committed = 1000, Engaged = 500, SupportPersonnel = 100 };
        var first = new BattleState("first", "north", "defender", date, 0, 0, 0, 0, [0]);
        var second = first with { Id = "second", RegionId = "south" };
        var dispute = new DisputeState("one", "one", "A", "defender", "", "", 0, 0, date, null, null, "", [first],
            ActiveWarId: "joint");
        var linked = dispute with { Id = "two", SideA = "B", Battles = [second] };
        BattleDay Report(string id, DateOnly on) => new(id, date, "Active", 0, 0, 1, null, "",
            Participation: [new("A", ConflictSide.A, .1, 50, 50, null, 333),
                new("B", ConflictSide.A, .2, 55, 60, null, 667)])
        {
            Line = new(on, "Holding", 0, 100, .4, 1, .2, .55, line, line,
                [new ContactSector(.5, .5, 0, 0) { Hours = 5 }], 0, 0, 0)
        };
        DefenseState Force(string id, int people) => new(id, people * 2, null, 1, 60,
            Composition: new([], [], null, "test", default, Formations: [
                new("north", first.RegionId, MilitaryBranch.Land, people, Mission: new(first.Id, first.RegionId, false)),
                new("south", second.RegionId, MilitaryBranch.Land, people, Mission: new(second.Id, second.RegionId, false))]))
        {
            Deployment = new(0, 0, 0, people * 2, [new("joint", "Major", people * 2, people * 2, 0, [], 5, null)])
        };
        var a = Force("A", 333);
        var b = Force("B", 667);
        var state = new SecurityState([a, b], [dispute, linked],
            [Report(first.Id, date), Report(second.Id, date), Report(first.Id, date.AddDays(-1)), Report("other", date)]);
        var accounts = new ForcePlanning.Accounts(state, date);
        var left = Assert.Single(accounts.Close(a, null).Deployment!.Theatres);
        var right = Assert.Single(accounts.Close(b, null).Deployment!.Theatres);
        Assert.Equal((332, 66, 0), (left.Front, left.Rear, left.WithoutFront));
        Assert.Equal((666, 132, 0), (right.Front, right.Rear, right.WithoutFront));
        Assert.All(new[] { left, right }, t => Assert.Equal(t.Assigned, t.Front + t.Second + t.Reserve + t.Rear));
        var tomorrow = new ForcePlanning.Accounts(state, date.AddDays(1));
        var quiet = Assert.Single(tomorrow.Close(a, null).Deployment!.Theatres);
        Assert.Equal((0, 6), (quiet.Front, quiet.WithoutFront));
    }
}
