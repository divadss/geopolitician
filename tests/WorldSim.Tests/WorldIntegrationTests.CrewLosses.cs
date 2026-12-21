using System.Collections.Immutable;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void OverseasCrewLossesUseTheRightServiceAndNeverTouchLandedOrOutboundTroops()
    {
        ArmyFormation Unit(string id, string mode, int remaining = 0, string? landing = null) =>
            new(id, "home", MilitaryBranch.Land, 50, Mission: new("joint", "home", false,
                new(mode, "terminal", 15, 100, remaining) { LandingBattle = landing }));
        var groups = ImmutableArray.Create(Unit("air", "airport"), Unit("out", "port", 3), Unit("sea", "port"),
            Unit("landed", "port", landing: "shore"), new ArmyFormation("crew", "base", MilitaryBranch.Navy, 20),
            new ArmyFormation("pilot", "field", MilitaryBranch.Air, 10)).ToBuilder();
        Assert.Equal(50, ConflictRecoveryCalendar.RemoveCrew(groups,
            new("war", "A", MilitaryBranch.Land, 500, .5, Campaign: "joint")));
        Assert.Equal(20, ConflictRecoveryCalendar.RemoveCrew(groups,
            new("war", "A", MilitaryBranch.Navy, 500, .5)));
        Assert.Equal(0, ConflictRecoveryCalendar.RemoveCrew(groups,
            new("war", "A", MilitaryBranch.Air, 500, .5, Region: "wrong")));
        Assert.Equal(2, ConflictRecoveryCalendar.RemoveCrew(groups,
            new("war", "A", MilitaryBranch.Air, 2, .5, Region: "field")));
        Assert.Equal(158, groups.Sum(g => g.Personnel));
        Assert.DoesNotContain(groups, g => g.Id is "sea" or "crew");
    }

    [Fact]
    public void OverseasFleetExposureRequiresAnOpponentAndCannotExceedAvailableShips()
    {
        Assert.Equal(42, ConflictRecoveryCalendar.CrewSize(10000, 100));
        Assert.Equal(84, ConflictRecoveryCalendar.CrewSize(10000, 50));
        Assert.Equal(0, ConflictRecoveryCalendar.Opposition(500, 0));
        Assert.True(ConflictRecoveryCalendar.Opposition(100, 10) < ConflictRecoveryCalendar.Opposition(10, 100));
        Assert.Equal((0, 0), ConflictRecoveryCalendar.HullLosses(0, 1, 1, .95, .95, true));
        Assert.Equal((0, 0), ConflictRecoveryCalendar.HullLosses(10, 0, 1, .95, .95, true));
        var ordinary = ConflictRecoveryCalendar.HullLosses(80, .6, 1, .2, .2, false);
        var crisis = ConflictRecoveryCalendar.HullLosses(80, 1, 1, .2, .2, true);
        Assert.True(crisis.Sunk > ordinary.Sunk);
        Assert.InRange(crisis.Sunk + crisis.Damaged, 1, 80);
    }

    [Fact]
    public void CoastalRepairsAndReplacementsAreNotFreshCasualties()
    {
        var force = February.Value.Security!.Defense.First(f => f.CountryId == "USA");
        var stock = new FieldInventory(EquipmentCategory.SurfaceShips, February.Value.Date, 3, 5, 2, 0, 0, 0, 0, 0);
        var before = force with { FieldInventory = [stock] };
        var serviced = stock with { Repaired = 6, InRepair = 1, Replaced = 1 };
        Assert.Equal((0, 0), ConflictRecoveryCalendar.CoastalLosses(before, force with { FieldInventory = [serviced] }));
        var hit = serviced with { Destroyed = 4, InRepair = 3 };
        Assert.Equal((1, 2), ConflictRecoveryCalendar.CoastalLosses(before, force with { FieldInventory = [hit] }));
    }

    [Fact]
    public void OverseasRaidLossesDebitAircraftOnlyOnceAndReturnSurvivorsToTheirService()
    {
        var world = February.Value;
        var date = world.Date;
        var force = world.Security!.Defense.First(f => f.CountryId == "USA");
        var origin = ArmyFormations.For(force.Composition!).MaxBy(g => g.Branch == MilitaryBranch.Air && g.Movement == null ? g.Personnel : 0)!.RegionId;
        var target = Scenario.Countries.Single(c => c.Id == "RUS").Regions.First().Id;
        var war = new DisputeState("war", "war", "USA", "RUS", "", "", 0, 0, date, null, null, "", [], Initiator: "USA");
        var incident = new StrategicIncident("raid", date, "war", "USA", target, StrategicIncidentKind.Bombardment);
        var state = world.Security with
        {
            Defense = [force with { AircraftLosses = [new(date, origin, EquipmentType.Bombers, 60, null, false, 2)] }],
            Disputes = [war],
            BattleUpdates = [],
            ServiceLosses = [],
            ServiceRecovery = [],
            StrategicHistory = [new(incident, "raid", new(2, 2, 70))]
        };
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var changes = new List<ServiceChange>();
        var engine = new ConflictRecoveryCalendar(Scenario, Scenario.Security!);
        var after = engine.CountServiceLosses(state, date, events, null, changes, world.Security);
        var ledger = Assert.Single(after.ServiceLosses!.Value);
        Assert.Equal(MilitaryBranch.Air, ledger.Branch);
        Assert.Equal(8, ledger.PersonnelUnavailable);
        Assert.Equal(force.ActivePersonnel - 8, after.Defense[0].ActivePersonnel);
        Assert.Equal(2, Assert.Single(after.Defense[0].AircraftLosses!.Value).Count);
        Assert.Equal(2, changes.Sum(c => c.Aircraft));
        Assert.Equal(8, ledger.Deaths + ledger.Injuries + ledger.Captive + ledger.Missing);
        var accounts = ConflictCharges.Allocate(state, after, date, new Dictionary<string, BattleDay>(), after.Defense.ToDictionary(f => f.CountryId), _ => 1, changes);
        Assert.Equal((long)ledger.Deaths!.Value, accounts["war"].ServiceDeaths);
        var recovered = ConflictRecoveryCalendar.AdvanceServiceRecovery(after, world.Countries.ToDictionary(c => c.Id), date.AddYears(1), events);
        Assert.True(recovered.Defense[0].ActivePersonnel <= force.ActivePersonnel - ledger.Deaths);
        Assert.Equal(0, recovered.ServiceLosses!.Value[0].Recovering);
    }

    [Fact]
    public void FieldSustainmentRequiresEstablishedAccessAndPreservesMedicalProtection()
    {
        var supplied = new FieldForce(1000, 900, .8, .8, .8, .8, 0, .5, 0, 0, .5, .5, 0, 0, 0, 0, 2, 50, .5, 0, 0, 0, 0, 0, 0);
        var front = new FormationFront("battle", "target", "A", .2, false, true, supplied, ActiveDays: 70);
        Assert.True(DeploymentLogistics.GroundFactor(front) > 1);
        Assert.Equal(1, DeploymentLogistics.GroundFactor(front with { ActiveDays = 7 }));
        Assert.Equal(1, DeploymentLogistics.GroundFactor(front with { Condition = supplied with { Isolation = 1 } }));
        Assert.Equal(1, DeploymentLogistics.GroundFactor(front with { Limited = true }));
        Assert.Equal(0, ConflictImpacts.CivilExposure(0, 2000000, 0));
        Assert.True(ConflictImpacts.CivilExposure(3, 2000000, 0) > ConflictImpacts.CivilExposure(1, 2000000, 0));
        Assert.True(ConflictImpacts.CivilExposure(1, 2000000, 1) < ConflictImpacts.CivilExposure(1, 2000000, 0));
    }
}
