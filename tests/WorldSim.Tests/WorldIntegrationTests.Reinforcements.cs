using System.Collections.Immutable;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void FieldCasualtiesAreSharedByPresentFormationsOfTheRightBattle()
    {
        ArmyFormation Unit(string name, int count) =>
            new(name, "front", MilitaryBranch.Land, count, Mission: new("fight", "front", false));
        var units = ImmutableArray.Create(Unit("large", 900), Unit("replacement", 100),
            Unit("other", 100) with { Mission = new("elsewhere", "rear", false) },
            Unit("moving", 100) with { Movement = new("front", Scenario.Start.AddDays(1), "move") }).ToBuilder();
        Assert.Equal(100, ConflictRecoveryCalendar.RemovePersonnel(units, MilitaryBranch.Land, "front", 100,
            includeMoving: false, fieldBattles: ["fight"]));
        Assert.Equal([810, 90, 100, 100], units.Select(g => g.Personnel).ToArray());
        Assert.Equal([900, 100, 0, 0], units.Select(g => g.Establishment).ToArray());
        Assert.All(units, g => Assert.Null(g.ServiceType));
        Assert.Equal(1, ConflictRecoveryCalendar.RemovePersonnel(units, MilitaryBranch.Land, "front", 1,
            includeMoving: false, fieldBattles: ["fight"], offset: .98));
        Assert.Equal(899, ConflictRecoveryCalendar.RemovePersonnel(units, MilitaryBranch.Land, "front", 1200,
            includeMoving: false, fieldBattles: ["fight"]));
        Assert.Equal(["other", "moving"], units.Select(g => g.Id).ToArray());
    }

    [Fact]
    public void DesertionsAndCasualtiesDrawOnTheSameReportedContingent()
    {
        ArmyFormation Unit(string id, int personnel) =>
            new(id, "front", MilitaryBranch.Land, personnel, Mission: new("fight", "front", false));
        var units = ImmutableArray.Create(Unit("large", 900), Unit("replacement", 100),
            Unit("reserve", 1000) with { Mission = null }, Unit("other", 100) with { Mission = new("elsewhere", "front", false) },
            Unit("moving", 100) with { Movement = new("front", Scenario.Start.AddDays(1), "move") }).ToBuilder();
        Dictionary<string, int> committed = new() { ["large"] = 100, ["replacement"] = 100, ["other"] = 100, ["moving"] = 100 };
        int Remove(int count, bool crews) => ConflictRecoveryCalendar.RemovePersonnel(units, MilitaryBranch.Land,
            "front", count, includeMoving: false, includeEquipmentCrews: crews, fieldBattle: "fight", committed: committed);
        Assert.Equal(100, Remove(100, false));
        Assert.Equal([850, 50, 1000, 100, 100], units.Select(g => g.Personnel).ToArray());
        Assert.Equal([900, 100, 0, 0, 0], units.Select(g => g.Establishment).ToArray());
        Assert.Equal(100, Remove(1200, true));
        Assert.Equal([800, 1000, 100, 100], units.Select(g => g.Personnel).ToArray());
        Assert.Equal(0, Remove(1, true));
    }

    [Fact]
    public void FieldSupplyCanReduceAnOverloadWithoutEmptyingTheFront()
    {
        var date = Scenario.Start;
        var front = new FormationFront("battle", "front", "A", .1, false, true, SuppliedLine(), ActiveDays: 60);
        var policy = new DeploymentLogisticsPolicy(600, 1, .2, .5, 14, 14);
        var shortage = new RegionalDeploymentSupply("front", 1200, .4, 7, null);
        var group = new ArmyFormation("deployed", "front", MilitaryBranch.Land, 1200,
            HomeRegionId: "home", Mission: new("battle", "front", false), DetachmentOf: "base", RestUntil: date.AddDays(6))
        { Establishment = 1500 };
        var units = ImmutableArray.Create(group).ToBuilder();
        Assert.Equal(0, FormationDeployments.Thin(units, front, shortage, policy, date, _ => false));
        Assert.Equal(0, FormationDeployments.Thin(units, front, shortage with { ConsecutiveShortfallDays = 1 }, policy, date, _ => true));
        Assert.Equal(0, FormationDeployments.Thin(units, front, shortage with { Coverage = 0 }, policy, date, _ => true));
        Assert.Equal(0, FormationDeployments.Thin(units, front, shortage with { Personnel = 5000 }, policy, date, _ => true));
        Assert.Equal(400, FormationDeployments.Thin(units, front, shortage, policy, date, _ => true));
        Assert.Equal(1500, units.Sum(g => g.Establishment));
        Assert.Equal(500, units.Single(g => g.Mission == null).Establishment);
        Assert.All(units, g => Assert.Equal(date.AddDays(6), g.RestUntil));
        Assert.Equal(800, units.Single(g => g.Mission != null).Personnel);
        Assert.Equal(400, units.Single(g => g.Mission == null).Personnel);
        Assert.All(units, g => Assert.Equal("front", g.RegionId));
        Assert.Equal(1200, units.Sum(g => g.Personnel));
        Assert.Equal(0, DeploymentLogistics.RegionalRoom(front, policy, 0, 0));
        Assert.Equal(100, DeploymentLogistics.RegionalRoom(front with { ActiveDays = 1 }, policy, 1, 900));
        double Factor(double supply) => DeploymentLogistics.GroundFactor(front with
        { Condition = SuppliedLine() with { Delivery = supply } });
        Assert.InRange(Factor(.6) - Factor(.599), 0, .01);
        Assert.Equal(1, Factor(.19));
    }

    [Fact]
    public void OperationPlannerCombinesOnlyArrivedColumnsAndPreservesExperience()
    {
        var first = new ArmyFormation("one", "front", MilitaryBranch.Land, 300,
            HomeRegionId: "base", Mission: new("battle", "front", false), DetachmentOf: "parent", Fatigue: 40)
        { Experience = .8, Establishment = 420 };
        var next = first with
        {
            Id = "two",
            Personnel = 100,
            Experience = 0,
            Fatigue = 0,
            Establishment = 0,
            SuppressedUntil = Scenario.Start.AddDays(2),
            DispersedUntil = Scenario.Start.AddDays(3)
        };
        var moving = next with { Id = "march", Movement = new("front", Scenario.Start.AddDays(1), "move") };
        var other = next with { Id = "other", DetachmentOf = "another" };
        var units = ImmutableArray.Create(first, next, moving, other).ToBuilder();
        Assert.True(FormationDeployments.Consolidate(units));
        Assert.False(FormationDeployments.Consolidate(units));
        Assert.Equal(400, units[0].Personnel);
        Assert.Equal(520, units[0].Establishment);
        Assert.Equal(next.SuppressedUntil, units[0].SuppressedUntil);
        Assert.Equal(next.DispersedUntil, units[0].DispersedUntil);
        Assert.Equal(.6, units[0].Experience, 8);
        Assert.Equal(30, units[0].Fatigue);
        Assert.Contains(other, units);
        Assert.Contains(moving, units);
        Assert.Equal(600, units.Sum(g => g.Personnel));
    }

    [Fact]
    public void WarEffortCaretakerMayCompleteTrainingButCannotCallUpMorePeople()
    {
        var force = February.Value.Security!.Defense.Single(f => f.CountryId == "RUS");
        var policy = Scenario.Security!.Defense.Single(f => f.CountryId == force.CountryId);
        var source = force.Composition!;
        var month = February.Value.Date;
        var serving = force with
        {
            Governance = force.Governance! with { Authority = MilitaryAuthority.Caretaker, CanAuthorize = false },
            ActiveDaysThisMonth = 30,
            ActivePersonnel = force.ActivePersonnel + 150,
            Reserves = force.Reserves - 150,
            MobilizedPersonnel = 150,
            ReserveCohorts = [new(month.AddMonths(-1), 100), new(month, 50)],
            Composition = source with
            {
                UnassignedPersonnel = source.UnassignedPersonnel + 150,
                Services = [.. source.Services.Select(s => s.Plan.Branch != MilitaryBranch.Unallocated ? s :
                    s with { Plan = s.Plan with { Personnel = s.Plan.Personnel + 150, Reserves = s.Plan.Reserves - 150 } })]
            }
        };
        DefenseState Settle(DefenseState state) => MilitaryAccounting.Settle(state, policy, month,
            force.ApprovedMonthlyBudget * 2, 100000000, true, campaignDays: 90, effort: .7);
        var after = Settle(serving);
        Assert.Equal(100, after.ReserveCohorts!.Value.Sum(c => c.Assigned));
        Assert.Equal(0, after.LastCallups);
        Assert.Equal(serving.ActivePersonnel, after.ActivePersonnel);
        Assert.Equal(serving.Reserves, after.Reserves);
        Assert.Equal(after.ActivePersonnel, after.Composition!.UnassignedPersonnel +
            ArmyFormations.For(after.Composition).Sum(g => g.Personnel));
        var stopped = Settle(serving with { Governance = serving.Governance with { Authority = MilitaryAuthority.NoAuthority } });
        Assert.Equal(0, stopped.ReserveCohorts!.Value.Sum(c => c.Assigned));
    }

    [Fact]
    public void WarEffortARecoveredBorderRequiresAnUnfinishedCampaignAndFreshAuthority()
    {
        var force = February.Value.Security!.Defense.Single(f => f.CountryId == "IND");
        var date = Scenario.Start.AddDays(90);
        var side = SuppliedLine();
        var battle = new BattleState("sector", "home", "IND", Scenario.Start, 100, 60, 10, 10, [100],
            ClosedOn: date.AddDays(-20))
        { Line = new(date.AddDays(-20), "Holding", 0, 100, .4, 1, .2, .55, side, side, [new(1, 0, 0, 0)], 0, 0, 0) };
        var mandate = DelegateFor("IND", "IND") with { OpenToPeace = false };
        var h = new ConflictHistory(Scenario.Start, battle.ClosedOn, "Fighting", 60, 60, 1, 4, 40, 40, 20, [], [])
        { Strategy = new(date, [mandate], [], Scale: "Major war") };
        var war = new DisputeState("war", "war", "IND", "PAK", "", "", 0, 0, Scenario.Start,
            null, null, "", [battle], Chronicle: h, Initiator: "IND");
        Assert.True(WarEffort.CanContinueCampaign(war, date, force));
        Assert.False(WarEffort.CanContinueCampaign(war, date.AddDays(50), force));
        Assert.False(WarEffort.CanContinueCampaign(war with { PeaceOn = date }, date, force));
        Assert.False(WarEffort.CanContinueCampaign(war with { Battles = [battle with { Score = -100 }] }, date, force));
        Assert.False(WarEffort.CanContinueCampaign(war, date, force with
        { Governance = force.Governance! with { CanAuthorize = false } }));
    }
}
