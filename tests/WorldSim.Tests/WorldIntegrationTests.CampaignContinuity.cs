using System.Collections.Immutable;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void CampaignContinuityPortSkipsAnExhaustedParent()
    {
        var regular = new ArmyFormation("home", "port", MilitaryBranch.Land, 5000);
        var reserve = regular with { Id = "reserve", Personnel = 2000, ServiceType = "Reserve" };
        Assert.Equal(0, OverseasCalendar.Embarkable(regular, 15000, .25, false));
        Assert.Equal(400, OverseasCalendar.Embarkable(reserve, 0, .25, false));
        Assert.Equal(800, OverseasCalendar.Embarkable(reserve, 0, .25, true));
        Assert.Equal(250, OverseasCalendar.Embarkable(reserve, 5000, .25, true));
    }

    [Fact]
    public void CampaignContinuityEscortsUseReadyHullsAndCrewMix()
    {
        Assert.Equal(0, ConflictRecoveryCalendar.EscortShare(0, 60, 80));
        Assert.Equal(0, ConflictRecoveryCalendar.EscortShare(1200, 0, 80));
        Assert.Equal(.1, ConflictRecoveryCalendar.EscortShare(1200, 60, 80), 6);
        Assert.InRange(ConflictRecoveryCalendar.EscortShare(50000, 10, 70), .1, .46);
        var mix = default(NavalCapabilities) with { Corvettes = 1, Cruisers = 1 };
        Assert.Equal(90, ConflictRecoveryCalendar.AffectedCrew(mix, 1, 250, _ => 0));
        Assert.Equal(720, ConflictRecoveryCalendar.AffectedCrew(mix, 1, 250, _ => .95));
        Assert.Equal(405, ConflictRecoveryCalendar.AffectedCrew(mix, 2, 250, _ => 0));
    }

    [Fact]
    public void CampaignContinuityContestedClaimIsNotAnOccupation()
    {
        var date = Scenario.Start;
        var line = new FieldFront(date, "Advance", 0, 20, 0, 1, .2, .5, SuppliedLine(), SuppliedLine(),
            [new ContactSector(.92, .05, .1, .1) { Hours = 8 }], 0, 0, 0);
        var battle = new BattleState("sector", "X", "B", date, 40, 60, 0, 0, [40]) { Line = line };
        var a = DelegateFor("A", "A") with { Primary = new("Territorial control", "X", 70, 92) };
        var history = new ConflictHistory(date, date, "Escalation", 60, 60, 1, 0, 20, 20, 40, [], [])
        {
            Strategy = new(date, [a, DelegateFor("B", "B")], [])
        };
        var war = new DisputeState("war", "", "A", "B", "", "", 0, 0, date, null, null, "", [battle], Initiator: "A")
        { Chronicle = history };
        Assert.False(ConflictEvolution.Approved(history with
        {
            ConsentA = 100,
            ConsentB = 100,
            Rounds = 4,
            Strategy = new(date, [a, DelegateFor("B", "B") with { OpenToPeace = false }], [])
        }));
        var limited = war with
        {
            Chronicle = history with
            {
                Strategy = new(date, [a with { Primary = new("Limited action", "X", 45, 0) }, DelegateFor("B", "B")], [])
            }
        };
        Assert.True(WarEffort.LocalLandAction(limited));
        Assert.False(WarEffort.LocalLandAction(limited with { Battles = [] }));
        Assert.False(WarEffort.LocalLandAction(limited with { Campaign = new("sea", "B", ["A"], [], [], 0) }));
        Assert.False(WarStrategyCalendar.Secured(war));
        Assert.True(WarStrategyCalendar.DefendingClaim(war, "B", 50, 20, 10, 5, 1));
        Assert.False(WarStrategyCalendar.DefendingClaim(war, "B", 50, 65, 10, 5, 1));
        var closed = battle with { ClosedOn = date };
        Assert.True(WarStrategyCalendar.Secured(war with { Battles = [closed] }));
        var retaken = battle with { Id = "return", Line = line with { Sectors = [new(.02, .94, .1, .1)] } };
        Assert.False(WarStrategyCalendar.DefendingClaim(war with { Battles = [closed, retaken] }, "B", 50, 20, 10, 5, 1));
        var existing = war with { Initiator = null, Chronicle = history with { Strategy = null } };
        Assert.True(WarEffort.Pressure(existing) > 0);
        Assert.Equal(0, WarEffort.Pressure(existing with { Battles = [closed] }));
        Assert.Equal(0, WarEffort.Pressure(existing with { PeaceOn = date }));
    }

    [Fact]
    public void CampaignContinuityReviewDoesNotTeleportAnIsolatedForce()
    {
        var date = Scenario.Start;
        var front = new FormationFront("battle", "front", "A", .1, false, true,
            SuppliedLine() with { Routes = 0 }, ActiveDays: 60);
        var policy = new DeploymentLogisticsPolicy(600, 1, .2, .5, 14, 14);
        var shortage = new RegionalDeploymentSupply("front", 1200, 0, 0, date.AddDays(14));
        var group = new ArmyFormation("deployed", "front", MilitaryBranch.Land, 1200,
            HomeRegionId: "home", Mission: new("battle", "front", false), DetachmentOf: "base");
        var units = ImmutableArray.Create(group).ToBuilder();
        Assert.Equal(0, FormationDeployments.Thin(units, front, shortage, policy, date, _ => false));
        Assert.Equal(400, FormationDeployments.Thin(units, front, shortage, policy, date, _ => true));
        Assert.Equal(800, units.Single(g => g.Mission != null).Personnel);
        Assert.Equal(1200, units.Sum(g => g.Personnel));
    }

    [Fact]
    public void CampaignContinuityReserveLossesAndReleasesCannotConsumeRegulars()
    {
        var force = February.Value.Security!.Defense.First(f => f.CountryId == "USA");
        var date = February.Value.Date;
        var roster = force.Composition!;
        var home = ArmyFormations.For(roster).First(g => g.Branch == MilitaryBranch.Land).Home;
        roster = roster with
        {
            UnassignedPersonnel = roster.UnassignedPersonnel + 150,
            Services = [.. roster.Services.Select(x => x.Plan.Branch != MilitaryBranch.Unallocated ? x :
                x with { Plan = x.Plan with { Personnel = x.Plan.Personnel + 150 } })]
        };
        ImmutableArray<ReserveCohort> cohorts = [new(date.AddMonths(-1), 100), new(date, 50)];
        var assigned = MilitaryAccounting.RotateReservists(roster, ref cohorts, date, true, 200, home);
        var column = Assert.Single(ArmyFormations.For(assigned), MilitaryAccounting.Reservist);
        Assert.Equal(100, column.Personnel);
        var deployed = column with { Mission = new("front", "X", false), RegionId = "X", Personnel = 80 };
        var start = force with { Composition = assigned, MobilizedPersonnel = 150, ReserveCohorts = cohorts };
        var after = MilitaryAccounting.AccountReserveLosses(start, start with
        {
            Composition = ArmyFormations.Apply(assigned, ArmyFormations.For(assigned).Replace(column, deployed), date)
        });
        Assert.Equal(130, after.MobilizedPersonnel);
        cohorts = after.ReserveCohorts!.Value;
        Assert.Equal(80, cohorts.Sum(c => c.Assigned));
        Assert.Equal(50, cohorts[1].Personnel);
        Assert.Same(after.Composition, MilitaryAccounting.RotateReservists(after.Composition!, ref cohorts, date, false, 200));
        var returned = ArmyFormations.Apply(assigned, ArmyFormations.For(assigned).Replace(column,
            column with { Personnel = 80 }), date);
        var partial = MilitaryAccounting.RotateReservists(returned, ref cohorts, date, false, 40);
        var retained = Assert.Single(ArmyFormations.For(partial), MilitaryAccounting.Reservist);
        Assert.Equal(40, retained.Personnel);
        Assert.Equal(50, retained.Establishment);
        Assert.Equal(CampaignModel.Staffing(deployed), CampaignModel.Staffing(retained));
        Assert.Equal(40, cohorts.Sum(c => c.Assigned));
        var released = MilitaryAccounting.RotateReservists(partial, ref cohorts, date, false, 200);
        Assert.Equal(0, cohorts.Sum(c => c.Assigned));
        Assert.Equal(ArmyFormations.For(roster).ToArray(), ArmyFormations.For(released).ToArray());
    }
}
