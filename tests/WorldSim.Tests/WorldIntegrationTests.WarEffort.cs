using System.Collections.Immutable;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void WarEffortScaleDependsOnBothSidesAndEscalation()
    {
        WarMandate Side(string country, int people)
        {
            var member = DelegateFor(country, country);
            return member with { Entry = member.Entry with { Personnel = people } };
        }
        var council = new WarStrategy(Scenario.Start, [Side("A", 600000), Side("B", 800000)], []);
        Assert.Equal("Limited war", WarEffort.Classify(council, 1, 0, false));
        Assert.Equal("Regional war", WarEffort.Classify(council, 12, 1, false));
        Assert.Equal("Major war", WarEffort.Classify(council, 60, 2, false));
        Assert.Equal("Total war", WarEffort.Classify(council, 100, 2, true));
        Assert.Equal("Limited war", WarEffort.Classify(council with { Members = [Side("A", 500), Side("B", 800000)] }, 150, 2, true));
        Assert.True(WarEffort.LocalPause(.7, 10, false) < WarEffort.LocalPause(0, 10, false));
    }

    [Fact]
    public void WarEffortNeedsPreparationAndRecoverableBases()
    {
        var side = new FieldForce(900, 600, .8, .8, .8, .8, 0, .5, 0, 0, .5, .5, 0, 0, 0, 0, 2, 50, .5, 0, 0, 0, 0, 0, 0);
        Assert.False(WarEffort.Offensive(side, 22, false));
        var ready = side with { PreparationDays = 14 };
        Assert.True(WarEffort.Offensive(ready, 22, false));
        Assert.False(WarEffort.Offensive(ready with { Ammunition = .2 }, 22, false));
        Assert.False(WarEffort.Offensive(ready, 22, true));
        var force = February.Value.Security!.Defense.First(f => f.CountryId == "USA");
        var date = February.Value.Date;
        var site = ArmyFormations.For(force.Composition!).Where(g => g.Branch == MilitaryBranch.Air && g.Movement == null).MaxBy(g => g.Personnel)!;
        var capacity = StrikeOperations.Capacity(force, site.RegionId, date, 1, 500);
        Assert.True(capacity > 4);
        var hit = StrikeOperations.Hit(force, site.RegionId, date, 100);
        Assert.True(StrikeOperations.Capacity(hit, site.RegionId, date, 1, 500) < capacity);
        Assert.Equal(1, StrikeOperations.Availability(hit, "other", date));
        Assert.True(StrikeOperations.Availability(hit, site.RegionId, date.AddDays(10)) > StrikeOperations.Availability(hit, site.RegionId, date));
        var stock = StrikeOperations.Stock(force, date);
        var used = StrikeOperations.Spend(force, date, (int)stock.Missiles, true);
        Assert.Equal(0, StrikeOperations.Capacity(used, site.RegionId, date, 1, 500, sea: true));
        Assert.Equal(0, StrikeOperations.Stock(used, date.AddDays(60)).Missiles);
        Assert.Equal((int)stock.Missiles, used.Conventional![MissileKind.Cruise].Used - force.Conventional![MissileKind.Cruise].Used);
        Assert.True(used.Conventional[MissileKind.Cruise].Balances());
    }

    [Fact]
    public void NavalFireRequiresAnAvailableCrewForEachCombatant()
    {
        var date = February.Value.Date;
        var force = February.Value.Security!.Defense.Single(f => f.CountryId == "USA");
        var crew = EquipmentMarket.Offers.Single(o => o.Type == EquipmentType.SurfaceCombatants).CrewPerUnit;
        var shortWatch = new ArmyFormation("watch", "US-CA", MilitaryBranch.Navy, crew - 1);
        var relief = shortWatch with { Id = "relief", Personnel = 1 };
        DefenseState Manning(ArmyFormation unit) => force with
        {
            Composition = force.Composition! with { Formations = [shortWatch, unit] },
            Strikes = null
        };
        int Salvo(ArmyFormation unit) => StrikeOperations.Capacity(Manning(unit), "target", date, 1, 200, sea: true);

        Assert.Equal(1, Salvo(relief));
        Assert.Equal(0, Salvo(relief with { Branch = MilitaryBranch.Air }));
        Assert.Equal(0, Salvo(relief with { RestUntil = date.AddDays(1) }));
        Assert.Equal(1, Salvo(relief with { RestUntil = date }));
        Assert.Equal(0, Salvo(relief with { SuppressedUntil = date }));
        Assert.Equal(0, Salvo(relief with { DispersedUntil = date }));
        Assert.Equal(0, Salvo(relief with { Mission = new("troopship", "shore", false, new("port", "berth", 0, 1, 2)) }));
        Assert.Equal(3, StrikeOperations.CrewedCombatants(Manning(relief with { Personnel = 2 * crew + 1 }), date));
    }

    [Fact]
    public void OperationalHullsRespectTheDamageDateAndTheCrewsOfDeliveredShips()
    {
        var date = February.Value.Date;
        var navy = February.Value.Security!.Defense.Single(f => f.CountryId == "USA");
        var service = navy.Composition!.Services.Single(s => s.Plan.Branch == MilitaryBranch.Navy);
        var sailors = new ArmyFormation("sailors", "US-CA", MilitaryBranch.Navy, 2500);
        var order = new EquipmentPurchase(Guid.Empty, EquipmentType.PatrolAndSupportShips, 3, 70, "US-CA",
            CrewSource.Unallocated, 18, 30, date.AddMonths(-1), ProcurementStatus.Delivered, date)
        {
            FieldLoss = new(EquipmentCategory.SurfaceShips, date, 1, 1, 0, 1, 1, 0, 0, 0)
        };
        var dedicated = sailors with { Id = "patrol", EquipmentPurchaseId = order.Id, Personnel = 90 };
        var roster = navy.Composition with
        {
            Services = [service with { Plan = service.Plan with { SurfaceFleet = 10 } }],
            Formations = [sailors, dedicated]
        };
        var force = navy with
        {
            Composition = roster,
            Governance = null,
            Strikes = null,
            FieldInventory =
            [
                new(EquipmentCategory.SurfaceShips, date, 3, 1, 0, 1, 1, 0, 0, 0),
                new(EquipmentCategory.AircraftCarriers, date, 0, 0, 0, 1, 0, 0, 0, 0)
            ],
            EquipmentPurchases = [order]
        };
        Assert.Equal(10, NavalReadiness.SurfaceHulls(force, date.AddDays(-1), operational: true));
        Assert.Equal(8, NavalReadiness.SurfaceHulls(force, date, operational: false));
        Assert.Equal(6, NavalReadiness.SurfaceHulls(force, date, operational: true));
        var resting = sailors with { RestUntil = date.AddDays(1) };
        var offDuty = force with { Composition = roster with { Formations = [resting, dedicated] } };
        Assert.Equal(1, NavalReadiness.SurfaceHulls(offDuty, date, operational: true));
        Assert.Equal(0, StrikeOperations.CrewedCombatants(offDuty, date));
        Assert.Equal(StrikeOperations.Stock(force, date).Missiles, StrikeOperations.Stock(offDuty, date).Missiles);
        var noCrews = force with { Composition = roster with { Formations = [resting] } };
        Assert.Equal(0, OverseasCalendar.Fleet(noCrews, date));
        Assert.Equal(5, NavalReadiness.SurfaceHulls(noCrews, date.AddDays(1), operational: true));
        Assert.Equal(0, NavalReadiness.SurfaceHulls(force with
        {
            Composition = roster with { Formations = [sailors with { Personnel = 17 }, dedicated with { Personnel = 17 }] }
        }, date, operational: true));
    }

    [Fact]
    public void WarEffortTrainingAndReleaseConservePersonnel()
    {
        var force = February.Value.Security!.Defense.First(f => f.CountryId == "USA");
        var date = February.Value.Date;
        var source = force.Composition!;
        var roster = source with
        {
            UnassignedPersonnel = source.UnassignedPersonnel + 150,
            Services = [..source.Services.Select(x => x.Plan.Branch != MilitaryBranch.Unallocated ? x :
                x with { Plan=x.Plan with { Personnel=x.Plan.Personnel+150 } })]
        };
        ImmutableArray<ReserveCohort> cohorts = [new(date.AddMonths(-1), 100), new(date, 50)];
        var assigned = MilitaryAccounting.RotateReservists(roster, ref cohorts, date, true, 200);
        Assert.Equal(100, cohorts.Sum(c => c.Assigned));
        Assert.Equal(roster.UnassignedPersonnel - 100, assigned.UnassignedPersonnel);
        Assert.Equal(roster.Services.Sum(c => c.Plan.Personnel), assigned.Services.Sum(c => c.Plan.Personnel));
        Assert.Equal(ArmyFormations.For(roster).Sum(g => g.Personnel) + 100, ArmyFormations.For(assigned).Sum(g => g.Personnel));
        var returned = MilitaryAccounting.RotateReservists(assigned, ref cohorts, date, false, 200);
        Assert.Equal(roster.UnassignedPersonnel, returned.UnassignedPersonnel);
        Assert.Equal(0, cohorts.Sum(c => c.Assigned));
    }

    [Fact]
    public void WarEffortHospitalDeathIsRecordedOnlyOnceEvenAfterPeace()
    {
        Assert.Equal(0, ConflictRecoveryCalendar.MedicalStrain(5, 10000, 1, 1));
        Assert.Equal(1, ConflictRecoveryCalendar.MedicalStrain(1000, 10000, .2, .3));
        var world = February.Value;
        var date = world.Date;
        var region = Scenario.Countries.Single(c => c.Id == "USA").Regions[0].Id;
        var member = DelegateFor("USA", "USA") with { Wounded = 2 };
        var h = new ConflictHistory(date, date, "Settlement", 50, 50, 1, 4, 50, 50, 20, [], [], Injured: 2)
        { Strategy = new(date, [member], []) };
        var war = new DisputeState("war", "war", "USA", "RUS", "", "", 0, 0, date.AddMonths(-2), date.AddDays(-1), null, "", [],
            Chronicle: h, ActiveWarId: "old");
        var state = world.Security! with
        {
            Disputes = [war],
            ServiceDeathsByResidence = null,
            ServiceLosses = [new("USA", MilitaryBranch.Land, 2, date, 0, 2, 2)],
            ServiceRecovery = [new("cause", "USA", region, MilitaryBranch.Land, date, 2, 0, 0, 0, "critical", WarId: "old", Origin: "transport")]
        };
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var governments = world.Countries.ToDictionary(c => c.Id);
        var next = ConflictRecoveryCalendar.AdvanceServiceRecovery(state, governments, date, events);
        var history = next.Disputes[0].Chronicle!;
        Assert.Equal(2, history.ServiceDeaths);
        Assert.Equal(0, history.Injured);
        Assert.Equal(2, history.Strategy!.Members[0].DiedOfWounds);
        Assert.Equal(2, history.Strategy.Members[0].TransportDeaths);
        Assert.Equal(2, next.ServiceDeathsByResidence![region]);
        Assert.Equal(0, next.ServiceLosses!.Value[0].Recovering);
        Assert.Same(next, ConflictRecoveryCalendar.AdvanceServiceRecovery(next, governments, date, events));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void HospitalReportsOnTheSameDayStayWithTheirOriginalEpisodeAndMonth(bool previousStrategy)
    {
        var world = February.Value;
        var date = world.Date;
        var month = new DateOnly(date.Year, date.Month, 1);
        var prior = month.AddMonths(-1);
        var member = DelegateFor("USA", "USA");
        ConflictHistory History(int wounded, DateOnly on) => new(on, on, "Combat", 10, 10, 1, 1, 50, 50, 20, [], [], Injured: wounded)
        {
            Strategy = new(on, [member with { Wounded = wounded }], []),
            FrontMonths = [new(on, "line", "A", Wounded: wounded, Critical: wounded), new(on, "other", "B")]
        };
        var old = History(4, prior);
        var previous = new PreviousConflictEpisode("previous", prior, true, month.AddDays(-1), "Peace", [],
            previousStrategy ? old : old with { Strategy = null });
        var war = new DisputeState("war", "war", "USA", "RUS", "", "", 0, 0, month, null, null, "", [],
            Chronicle: History(5, month), ActiveWarId: "current", EarlierWars: [previous]);
        var injury = new ServiceRecoveryCohort("one", "USA", "home", MilitaryBranch.Land, date, 1, 0, 0, 0, "critical",
            WarId: "current", Origin: "transport", Battle: "line", InjuryMonth: month);
        var later = injury with { CauseId = "later", DueOn = date.AddDays(1), Personnel = 2 };
        var state = world.Security! with
        {
            Disputes = [war],
            ServiceDeathsByResidence = null,
            ServiceLosses = [new("USA", MilitaryBranch.Land, 9, date, 0, 9, 9)],
            ServiceRecovery = [injury, later,
                injury with { CauseId = "old", WarId = "previous", InjuryMonth = prior, Personnel = 4, DueOn = date.AddDays(-1) },
                injury with { CauseId = "two", Origin = "march", Personnel = 2 }]
        };
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var next = ConflictRecoveryCalendar.AdvanceServiceRecovery(state, world.Countries.ToDictionary(c => c.Id), date, events);
        var current = next.Disputes[0].Chronicle!;
        var archived = next.Disputes[0].EarlierWars!.Value[0].Chronicle!;
        Assert.Equal(3, current.ServiceDeaths);
        Assert.Equal(2, current.Injured);
        Assert.Equal(1, current.Strategy!.Members[0].TransportDeaths);
        Assert.Equal(2, current.Strategy.Members[0].MarchDeaths);
        Assert.Equal(3, current.FrontMonths!.Value[0].DiedOfWounds);
        Assert.Equal(0, current.FrontMonths.Value[1].DiedOfWounds);
        Assert.Equal(4, archived.ServiceDeaths);
        Assert.Equal(0, archived.Injured);
        Assert.Equal(previousStrategy, archived.Strategy != null);
        Assert.Equal(0, archived.FrontMonths!.Value[0].Critical);
        Assert.Equal(7, next.ServiceDeathsByResidence!["home"]);
        Assert.Equal(later, Assert.Single(next.ServiceRecovery!.Value));
        Assert.Equal(["one-died", "old-died", "two-died"], events.Select(e => e.Id));
        Assert.Equal(5, war.Chronicle!.FrontMonths!.Value[0].Critical);
    }
}
