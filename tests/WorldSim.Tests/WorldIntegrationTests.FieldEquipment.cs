using System.Collections.Immutable;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    private static readonly DateOnly FieldDate = new(2000, 1, 10);

    private static FieldReport Kit(List<FieldLot> lots, double terrain = 0, FieldForce? prior = null) =>
        FieldOperations.Combine(lots, [], new(terrain, terrain, terrain, 0, 0, 0, 0, 0),
            prior, 2000, 1, .1, 1, .5, 1, .5, .6, .7, .8, 0, 0, 0);

    [Fact]
    public void FieldLotHistoryKeepsTheFirstMatchingCountryUnitGradeAndPurchase()
    {
        var order = Guid.Parse("33099416-5ab9-4ebe-9ccf-f8cb2820c4da");
        var tank = new FieldLot("A", "local", "MainBattleTanks", 60, 10, 4, 1, 3, 1, 0, 0, order);
        var report = Kit([tank with { Country = "B" }, tank with { Formation = "other" },
            tank with { Order = null }, tank with { Grade = 62 }, tank, tank with { Ready = 1 }]);
        var index = new FieldOperations.PriorLots(report);
        var start = index.First("A", "local");
        Assert.Same(tank, index.Find(start, tank.Role, 60, order));
        Assert.Null(index.Find(start, "Trucks", 60, order));
        Assert.Null(index.Find(index.First("C", "local"), tank.Role, 60, order));
    }

    [Fact]
    public void LocalEquipmentRetainsFleetComparisonsAndCombinesReadyTransportModels()
    {
        var truck = new FieldLot("A", "unit", "Trucks", 45, 50, 0, 0, 1, .5, 0, 0);
        var tank = truck with { Role = "MainBattleTanks", Ready = 8 };
        var light = truck with { Role = "LightTransport", Ready = 6 };
        var heavy = light with { Role = "HeavyTransport", Ready = 2, Power = 1 };
        var fleet = new EquipmentComparison(EquipmentCategory.SurfaceShips, 3, 5, -.2);
        var basic = new BattleCalculation(0, 0, 0, 0, 0, 0, 1, 0,
            Equipment: [fleet, new(EquipmentCategory.Tanks, 100, 55, .4)]);
        var left = SuppliedLine() with { Report = Kit([heavy, truck, tank, light, tank with { Ready = 0, Transit = 80 }]) };
        var right = SuppliedLine() with { Report = Kit([heavy with { Country = "B" }]) };
        Assert.Collection(FieldOperations.LocalComparison(left, right, basic),
            first => Assert.Same(fleet, first),
            armour =>
            {
                Assert.Equal(EquipmentType.MainBattleTanks, armour.Type);
                Assert.Equal(8d, armour.UnitsA);
                Assert.Equal(0d, armour.UnitsB);
                Assert.Equal(4, armour.SideA);
            },
            transport =>
            {
                Assert.Equal(EquipmentType.TransportAircraft, transport.Type);
                Assert.Equal(8d, transport.UnitsA);
                Assert.Equal(2d, transport.UnitsB);
                Assert.Equal(5, transport.SideA);
                Assert.Equal(2, transport.SideB);
            });
    }

    [Theory]
    [InlineData(2)]
    [InlineData(33)]
    [InlineData(301)]
    public void SplittingEquipmentAcrossUnitsKeepsWorkshopLossesSeparateByOrder(int units)
    {
        var field = new FieldOperations(Scenario, Scenario.Security!.FormationNetwork!);
        var order = Guid.Parse("33099416-5ab9-4ebe-9ccf-f8cb2820c4da");
        var tank = new FieldLot("A", "base", "MainBattleTanks", 60, 30000, 0, 0, 3, 1, 0, 0);
        var purchase = tank with { Order = order };
        var report = Kit([purchase, tank]);
        var side = SuppliedLine() with { Report = report };
        var line = new FieldFront(FieldDate, "Advance", 0, 30, 0, 1, 1, 1, side, SuppliedLine(),
            [new(.4, .4, 0, 0) { Hours = 18, EngagedA = side.Engaged, EngagedB = side.Engaged, Intensity = 1 }], 0, 0, 0);
        var expected = field.CloseField(line, ConflictSide.A, "north").Report!.Incidents;
        Assert.Collection(expected, first => Assert.Equal(order, first.Order), second => Assert.Null(second.Order));
        var split = Enumerable.Range(0, units).SelectMany(i =>
        {
            var ready = tank.Ready / units + (i < tank.Ready % units ? 1 : 0);
            var id = i.ToString(System.Globalization.CultureInfo.InvariantCulture);
            return new[] { purchase with { Formation = id, Ready = ready }, tank with { Formation = id, Ready = ready } };
        }).ToImmutableArray();
        var divided = line with { Left = side with { Report = report with { Lots = split } } };
        Assert.Equal(expected.AsEnumerable(), field.CloseField(divided, ConflictSide.A, "north").Report!.Incidents);
    }

    [Fact]
    public void GroundReadinessWeightsOnlyTheSoldiersCommittedToThisBattle()
    {
        var battle = new BattleState("front", "R", "X", FieldDate, 0, 0, 0, 0, [0]);
        var member = new BattleParticipation("A", ConflictSide.A, .5, 80, 80, DeployedPersonnel: 1000);
        var main = new ArmyFormation("A", "R", MilitaryBranch.Land, 900, Mission: new("front", "R", false))
        { ServiceType = "Professional", Experience = .8 };
        var reserve = main with
        {
            Id = "Z",
            Personnel = 300,
            HomeRegionId = "H",
            Experience = .2,
            Establishment = 600,
            ServiceType = "Reserve",
            SuppressedUntil = FieldDate
        };
        var guard = reserve with { Id = "guard", Mission = null, Personnel = 5000 };
        var pilots = guard with { Id = "pilots", Branch = MilitaryBranch.Air };
        FieldOperations.GroundStrength Review(ArmyFormation[] here)
        {
            var force = new DefenseState("A", 12000, 0, 10, 85,
                Composition: new([], [], 0, "", EvidenceStatus.Unknown, Formations: [.. here]));
            List<UnitArrival> units = [];
            var strength = FieldOperations.Issue(force, battle, member, [], here, default, FieldDate, null, [], units, 1, 1);
            Assert.Equal(1000, units.Sum(u => u.Present));
            Assert.Equal(100, units.Single(u => u.Formation == "Z").Present);
            return strength;
        }
        var result = Review([reserve, main, pilots, guard]);
        Assert.Equal(.74, result.Experience, 9);
        Assert.Equal(.944, result.Staffing, 9);
        Assert.Equal(.978, result.Quality, 9);
        Assert.Equal(100, result.Suppressed);
        Assert.Equal(100, result.Away);
        Assert.Equal(result, Review([main with { Personnel = 450 }, main with { Id = "B", Personnel = 450 }, reserve]));
    }

    [Fact]
    public void LocalAircraftShareOnlyAvailableCrewsAndPurchasesKeepTheirOwnWing()
    {
        var battle = new BattleState("front", "R", "X", FieldDate, 0, 0, 0, 0, [0]);
        var member = new BattleParticipation("A", ConflictSide.A, 1, 80, 80, DeployedPersonnel: 1000);
        var purchase = new EquipmentPurchase(Guid.Parse("6d026f8e-bf64-4939-94d7-711ab9d38263"),
            EquipmentType.Fighters, 30, 75, "R", CrewSource.Unallocated, 6, 20, FieldDate.AddMonths(-1),
            ProcurementStatus.Delivered, FieldDate.AddDays(-1));
        var active = new ArmyFormation("active", "R", MilitaryBranch.Air, 18);
        var idle = active with { Id = "resting", Personnel = 5000, RestUntil = FieldDate.AddDays(1) };
        var hired = active with { Id = "purchase", Personnel = 60, EquipmentPurchaseId = purchase.Id };
        EquipmentInventoryEntry[] equipment =
        [
            new(EquipmentCategory.Aircraft, 100, 80, Groups: [new(EquipmentType.Fighters, 100, 80)]),
            new(EquipmentCategory.Aircraft, 30, 60, Groups: [new(EquipmentType.Bombers, 30, 60)])
        ];
        List<FieldLot> Issue(double access, params ArmyFormation[] crews)
        {
            var force = new DefenseState("A", 12000, 0, 10, 85,
                Composition: new([], [], 0, "", EvidenceStatus.Unknown, Formations: [.. crews]),
                EquipmentPurchases: [purchase]);
            List<FieldLot> lots = [];
            FieldOperations.Issue(force, battle, member, equipment, crews, default, FieldDate, null, lots, [], 1, access);
            return lots.FindAll(l => l.Category == EquipmentCategory.Aircraft);
        }

        var lots = Issue(1, idle, active, hired);
        var ordinary = lots.Where(l => l.Order == null).ToArray();
        Assert.All(ordinary, lot => Assert.Equal("active", lot.Formation));
        Assert.Equal(18, ordinary.Sum(lot => lot.Ready * lot.Crew));
        Assert.Equal(130, ordinary.Sum(lot => lot.Assigned));
        var bought = Assert.Single(lots, l => l.Order == purchase.Id);
        Assert.Equal("purchase", bought.Formation);
        Assert.InRange(bought.Ready, 1, 10);
        Assert.Empty(Issue(0, active, hired));
        Assert.Empty(Issue(1, idle, hired with { SuppressedUntil = FieldDate }));
        Assert.All(Issue(1, active, hired with { DispersedUntil = FieldDate }), lot => Assert.Null(lot.Order));
    }

    [Fact]
    public void MarchingColumnsShareOnlyUnreservedEquipmentAndPurchasesKeepTheirCrews()
    {
        const string country = "USA";
        var purchase = new EquipmentPurchase(Guid.Parse("b5b2af71-1b9e-4e8d-92fa-afe4486262e0"),
            EquipmentType.MainBattleTanks, 100, 75, "US-AL", CrewSource.Unallocated, 4, 20, FieldDate.AddMonths(-1),
            ProcurementStatus.Delivered, FieldDate.AddDays(-1));
        var march = new ArmyFormation("column", "US-AL", MilitaryBranch.Land, 1000,
            Movement: new("US-GA", FieldDate.AddDays(2), "move", MarchPurpose.Deployment),
            Mission: new("front", "US-GA", false));
        var hired = march with { Id = "crews", Personnel = 400, EquipmentPurchaseId = purchase.Id };
        var force = new DefenseState(country, 2000, 0, 10, 85,
            Composition: new([], [], 600, "", EvidenceStatus.Unknown, Formations: [march, hired]),
            EquipmentPurchases: [purchase]);
        var day = new MovementDay(Scenario, new([force], []), new Dictionary<string, CountryState>(), FieldDate, null, null)
        {
            Fronts = new[] { march.Mission!.BattleId, "second" }.ToLookup(b => b, _ => (country, ConflictSide.A, 0))
        };
        var allocated = new[] { new BattleParticipation(country, ConflictSide.A, .75, 80, 80) }.ToLookup(_ => "second");
        var inventory = new Dictionary<string, EquipmentInventoryEntry[]>();
        FieldOperations.PlanFreight(Scenario.Security!, allocated, new Dictionary<string, DefenseState> { [country] = force },
            day, inventory);
        var purchased = Assert.Single(inventory[country], row => row.Purchased);
        Assert.Equal(100, Assert.Single(purchased.Groups!).ReadyCount);
        var expected = EquipmentRoster.DetailedAt(Scenario.Security!, country, FieldDate, force)
            .Where(e => e.Category == EquipmentCategory.Tanks).SelectMany(e => e.Groups ?? [])
            .GroupBy(g => (g.Type, g.TechPower)).Select(g => g.Sum(u => u.ReadyCount ?? u.Count) / 4).Sum();
        List<FieldLot> cargo = [];
        day.Freight[("front", country)].Append(country, null, null, cargo);
        Assert.True(expected > 0);
        Assert.Equal(expected, cargo.Where(l => l.Category == EquipmentCategory.Tanks).Sum(l => l.Transit));
        Assert.All(cargo, lot => Assert.Equal("column", lot.Formation));
    }

    [Fact]
    public void FieldFreightKeepsNationalRoundingAndReusesOnlyUnchangedTransitBalances()
    {
        List<(string, int, int, int)> stock = [("MainBattleTanks", 60, 3, 5), ("TowedArtillery", 50, 6, 2)];
        var first = new FieldOperations.FreightPlan(10, stock);
        var second = new FieldOperations.FreightPlan(10, stock);
        first.Include("a", 0, 3);
        second.Include("b", 3, 7);
        first.Include("c", 7, 10);
        List<FieldLot> issued = [];
        first.Append("A", null, null, issued);
        second.Append("A", null, null, issued);
        Assert.Equal(new[] { ("a", 60, 1), ("c", 60, 2), ("c", 50, 1), ("b", 60, 2), ("b", 50, 1) },
            issued.Select(l => (l.Formation, l.Grade, l.Transit)));
        var prior = Kit([issued[0], issued[1] with { Transit = 1 }, issued[2] with { Ready = 1 },
            issued[3] with { Country = "B" }, issued[4] with { Stored = 1 }]);
        foreach (var index in new FieldOperations.PriorLots?[] { null, new(prior) })
        {
            List<FieldLot> next = [];
            second.Append("A", prior, index, next);
            first.Append("A", prior, index, next);
            Assert.Equal(issued.Skip(3).Concat(issued.Take(3)), next);
            Assert.Same(issued[0], next[2]);
            Assert.Equal(1, prior.Lots[1].Transit);
            Assert.Equal(1, prior.Lots[2].Ready);
        }
    }

    [Fact]
    public void CohortsCombineReadyStockAndKeepTheFirstClaimAmongEqualGrades()
    {
        EquipmentInventoryEntry[] inventory =
        [
            new(EquipmentCategory.Tanks, 40, 60, Groups: [new(EquipmentType.MainBattleTanks, 40, 60, 33)]),
            new(EquipmentCategory.Artillery, 30, 60, Groups: [new(EquipmentType.TowedArtillery, 30, 60)]),
            new(EquipmentCategory.Tanks, 12, 80, Groups: [new(EquipmentType.LightTanks, 12, 80)]),
            new(EquipmentCategory.Tanks, 10, 60, Groups: [new(EquipmentType.MainBattleTanks, 10, 60, 9)]),
            new(EquipmentCategory.Tanks, 50, 60, Groups: [new(EquipmentType.MainBattleTanks, 50, 60)], Purchased: true)
        ];
        var stock = new FieldOperations.NationalEquipment(new("A", 5000, 0, 10, 85), inventory, FieldDate, null);
        Assert.Equal(["LightTanks", "MainBattleTanks", "TowedArtillery"], stock.Cohorts.Select(c => c.Role));
        Assert.Equal([12, 42, 30], stock.Cohorts.Select(c => c.Ready));
    }

    [Fact]
    public void EquipmentCohortsShareOnlyTheOpeningInventoryAcrossFronts()
    {
        ArmyFormation[] roster =
        [
            new("U", "H", MilitaryBranch.Land, 350, new("R", FieldDate, "orders", MarchPurpose.Deployment)),
            new("V", "H", MilitaryBranch.Land, 150, Mobility: GroundMobility.Mechanized)
        ];
        var force = new DefenseState("A", 10000, 0, 10, 85,
            Composition: new([], [], 0, "", EvidenceStatus.Unknown, Formations: [.. roster]));
        var day = new MovementDay(Scenario, new([force], []), new Dictionary<string, CountryState>(), FieldDate, null, null);
        EquipmentInventoryEntry[] equipment =
        [
            new(EquipmentCategory.Tanks, 100, 60, Groups: [new(EquipmentType.MainBattleTanks, 100, 60, 90)]),
            new(EquipmentCategory.Artillery, 80, 60, Groups: [new(EquipmentType.RocketArtillery, 80, 60)]),
            new(EquipmentCategory.Tanks, 20, 60, Groups: [new(EquipmentType.MainBattleTanks, 20, 60)])
        ];
        var prior = Kit([]);
        void Check(string battleId, int slot, double share, DateOnly on)
        {
            var battle = new BattleState(battleId, "R", "X", FieldDate, 0, 0, 0, 0, [0]);
            var member = new BattleParticipation("A", ConflictSide.A, share, 80, 80, DeployedPersonnel: 400);
            ArmyFormation[] here = [roster[slot] with { Movement = null, Mission = new(battleId, "R", false) }];
            List<FieldLot> separate = [], shared = [];
            List<UnitArrival> expected = [], actual = [];
            FieldOperations.Issue(force, battle, member, equipment, here, default, on, prior, separate, expected, 1, 1, roster);
            FieldOperations.Issue(force, battle, member, equipment, here, default, on, prior, shared, actual, 1, 1,
                day: day, priorLots: new(prior));
            Assert.Equal(separate, shared);
            Assert.Equal(expected, actual);
            Assert.Equal(slot == 0 ? 350 : 0, Assert.Single(actual).Arrived);
            prior = Kit(shared);
        }

        Check("west", 0, .35, FieldDate);
        Check("east", 1, .5, FieldDate);
        equipment = [equipment[1]];
        Check("south", 0, .15, FieldDate);
        force = force with { Readiness = 25 };
        Check("south", 0, .15, FieldDate);
        Check("south", 0, .15, FieldDate.AddYears(2));
    }

    [Fact]
    public void FieldIssueKeepsUndeliveredArmourOutOfCombatAndCrewLosses()
    {
        var force = new DefenseState("A", 10000, 0, 10, 85);
        var battle = new BattleState("B", "R", "X", FieldDate, 0, 0, 0, 0, [0]);
        var member = new BattleParticipation("A", ConflictSide.A, .2, 80, 80, DeployedPersonnel: 2000);
        var lift = new OverseasLift("airport", "H", 100, 2000, 0)
        { LandingBattle = "B", Freight = new("H", "R", 0, 3) };
        List<FieldLot> Issue(OverseasLift flight, FieldReport? prior)
        {
            var lots = new List<FieldLot>();
            FieldOperations.Issue(force, battle, member, [new(EquipmentCategory.Tanks, 100, 60,
                Groups: [new(EquipmentType.MainBattleTanks, 100, 60)])],
                [new("U", "H", MilitaryBranch.Land, 2000, Mission: new("B", "R", false, flight))],
                default, FieldDate, prior, lots, [], 1, 1);
            return lots;
        }
        var held = Issue(lift, null);
        var tank = Assert.Single(held, t => t.Type == EquipmentType.MainBattleTanks);
        Assert.Equal(20, tank.Transit);
        Assert.All(held, t => Assert.Equal(0, t.Ready));
        var unchanged = Issue(lift, Kit(held));
        Assert.Same(tank, Assert.Single(unchanged, t => t.Type == EquipmentType.MainBattleTanks));
        var outdated = tank with { Arrived = 1, Unserviceable = 2, Stored = 3, Crew = tank.Crew + 1 };
        var corrected = Issue(lift, Kit([outdated]));
        Assert.Equal(tank, Assert.Single(corrected, t => t.Type == EquipmentType.MainBattleTanks));
        var delivered = Issue(lift with { Freight = null, CargoLossShare = .25 }, Kit(held));
        var landing = Assert.Single(delivered, t => t.Type == EquipmentType.MainBattleTanks);
        Assert.Equal(15, landing.Assigned);
        Assert.InRange(landing.Ready, 1, 15);
        Assert.True(landing.Arrived > 0);
        Assert.True(delivered.Sum(l => l.Ready * l.Crew) <= 2000);
        Assert.Equal(0, Kit(held).Armour);
    }

    [Fact]
    public void FieldMechanisationDependsOnTheMissionAndIndependentMagazines()
    {
        var lot = new FieldLot("A", "B", "MainBattleTanks", 60, 35, 0, 3, 4, .75, 4, .5);
        var open = Kit([lot]);
        var town = Kit([lot], .9);
        var rocket = Kit([lot with { Role = "RocketArtillery" }]);
        var apc = Kit([lot with { Role = "ArmoredPersonnelCarriers" }]);
        Assert.True(open.Armour > town.Armour);
        Assert.True(open.Mobility > town.Mobility);
        Assert.True(open.Armour > apc.Armour);
        Assert.True(open.Protection < apc.Protection);
        Assert.True(rocket.Firepower > open.Firepower);
        Assert.True(rocket.Ammunition[3].Balance < open.Ammunition[3].Balance);
        Assert.True(rocket.Ammunition[1].Balance > open.Ammunition[1].Balance);
    }

    [Fact]
    public void FieldWorkshopPreservesCohortAndDoesNotReleaseCapturesImmediately()
    {
        var row = new FieldInventory(EquipmentCategory.Tanks, FieldDate, 0, 0, 0, 0, 0, 0, 0, 0);
        var hit = new FieldIncident("A", "LightTanks", 40, null, 2, 1, 3, 2, 1, 1, 2, "B");
        var damaged = FieldOperations.SettleLand(row, FieldDate, [hit], [], 1, 1, 100);
        Assert.Equal(6, damaged.InRepair);
        Assert.Equal(3, damaged.Destroyed + damaged.Abandoned);
        Assert.Equal(0, damaged.Replaced);
        EquipmentInventoryEntry[] entries = [new(EquipmentCategory.Tanks, 40, 50, Groups:
            [new(EquipmentType.MainBattleTanks, 30, 50), new(EquipmentType.LightTanks, 10, 40)])];
        damaged.Apply(entries);
        Assert.Equal(30, entries[0].Groups![0].ReadyCount ?? 30);
        Assert.Equal(1, entries[0].Groups![1].ReadyCount);
        var captured = FieldOperations.SettleLand(row, FieldDate, [], [hit], 1, 1, 0);
        Assert.Equal(0, captured.Workshops!.Value[0].Captured);
        for (int i = 1; i <= 160; i++)
        {
            captured = FieldOperations.SettleLand(captured, FieldDate.AddDays(i), [], [], 1, 1, 0);
            damaged = FieldOperations.SettleLand(damaged, FieldDate.AddDays(i), [], [], 1, 1, 1);
        }
        Assert.Equal(0, damaged.InRepair);
        Assert.Equal(6, damaged.Repaired);
        Assert.Equal(3, damaged.Replaced);
        Assert.Equal(1, captured.Workshops!.Value[0].Captured);
    }

    [Fact]
    public void FieldReinforcementDependsOnThreatSupplyAndMandate()
    {
        var own = SuppliedLine() with { Committed = 10000, Engaged = 8000, Routes = 1, Delivery = .8 };
        var calm = ReliefPlanning.Pressure(own, 3000, 0, 0);
        var critical = ReliefPlanning.Pressure(own, 20000, .2, .8);
        Assert.True(critical > calm);
        var request = new FormationFront("battle", "region", "A", .1, false, true, own, true,
            Contact: 20000, Retreat: .2, Urgency: critical);
        Assert.True(ReliefPlanning.Dispatch(request, 60, 10000));
        Assert.False(ReliefPlanning.Dispatch(request with { Urgency = calm }, 60, 10000));
        Assert.False(ReliefPlanning.Dispatch(request with { Condition = own with { Routes = 0 } }, 60, 10000));
        var ally = request with { CountryId = "B", Principal = false };
        var forces = new Dictionary<string, DefenseState> { ["B"] = new("B", 30000, 0, 15, 60) };
        var response = ReliefPlanning.Request([new[] { request, ally }], forces, new([], []), FieldDate);
        Assert.Equal(0, Assert.Single(response["A"]).AidRequested);
        Assert.InRange(Assert.Single(response["B"]).AidRequested, 1, 1050);
        var paused = ReliefPlanning.Request([new[] { request with { Reinforce = false }, ally with { Reinforce = false } }],
            forces, new([], []), FieldDate);
        Assert.All(paused.Values, rows => Assert.Equal(0, Assert.Single(rows).AidRequested));
    }

    [Fact]
    public void ADisarmedMemberCanRequestReliefButCannotSupplyIt()
    {
        var lead = new FormationFront("battle", "region", "A", .1, false, true,
            SuppliedLine() with { Committed = 0, Engaged = 0, Routes = 1 }, true, Contact: 20000);
        var ally = lead with { CountryId = "B", Principal = false };
        var observer = ally with { CountryId = "C" };
        var forces = new Dictionary<string, DefenseState>
        {
            ["A"] = new("A", 0, 0, 0, 0),
            ["B"] = new("B", 30000, 0, 15, 60),
            ["C"] = new("C", 0, 0, 0, 0)
        };
        var roster = new[] { lead, observer, ally };
        var plans = ReliefPlanning.Request([roster], forces, new([], []), FieldDate);
        Assert.True(Assert.Single(plans["A"]).Principal);
        Assert.True(Assert.Single(plans["B"]).AidRequested > 0);
        Assert.False(plans.ContainsKey("C"));
        Assert.Equal(observer, roster[1]);
        forces["C"] = forces["C"] with { ActivePersonnel = 5000 };
        plans = ReliefPlanning.Request([roster], forces, new([], []), FieldDate);
        Assert.True(Assert.Single(plans["C"]).AidRequested > 0);
    }

    [Fact]
    public void ReliefOnlyCountsReinforcementsThatCanArriveWithinThePlanningWeek()
    {
        var forces = new Dictionary<string, DefenseState> { ["B"] = new("B", 30000, 0, 15, 60) };
        int Request(int days)
        {
            var report = Kit([]) with { Units = [new("A", "en route", 0, 30000, 0, "land", days, 0)] };
            var lead = new FormationFront("battle", "region", "A", .1, false, true,
                SuppliedLine() with { Report = report }, true, Contact: 20000, Retreat: .2);
            var ally = lead with { CountryId = "B", Principal = false };
            var plans = ReliefPlanning.Request([new[] { lead, ally }], forces, new([], []), FieldDate);
            return Assert.Single(plans["B"]).AidRequested;
        }

        Assert.True(Request(0) > 0);
        Assert.Equal(0, Request(1));
        Assert.Equal(0, Request(7));
        Assert.Equal(Request(0), Request(8));
    }

    [Fact]
    public void ReliefPreservesFirstFlankOrderAndSharesOnlyWithinTheSameBattleAndSide()
    {
        var lead = new FormationFront("first", "region", "A", .1, false, true, SuppliedLine(), true,
            Contact: 20000, Retreat: .2);
        var enemy = lead with { CountryId = "C", Flank = ConflictSide.B, Principal = false };
        var ally = lead with { CountryId = "B", Principal = false };
        var later = ally with { BattleId = "second" };
        var forces = new Dictionary<string, DefenseState>
        {
            ["B"] = new("B", 30000, 0, 15, 60),
            ["C"] = new("C", 30000, 0, 15, 60)
        };

        var plans = ReliefPlanning.Request([new[] { lead, enemy }, ArraySegment<FormationFront>.Empty, new[] { later, ally }],
            forces, new([], []), FieldDate);

        Assert.Equal(["A", "B", "C"], plans.Keys.ToArray());
        Assert.Equal(["first", "second"], plans["B"].Select(f => f.BattleId).ToArray());
        Assert.True(plans["B"][0].AidRequested > 0);
        Assert.Equal(0, plans["B"][1].AidRequested);
        Assert.Equal(0, Assert.Single(plans["C"]).AidRequested);
    }
}
