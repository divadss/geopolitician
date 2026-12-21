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
        var charged = ForcePlanning.Account(unit, world.Security with { Disputes = [war], BattleUpdates = [] }, world.Date, null);
        var report = Assert.Single(charged.Deployment!.Theatres);
        Assert.Equal(400, report.Assigned);
        Assert.Equal(180, report.Waiting);
        Assert.Equal(120, report.Travelling);
        Assert.Equal(100, report.Reserve);
        Assert.Equal("Transport queue", report.Constraint);
    }
}
