using System.Text.Json;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void FleetGradesUseOnlyReadyHullsAndDeliveredBoatsRetainConventionalRoles()
    {
        var world = February.Value;
        var rules = Scenario.Security!;
        var force = world.Security!.Defense.Single(d => d.CountryId == "USA");
        var date = world.Date;
        var fleet = NavalCapabilities.FromInventory(rules, force, date,
        [
            new(EquipmentCategory.SurfaceShips, 24, null, Groups:
            [
                new(EquipmentType.SurfaceCombatants, 10, 60, 2),
                new(EquipmentType.SurfaceCombatants, 12, 98, 0),
                new(EquipmentType.PatrolAndSupportShips, 2, 35)
            ]),
            new(EquipmentCategory.SurfaceShips, 1, 80, Type: EquipmentType.SurfaceCombatants, Purchased: true),
            new(EquipmentCategory.Submarines, 12, null, Groups:
                [new(EquipmentType.Submarines, 12, 75, 4)], Purchased: true),
            new(EquipmentCategory.AircraftCarriers, 2, null, Groups:
                [new(EquipmentType.AircraftCarriers, 2, 85, 1)])
        ]);
        var baseline = rules.EquipmentEstimates![force.CountryId].TechBaseline;
        Assert.Equal(ServiceTechnology.For(force, EquipmentCategory.SurfaceShips, 54, date, false, baseline), fleet.Ships);
        Assert.Equal(ServiceTechnology.For(force, EquipmentCategory.Submarines, 75, date, true, baseline), fleet.Subs);
        Assert.Equal(3, fleet.Combatants);
        Assert.Equal(2, fleet.Patrol + fleet.Replenishment + fleet.Sweepers + fleet.Landing + fleet.Auxiliary);
        Assert.Equal(4, fleet.Diesel);
        Assert.Equal(0, fleet.NuclearAttack + fleet.Strategic);
        Assert.Equal(1, fleet.Carriers);
    }

    [Fact]
    public void UnderseaRolesPartitionReadyHullsAndDependOnWatersAndGeneration()
    {
        var world = new WorldEngine(Scenario).Create();
        var rules = Scenario.Security!;
        NavalCapabilities Fleet(string id)
        {
            var force = world.Security!.Defense.Single(d => d.CountryId == id);
            var fleet = NavalCapabilities.Read(rules, force, world.Date);
            var stock = EquipmentRoster.DetailedAt(rules, id, world.Date, force);
            int Count(EquipmentCategory category) => stock.Where(e => e.Category == category).Sum(e => e.Count ?? 0);
            Assert.Equal(Count(EquipmentCategory.Submarines), fleet.AttackSubs + fleet.Strategic);
            Assert.Equal(Count(EquipmentCategory.SurfaceShips), fleet.Combatants + fleet.Patrol + fleet.Replenishment +
                fleet.Sweepers + fleet.Landing + fleet.Auxiliary);
            return fleet;
        }
        var us = Fleet("USA");
        var korea = Fleet("PRK");
        Assert.Equal((18, 57, 12), (us.Strategic, us.NuclearAttack, us.Carriers));
        Assert.Equal((27, 52, 37), (us.Cruisers, us.Destroyers, us.Frigates));
        Assert.Equal(.75, CarrierCapability.For(Scenario.Security!, "USA", 90).NuclearShare);
        Assert.Equal((60, 20), (korea.CoastalSubs, korea.Diesel));
        var south = Fleet("KOR");
        Assert.Equal((3, 6), (south.CoastalSubs, south.Diesel));
        var french = Fleet("FRA");
        Assert.Equal((4, 6, 2), (french.Strategic, french.NuclearAttack, french.Diesel));
        Assert.Equal(5, Fleet("CHN").NuclearAttack);
        foreach (var country in new[] { "BGD", "MMR", "MYS", "THA", "SAU" })
            Assert.Equal(0, Fleet(country).AttackSubs);
        Assert.True(us.SecondStrike > 0);
        Assert.Equal(0, korea.SecondStrike);
        Assert.True(us.Quiet > korea.Quiet && us.Detection > korea.Detection);
        Assert.True(korea.Underwater(true) > korea.Underwater(false));
        Assert.True(us.Underwater(false) > korea.Underwater(false));
        Assert.True(us.Screening(korea) > korea.Screening(us));
        Assert.True(us.Escorts > 0);
        Assert.True(Fleet("JPN").Detection > 0);
        Assert.Equal(0, Fleet("CZE").Control(true));
    }

    [Fact]
    public void FlightDeckLossStopsOperationsAndRepairCannotRecreateASunkHull()
    {
        var world = new WorldEngine(Scenario).Create();
        var state = world.Security!;
        var force = state.Defense.Single(d => d.CountryId == "USA");
        var initial = force.Composition!.CarrierAirGroups!.Value.Length;
        var losses = new ConflictRecoveryCalendar(Scenario, Scenario.Security!);
        var claims = new List<ConflictRecoveryCalendar.CrewClaim>();
        var lost = losses.HitCarrier(force, world.Date, "test", 0, claims, out var sunk, out _);
        var damaged = losses.HitCarrier(lost, world.Date, "test", 1, claims, out _, out var disabled);
        Assert.Equal(1, sunk);
        Assert.Equal(1, disabled);
        Assert.Equal(2, claims.Count);
        Assert.True(claims[0].Aircraft > 0);
        Assert.Equal(claims[0].Aircraft, damaged.AircraftLosses!.Value.Sum(l => l.Count));
        var saved = JsonSerializer.Deserialize<DefenseState>(JsonSerializer.Serialize(damaged))!;
        var calendar = new CarrierAviation(Scenario, Scenario.Security!);
        int Wings(DefenseState navy) => calendar.Update(state with { Defense = [navy] }, navy.FieldInventory!.Value.Single().On)
            .Defense.Single().Composition!.CarrierAirGroups!.Value.Length;
        Assert.Equal(initial - 2, Wings(saved));
        var row = Assert.Single(saved.FieldInventory!.Value);
        for (var i = 1; i < 202; i++)
            row = FieldOperations.Settle(row, world.Date.AddDays(i), initial - 2, 0, 0, 1, 1);
        Assert.Equal(1, row.InRepair);
        row = FieldOperations.Settle(row, world.Date.AddDays(202), initial - 2, 0, 0, 1, 1);
        Assert.Equal(0, row.InRepair);
        Assert.Equal(1, row.Destroyed);
        Assert.Equal(initial - 1, Wings(saved with { FieldInventory = [row] }));
        Assert.True(CarrierCapability.For(Scenario.Security!, "USA", 90).Capacity > CarrierCapability.For(Scenario.Security!, "ITA", 70).Capacity);
    }

    [Fact]
    public void ModernisationAndMissionEnablersRequireEquipmentAndResources()
    {
        var force = new WorldEngine(Scenario).Create().Security!.Defense.Single(d => d.CountryId == "USA") with
        { Readiness = 90, ApprovedMonthlyBudget = 5000 };
        var first = new DateOnly(2000, 1, 1);
        var later = first.AddYears(25);
        var old = ServiceTechnology.For(force, EquipmentCategory.Aircraft, 75, later);
        var rebuilt = force with { Refits = new(later, 0, 18, 0) };
        var upgraded = ServiceTechnology.For(rebuilt, EquipmentCategory.Aircraft, 75, later);
        Assert.True(upgraded.Availability > old.Availability && upgraded.Power > old.Power);
        Assert.Equal(ServiceTechnology.For(force, EquipmentCategory.Tanks, 75, later),
            ServiceTechnology.For(rebuilt, EquipmentCategory.Tanks, 75, later));
        var initial = AirSupport.For(force, first, 90, 200, 80);
        var modern = AirSupport.For(rebuilt, later, 90, 200, 80);
        Assert.Equal(0, initial.Stealth);
        Assert.True(modern.Stealth > 0 && modern.Precision > initial.Precision);
        Assert.True(modern.Refuelling > 0 && modern.Warning > 0 && modern.Jammers > 0);
        var tactical = AirSupport.For(force with { CountryId = "PRK" }, first, 26, 10, 5);
        Assert.True(tactical.Radius(StrikePlatform.Bomber, 55, false) < initial.Radius(StrikePlatform.Bomber, 55, false));
        Assert.False(tactical.Strategic);
        var empty = AirSupport.For(rebuilt, later, 90, 0, 0);
        Assert.Equal(0, empty.Warning + empty.Refuelling + empty.Jammers);
        Assert.Equal(0, AirSupport.MissileDefence("USA", 2000, 90, true));
        Assert.True(AirSupport.MissileDefence("USA", 2000, 90, false) > 0);
        Assert.True(AirSupport.MissileDefence("USA", 2025, 90, true) > 0);
    }

    [Fact]
    public void NavalPatrolsAffectTradeDuringWarAndMinesClearInPeace()
    {
        var engine = new WorldEngine(Scenario with { EventSeed = 17 });
        var world = engine.Declare(engine.Create(), "PRK", "KOR", null);
        for (var d = 0; d < 14; d++) world = engine.Advance(world, true);
        var risk = world.Security!.Defense.Single(f => f.CountryId == "KOR").Approaches;
        Assert.NotNull(risk);
        Assert.True(risk.Interdiction > 0);
        var hazard = ConflictRecoveryCalendar.Approaches(world.Date, risk, .4, 0, .1);
        var clear = ConflictRecoveryCalendar.Approaches(world.Date.AddDays(7), hazard, 0, 10, 0);
        Assert.True(clear.Mines < hazard.Mines && clear.Interdiction < hazard.Interdiction);
        var trade = new MaritimeTrade(Scenario, world, world.Date, new Dictionary<string, Shipyard>(), _ => 1);
        var peace = world with
        {
            Security = world.Security with
            { Defense = [.. world.Security.Defense.Select(f => f with { Approaches = null })] }
        };
        var baseline = new MaritimeTrade(Scenario, peace, world.Date, new Dictionary<string, Shipyard>(), _ => 1);
        static double Capacity(MaritimeTrade t) => t.Finish().Ports.Where(p => p.CountryId == "KOR").Sum(p => p.Capacity);
        Assert.True(Capacity(trade) < Capacity(baseline));
    }

    [Fact]
    public void StrategicPatrolNeedsAvailableSubmarineAndResponseRequiresIndependentReview()
    {
        var world = February.Value;
        var state = NuclearWar("RUS", "USA");
        var first = new NuclearCrisisReport("prior", "survival", world.Date, world.Date.AddDays(3), "RUS", "USA", UsedBy: "RUS")
        {
            Action = new("RUS", "Bomber", 1, 0, 1, "Local", "test")
        };
        state = state with { NuclearAffairs = state.NuclearAffairs! with { Reports = [first] } };
        var events = System.Collections.Immutable.ImmutableArray.CreateBuilder<WorldEvent>();
        var pending = ReviewDays(state, 439, 4, 3, events);
        Assert.Single(pending.NuclearAffairs!.Reports!.Value);
        Assert.Equal("prior", Assert.Single(pending.NuclearAffairs.Councils!.Value).AnswerTo);
        var saved = JsonSerializer.Deserialize<NuclearAffairs>(JsonSerializer.Serialize(pending.NuclearAffairs));
        var next = ReviewDays(pending with { NuclearAffairs = saved }, 439, 7, 1, events);
        var response = Assert.Single(next.NuclearAffairs!.Reports!.Value, r => r.UsedBy == "USA");
        Assert.Equal("Submarine", response.Action!.Delivery);
        Assert.Equal("prior", response.Action.AnswerTo);
        Assert.False(response.Action.Breach);
        Assert.Equal(response.On, next.NuclearAffairs.Reports.Value[0].ReplyDecidedOn);
        Assert.Null(response.ReplyDecidedOn);
        var force = state.Defense.Single(d => d.CountryId == "USA");
        var fleet = NavalCapabilities.Read(Scenario.Security!, force, world.Date);
        var docked = force with { FieldInventory = [new(EquipmentCategory.Submarines, world.Date, 0, fleet.Strategic + fleet.AttackSubs, 0, 0, 0, 0, 0, 0)] };
        var model = new NuclearDiplomacy(Scenario, Scenario.Security!);
        Assert.Equal("Submarine", model.Means(force, world.Date, .1));
        Assert.NotEqual("Submarine", model.Means(docked, world.Date, .1));
        foreach (var unconfirmed in new[] { first with { UsedBy = null, Action = null },
            first with { UsedBy = null, Action = first.Action with { Stopped = 1, RegionId = null, Scope = "Intercepted" } } })
        {
            var quiet = state with { Occupations = [], NuclearAffairs = state.NuclearAffairs with { Reports = [unconfirmed] } };
            var result = ReviewDays(quiet, 439, 4, 5, events);
            Assert.Null(result.NuclearAffairs!.Councils);
            Assert.Single(result.NuclearAffairs.Reports!.Value);
        }
    }

    [Fact]
    public void NavalCalibrationEscortAttritionOverFortyFiveDays()
    {
        var sunkTotal = 0;
        var damagedTotal = 0;
        const int trials = 4096;
        for (var seed = 0; seed < trials; seed++)
        {
            var rolls = new Random(seed);
            var ready = 23;
            for (var day = 0; day < 45; day++)
            {
                var (sunk, damaged) = ConflictRecoveryCalendar.HullLosses(ready, 1, 1, rolls.NextDouble(), rolls.NextDouble(), false);
                ready -= sunk + damaged;
                sunkTotal += sunk;
                damagedTotal += damaged;
            }
        }
        Assert.InRange(sunkTotal / (double)trials, 3.8, 4.2);
        Assert.InRange(damagedTotal / (double)trials, 5.8, 6.2);
    }

    [Theory]
    [InlineData(EquipmentCategory.SurfaceShips, 30, 350)]
    [InlineData(EquipmentCategory.Submarines, 90, 1530)]
    [InlineData(EquipmentCategory.AircraftCarriers, 202, 540)]
    public void NavalCalibrationRepairQueuesPreserveDamageAndCannotBankWork(EquipmentCategory category,
        int routine, int major)
    {
        var date = new DateOnly(2000, 1, 1);
        var row = new FieldInventory(category, date, 0, 3, 0, 0, 0, 0, 0, 0) { MajorRepairs = 1 };
        row = FieldOperations.Settle(row, date, 4, 0, 0, 0, 1);
        Assert.Equal((0, 3, 0d, 0d), (row.Destroyed, row.InRepair, row.RepairCredit, row.MajorRepairCredit));
        for (var day = 1; day <= major; day++)
        {
            row = FieldOperations.Settle(row, date.AddDays(day), 4, 0, 0, 1, 1);
            if (day == routine / 2)
                row = JsonSerializer.Deserialize<FieldInventory>(JsonSerializer.Serialize(row))!;
            Assert.Equal(0, row.Destroyed);
            Assert.Equal(day < major ? 1 : 0, row.MajorRepairs);
            Assert.Equal(Math.Min(day / routine, 2) + (day == major ? 1 : 0), row.Repaired);
            Assert.Equal(3, row.InRepair + row.Repaired);
        }
        Assert.Equal((0d, 0d), (row.RepairCredit, row.MajorRepairCredit));
    }

    [Fact]
    public void DeckCrewsCannotLaunchFightersFromTheRepairQueue()
    {
        var world = new WorldEngine(Scenario).Create();
        var state = world.Security!;
        var aviation = new CarrierAviation(Scenario, Scenario.Security!);
        var fleets = state.Defense.Where(f => f.Composition?.CarrierAirGroups?.Any(g => g.Fighters > 0) == true)
            .Take(2).ToArray();
        Assert.Equal(2, fleets.Length);
        foreach (var force in fleets)
        {
            var total = EquipmentRoster.DetailedAt(Scenario.Security!, force.CountryId, world.Date, force)
                .Where(e => e.Category == EquipmentCategory.Aircraft).Sum(e => e.Count ?? 0);
            var grounded = force with
            {
                FieldInventory = [new(EquipmentCategory.Aircraft, world.Date, 0, total, 0, 0, 0, 0, 0, 0)]
            };
            var blocked = aviation.Update(state with { Defense = [grounded] }, world.Date, advance: true);
            var deck = blocked.Defense.Single().Composition!.CarrierAirGroups!.Value;
            Assert.NotEmpty(deck);
            Assert.All(deck, group =>
            {
                Assert.Equal(0, group.Fighters);
                Assert.Null(group.Flight);
            });
            var repaired = blocked.Defense.Single() with { FieldInventory = null };
            var restored = aviation.Update(blocked with { Defense = [repaired] }, world.Date);
            Assert.Contains(restored.Defense.Single().Composition!.CarrierAirGroups!.Value, g => g.Fighters > 0);
        }
    }

    [Fact]
    public void NavalCalibrationRetiredDeckAircraftAreNotReplacedByLandFighters()
    {
        var world = new WorldEngine(Scenario).Create();
        var state = world.Security!;
        var force = state.Defense.Single(d => d.CountryId == "THA");
        Assert.Equal(1, Assert.Single(force.Composition!.CarrierAirGroups!.Value).Fighters);
        var later = new CarrierAviation(Scenario, Scenario.Security!).Update(state with { Defense = [force with { Readiness = 0 }] },
            new DateOnly(2006, 1, 1));
        Assert.Equal(0, Assert.Single(later.Defense.Single().Composition!.CarrierAirGroups!.Value).Fighters);
    }
}
