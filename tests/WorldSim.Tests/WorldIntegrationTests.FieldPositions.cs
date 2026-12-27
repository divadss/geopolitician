using System.Collections.Immutable;
using System.Text.Json;
using WorldSim.Application;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    private static void CheckPositions(FieldFront front, ConflictSide side)
    {
        var force = front.Side(side);
        var report = Assert.IsType<FieldReport>(force.Report);
        var sectors = new int[front.Sectors.Length];
        var support = 0;
        var forming = 0;
        var reserve = 0;
        void Count(FieldPosition position)
        {
            Assert.InRange(position.Point.Along, 0, 1);
            Assert.InRange(position.Point.Depth, 0, 1);
            Assert.InRange(position.Strain, 0, 1);
            Assert.InRange(position.First, 0, sectors.Length - 1);
            if (position.Forward > 0)
            {
                var centre = (int)(position.Point.Along * sectors.Length);
                Assert.InRange(centre, position.First, position.First + position.Strength.Length - 1);
                Assert.True(position.Strength[centre - position.First] > 0);
            }
            Assert.True(position.Support >= 0 && position.Forming >= 0 && position.Reserve >= 0);
            support += position.Support;
            forming += position.Forming;
            reserve += position.Reserve;
            for (var i = 0; i < position.Strength.Length; i++)
            {
                Assert.True(position.Strength[i] >= 0);
                sectors[position.First + i] += position.Strength[i];
            }
        }
        foreach (var unit in report.Units)
        {
            if (unit.Present == 0)
            {
                Assert.Null(unit.Position);
                continue;
            }
            var position = Assert.IsType<FieldPosition>(unit.Position);
            Assert.Equal(unit.Present, position.Present);
            Count(position);
        }
        if (report.Unassigned is { } aggregate) Count(aggregate);
        Assert.Equal(force.SupportPersonnel, support);
        Assert.Equal(report.ReservePersonnel, reserve);
        Assert.Equal((int)(.32 * report.Units.Sum(u => u.Integrating)), forming);
        Assert.Equal(force.Committed, support + forming + reserve + sectors.Sum());
        Assert.Equal(force.Engaged, sectors.Sum());
        Assert.Equal(front.Sectors.Select(s => side == ConflictSide.A ? s.EngagedA : s.EngagedB), sectors);
    }

    [Fact]
    public void FieldPositionsConserveTheWorldRosterAcrossReinforcementsAndSerialization()
    {
        var world = February.Value;
        var fronts = world.Security!.Disputes.SelectMany(d => d.Battles).Where(b => b.Line?.On == world.Date)
            .Select(b => b.Line!).ToArray();
        Assert.NotEmpty(fronts);
        foreach (var front in fronts)
        {
            var restored = JsonSerializer.Deserialize<FieldFront>(JsonSerializer.Serialize(front))!;
            CheckPositions(restored, ConflictSide.A);
            CheckPositions(restored, ConflictSide.B);
        }
    }

    [Theory]
    [InlineData(ConflictSide.A, "first", "second")]
    [InlineData(ConflictSide.B, "third", "fourth")]
    public void FieldPositionsSeparateArrivalsSupportAndUnlistedForces(ConflictSide flank, string first, string second)
    {
        var side = SuppliedLine() with
        {
            SupportPersonnel = 800,
            Report = Kit([]) with
            {
                Units =
                [
                    new(first, "local", 2510, 0, 0, "land", 0, 0),
                    new(second, "local", 1000, 0, 1000, "port", 0, 1000),
                    new(first, "at sea", 0, 700, 0, "port", 3, 0)
                ],
                ReservePersonnel = 380
            }
        };
        int[] counts = [0, 400, 1800, 300, 0];
        ImmutableArray<ContactSector> sectors = [.. counts
            .Select(n => new ContactSector(.31, .48, 0, 0) { EngagedA = n, EngagedB = n, Hours = n > 0 ? 8 : 0 })];
        var deployed = FieldOperations.Deploy(side, flank, sectors, null, FieldDate, 2);
        var line = new FieldFront(FieldDate, "Advance", 0, 70, .2, 1, .2, .8, deployed, deployed, sectors, 0, 0, 0);
        CheckPositions(line, flank);
        Assert.Equal(490, deployed.Report!.Unassigned!.Present);
        var empty = FieldOperations.Deploy(SuppliedLine() with { Report = Kit([]) }, flank, sectors, null, FieldDate, 2);
        Assert.Empty(empty.Report!.Units);
        Assert.Equal(4000, empty.Report.Unassigned!.Present);
        Assert.Equal(320, deployed.Report.Units[1].Position!.Forming);
        Assert.All(deployed.Report.Units.Take(2), u => Assert.Null(u.Position!.Previous));
        Assert.Null(deployed.Report.Units[2].Position);
        Assert.All(deployed.Report.Units.Take(2), u => Assert.True(flank == ConflictSide.A
            ? u.Position!.Point.Depth <= .31 : u.Position!.Point.Depth >= .52));
        var old = JsonSerializer.Deserialize<UnitArrival>("""{"Country":"X","Formation":"U","Present":15,"Mode":"land"}""");
        Assert.Null(old!.Position);
    }

    [Fact]
    public void FieldPositionsReuseOneReferenceForSplitReportsAndStayInAnOccupiedSector()
    {
        var report = Kit([new("A", "line", "Trucks", 50, 2, 0, 0, 1, 1, 0, 0)]) with
        {
            Units =
            [
                new("A", "reserve", 500, 0, 0, "land", 0, 0) { Readiness = .4 },
                new("A", "line", 150, 0, 0, "land", 0, 0) { Readiness = .9 },
                new("A", "line", 0, 50, 0, "land", 1, 0),
                new("A", "line", 50, 0, 0, "land", 0, 0) { Readiness = .5 }
            ],
            ReservePersonnel = 500
        };
        var force = SuppliedLine() with { Committed = 700, Engaged = 200, Report = report };
        var edge = new ContactSector(.31, .48, 0, 0) { EngagedA = 100, EngagedB = 100, Hours = 8 };
        ImmutableArray<ContactSector> sectors = [edge, new(0, 1, 0, 0), edge];
        var left = FieldOperations.Deploy(force, ConflictSide.A, sectors, null, FieldDate, 2);
        var first = new FieldFront(FieldDate, "Holding", 0, 30, .1, 1, .2, .8, left, force, sectors, 0, 0, 0);
        CheckPositions(first, ConflictSide.A);
        var next = FieldOperations.Deploy(force, ConflictSide.A, sectors, first, FieldDate.AddDays(1), 2);
        Assert.Equal(3, next.Report!.Units.Length);
        Assert.Equal(50, next.Report.Units.Sum(u => u.Incoming));
        var view = DeployedSide.From("side", next);
        Assert.Equal(2, view.Units.Count);
        var u = Assert.Single(view.Units, u => u.Formation == "line");
        Assert.Equal(2, u.Equipment!["Trucks"]);
        Assert.Equal(.8, u.Readiness!.Value, 6);
        Assert.Equal(200, u.Position.Forward);
        Assert.Equal(0, u.Position.Strength[1]);
        Assert.Equal(u.Position.Point, u.Position.Previous);
        Assert.Equal(2, next.Report.LastUnitNumber);
    }

    [Theory]
    [InlineData(ConflictSide.A)]
    [InlineData(ConflictSide.B)]
    public void FieldPositionsConserveEvenSparseRotatingPatrols(ConflictSide flank)
    {
        var random = new Random(91);
        FieldFront? last = null;
        for (var day = 0; day < 120; day++)
        {
            // Exercise both the typical few lanes and very wide saved fronts.
            var count = day % 13 == 0 ? 96 : random.Next(3, 25);
            var focus = random.Next(count);
            var units = Enumerable.Range(1, random.Next(2, 15)).Select(i =>
            {
                var n = random.Next(1, 60);
                return new UnitArrival("Y", $"unit-{i}", n, 0, 0, "land", 0, random.Next(n));
            }).ToImmutableArray();
            var total = units.Sum(u => u.Present);
            var forming = (int)(.32 * units.Sum(u => u.Integrating));
            var support = random.Next(total - forming);
            var active = random.Next(Math.Min(count, total - forming - support) + 1);
            var report = Kit([]) with { Units = units, ReservePersonnel = total - support - forming - active };
            var force = SuppliedLine() with
            {
                Committed = total,
                Engaged = active,
                SupportPersonnel = support,
                Rotated = active / 3,
                Report = report
            };
            var people = FieldOperations.Distribute(active, count, focus, 1, .6);
            var sectors = people.Select(n => new ContactSector(.5, .47, 0, 0)
            { EngagedA = n, EngagedB = n, Hours = n > 0 ? 11 : 0 }).ToImmutableArray();
            var date = FieldDate.AddDays(day);
            var deployed = FieldOperations.Deploy(force, flank, sectors, last, date, focus);
            last = new FieldFront(date, "Holding", 0, 50, .1, 1, .2, .8, deployed, deployed, sectors, 0, 0, 0);
            CheckPositions(last, flank);
            var member = new BattleParticipation("Y", flank, 1, 70, 70, DeployedPersonnel: total);
            var posted = Enumerable.Repeat(-1, count).ToArray();
            Assert.Equal(active, FieldOperations.Posted(last, member, posted));
            Assert.Equal(people, posted);
            Assert.Null(FieldOperations.Posted(last, member with { DeployedPersonnel = total + 1 }, posted));
            Assert.Null(FieldOperations.Posted(last, member with { CountryId = "absent" }, posted));
            Assert.True(ConflictRecoveryCalendar.Exposure(last, member) >= 0);
            var numbers = deployed.Report!.Units.Select(u => u.Position!.Number).ToArray();
            Assert.Distinct(numbers);
        }
    }

    [Fact]
    public void FieldPositionsRotateWithinBudgetKeepOrderAndForgetStaleMovement()
    {
        var side = SuppliedLine() with
        {
            Committed = 4000,
            Engaged = 2000,
            Report = Kit([]) with
            {
                Units = [new("X", "first", 2000, 0, 0, "land", 0, 0), new("X", "next", 2000, 0, 0, "land", 0, 0)],
                ReservePersonnel = 2000
            }
        };
        var lane = new ContactSector(.5, .45, .2, 0) { EngagedA = 1000, EngagedB = 1000, Hours = 16 };
        ImmutableArray<ContactSector> sectors = [lane, lane];
        FieldFront Advance(DateOnly day, FieldFront? last, int budget, bool split = false)
        {
            var lanes = split ? FieldOperations.Subdivide(sectors) : sectors;
            var assigned = FieldOperations.Deploy(side with { Rotated = budget }, ConflictSide.A, lanes, last, day, 0);
            return new(day, "Holding", 0, 100, .1, 1, .2, .8, assigned, side, lanes, 0, 0, 0);
        }
        var opening = Advance(FieldDate, null, 0);
        var second = Advance(FieldDate.AddDays(1), opening, 0, true);
        var first = opening.Left.Report!.Units[0].Position!;
        var same = second.Left.Report!.Units[0].Position!;
        Assert.Equal(first.Point, same.Point);
        Assert.Equal(first.Point, same.Previous);
        Assert.Equal(4, same.Strength.Length);
        Assert.True(same.Strain > first.Strain);
        var rested = Advance(FieldDate.AddDays(2), second, 150, true);
        CheckPositions(rested, ConflictSide.A);
        Assert.Equal(1850, rested.Left.Report!.Units[0].Position!.Forward);
        Assert.Equal(150, rested.Left.Report.Units[1].Position!.Forward);
        Assert.Equal(2000, Advance(FieldDate.AddDays(2), second, 0).Left.Report!.Units[0].Position!.Forward);
        Assert.All(Advance(FieldDate.AddDays(4), rested, 150).Left.Report!.Units, u => Assert.Null(u.Position!.Previous));
    }

    [Theory]
    [InlineData(0, 0, .8)]
    [InlineData(5, 0, .784)]
    [InlineData(50, .1, .64)]
    [InlineData(20, .5, .64)]
    [InlineData(100, 1, .48)]
    public void FieldReadinessUsesArmyPercentagesAndFieldFractions(double fatigue, double strain, double expected)
    {
        Assert.Equal(expected, FieldOperations.UnitReadiness(80, 1, fatigue, strain), 6);
        Assert.True(FieldOperations.UnitReadiness(80, .5, fatigue, strain) < expected);
    }

    [Fact]
    public void FieldPositionsRestDuringQuietWatchesAndReinforcementsDoNotInheritAllStrain()
    {
        FieldFront Day(FieldFront? previous, int present, int arrived, int forward, int hours)
        {
            var on = previous?.On.AddDays(1) ?? FieldDate;
            var side = SuppliedLine() with
            {
                Committed = present,
                Engaged = forward,
                Delivery = 1,
                Report = Kit([]) with
                {
                    Units = [new("X", "group", present, 0, arrived, "land", 0, 0)],
                    ReservePersonnel = present - forward
                }
            };
            ImmutableArray<ContactSector> lanes = [new(.4, .4, 0, 0) { EngagedA = forward, Hours = hours }];
            var deployed = FieldOperations.Deploy(side, ConflictSide.A, lanes, previous, on, 0);
            return new(on, "Holding", 0, 40, .1, 1, .2, .8, deployed, side, lanes, 0, 0, 0);
        }
        static double Strain(FieldFront f) => f.Left.Report!.Units[0].Position!.Strain;
        var tired = Day(null, 1000, 0, 1000, 16);
        Assert.Equal(.08, Strain(tired), 6);
        Assert.Equal(.054, Strain(Day(tired, 1000, 0, 1000, 0)), 6);
        Assert.Equal(.028, Strain(Day(tired, 1000, 0, 0, 0)), 6);
        Assert.Equal(.014, Strain(Day(tired, 2000, 1000, 2000, 0)), 6);
        Assert.Equal(0, Strain(Day(tired, 1000, 1000, 1000, 0)));
    }

    [Fact]
    public void FieldPositionsLocalizeDirectLossesAndPocketsToTheExposedPartner()
    {
        var force = SuppliedLine() with
        {
            Engaged = 4000,
            Report = Kit([]) with
            {
                Units = [new("X", "one", 2000, 0, 0, "land", 0, 0), new("Y", "one", 2000, 0, 0, "land", 0, 0)]
            }
        };
        var lane = new ContactSector(.4, .55, 0, 0) { EngagedA = 2000, EngagedB = 2000 };
        var clash = lane with { Hours = 12, Intensity = .8, PocketA = 14 };
        FieldFront At(ImmutableArray<ContactSector> sectors)
        {
            var own = FieldOperations.Deploy(force, ConflictSide.A, sectors, null, FieldDate, 0);
            return new(FieldDate, "Holding", 0, 100, .1, 1, .2, .8, own, SuppliedLine(), sectors, 0, 0, 0);
        }
        var first = At([clash, lane]);
        var second = At([lane, clash]);
        var x = new BattleParticipation("X", ConflictSide.A, .5, 65, 50, DeployedPersonnel: 2000);
        var y = x with { CountryId = "Y" };
        Assert.True(ConflictRecoveryCalendar.Exposure(first, x) > 0);
        Assert.Equal(0, ConflictRecoveryCalendar.Exposure(first, y));
        Assert.Equal(0, ConflictRecoveryCalendar.Exposure(second, x));
        Assert.True(ConflictRecoveryCalendar.Exposure(second, y) > 0);
        Assert.True(ConflictRecoveryCalendar.Surrendered(first, x) > 0);
        Assert.Equal(0, ConflictRecoveryCalendar.Surrendered(first, y));
        var shelled = first with { Right = first.Right with { Guns = 100 } };
        Assert.True(ConflictRecoveryCalendar.Exposure(shelled, y, out var indirect) > 0);
        Assert.Equal(indirect, ConflictRecoveryCalendar.Exposure(shelled, y));
    }

    [Fact]
    public void FieldMapCountsOnlyReadyEquipmentOfTheMatchingPresentUnit()
    {
        var report = Kit([
            new("A", "1", "MainBattleTanks", 50, 2, 1, 4, 3, 1, 0, 0),
            new("A", "1", "MainBattleTanks", 60, 3, 1, 0, 3, 1, 0, 0),
            new("A", "1", "Fighters", 60, 20, 1, 0, 1, 1, 0, 0),
            new("B", "1", "MainBattleTanks", 50, 40, 0, 2, 3, 1, 0, 0),
            new("A", "2", "MainBattleTanks", 50, 10, 0, 2, 3, 1, 0, 0)
        ]) with
        {
            Units =
            [
                new("A", "1", 3000, 0, 0, "land", 0, 0),
                new("A", "2", 0, 500, 0, "port", 1, 0)
            ]
        };
        var force = SuppliedLine() with { Report = report };
        Assert.Empty(DeployedSide.From("side", force).Units);
        var deployed = FieldOperations.Deploy(force, ConflictSide.A,
            [new(.35, .45, 0, 0) { EngagedA = force.Engaged }], null, FieldDate, 0);
        var view = DeployedSide.From("side", deployed);
        Assert.Equal(2, view.Units.Count);
        var unit = Assert.Single(view.Units, u => u.Country != null);
        Assert.Equal(3000, unit.Present);
        Assert.Equal(new KeyValuePair<string, int>("MainBattleTanks", 5), Assert.Single(unit.Equipment!));
        Assert.Equal(1000, Assert.Single(view.Units, u => u.Country == null).Present);
    }

    [Fact]
    public void FieldDirectLossesCannotSpillIntoTheReserveOrUseTheSameSoldierTwice()
    {
        var groups = ImmutableArray.CreateBuilder<ArmyFormation>();
        groups.Add(new("line", "front", MilitaryBranch.Land, 120));
        groups.Add(new("reserve", "front", MilitaryBranch.Land, 500));
        var roster = new Dictionary<string, int> { ["line"] = 100, ["reserve"] = 200 };
        var fighting = new Dictionary<string, int> { ["line"] = 30 };
        int Remove(int n, Dictionary<string, int>? contact) => ConflictRecoveryCalendar.RemovePersonnel(groups,
            MilitaryBranch.Land, "front", n, includeMoving: false, fieldBattle: "current", committed: roster, exposed: contact);
        Assert.Equal(30, Remove(100, fighting));
        Assert.Equal(90, groups[0].Personnel);
        Assert.Equal(500, groups[1].Personnel);
        Assert.Equal(270, Remove(300, null));
        Assert.Equal(20, groups[0].Personnel);
        Assert.Equal(300, groups[1].Personnel);
    }

    [Theory]
    [InlineData("IRQ", ConflictSide.A)]
    [InlineData("KWT", ConflictSide.B)]
    public void FieldPocketSurrenderLeavesOtherUnitsOnTheSameFrontIntact(string country, ConflictSide side)
    {
        var world = February.Value;
        var war = CampaignAfterBattle(world.Date, false, 0);
        var battle = Assert.Single(war.Battles) with { ClosedOn = null };
        var army = world.Security!.Defense.Single(d => d.CountryId == country);
        ArmyFormation Unit(string id) => new(id, battle.RegionId, MilitaryBranch.Land, 3000,
            Mission: new(battle.Id, battle.RegionId, false));
        var order = ArmyFormations.Apply(army.Composition!, [Unit("safe"), Unit("pocket")], world.Date);
        var force = SuppliedLine() with
        {
            Engaged = 6000,
            Committed = 6000,
            Report = Kit([]) with
            {
                Units = [new(country, "pocket", 3000, 0, 0, "land", 0, 0), new(country, "safe", 3000, 0, 0, "land", 0, 0)]
            }
        };
        var safe = new ContactSector(.4, .45, 0, 0) { EngagedA = 3000, EngagedB = 3000 };
        var pocket = side == ConflictSide.A ? safe with { PocketA = 14 } : safe with { PocketB = 14 };
        ImmutableArray<ContactSector> lanes = [pocket, safe];
        var posted = FieldOperations.Deploy(force, side, lanes, null, world.Date, 0);
        // No firefight or shelling on this day. The only removals are captives.
        var line = new FieldFront(world.Date, "Encirclement", 0, 100, .4, 1, .2, 0, posted, posted, lanes, 0, 0, 0);
        var member = new BattleParticipation(country, side, 1, 50, 50, DeployedPersonnel: 6000);
        var captured = ConflictRecoveryCalendar.Surrendered(line, member);
        Assert.True(captured > 0);
        var day = new BattleDay(battle.Id, world.Date, "Active", 0, 0, 1, null, "",
            Calculation: new(0, 0, 0, 0, 0, 0, 0, 0), RegionId: battle.RegionId, Participation: [member])
        { Line = line };
        var state = world.Security with
        {
            Defense = [army with { ActivePersonnel = 6000, Composition = order }],
            Disputes = [war with { Battles = [battle with { Line = line }] }],
            BattleUpdates = [day],
            ServiceLosses = [],
            ServiceRecovery = [],
            StrategicHistory = []
        };
        var calendar = new ConflictRecoveryCalendar(Scenario, Scenario.Security!);
        var changes = new List<ServiceChange>();
        var result = calendar.CountServiceLosses(state, world.Date, ImmutableArray.CreateBuilder<WorldEvent>(), null, changes, state);
        var after = ArmyFormations.For(Assert.Single(result.Defense).Composition!);
        Assert.Equal(3000, after.Single(u => u.Id == "safe").Personnel);
        Assert.Equal(3000 - captured, after.Single(u => u.Id == "pocket").Personnel);
        Assert.Equal(captured, Assert.Single(changes).Captured);
    }

    [Fact]
    public void FieldPatrolsCanHoldWithoutContactAndRespectTheMandate()
    {
        var lane = new ContactSector(.5, .45, .2, 0);
        double Chance(int count, double tempo, bool main) =>
            FieldOperations.ContactChance(lane, 2000, count, 10, tempo, 1, 0, main);
        Assert.Equal(0, Chance(0, .8, true));
        Assert.Equal(0, Chance(20, 0, true));
        Assert.Equal(1, Chance(20, .5, true));
        Assert.True(Chance(20, .5, false) < .6);
        Assert.True(Chance(1000, .5, false) > .6);
        Assert.Equal(1, FieldOperations.ContactChance(lane with { PocketB = 1 }, 2000, 20, 10, .5, 1, 0, false));
        Assert.Equal(1, FieldOperations.Distribute(1, 15, 2, -1, 1)[2]);
    }

    [Fact]
    public void RepeatedTransfersAndRestorationKeepTheTitleOfEachBattleDay()
    {
        var first = new RegionalAdministration("east", "home", "A", "A", "first", FieldDate, "", "A");
        var other = first with { RegionId = "west", Sovereign = "C" };
        var second = first with { EffectiveOn = FieldDate.AddDays(4), AgreementId = "second", Sovereign = "B" };
        var opening = February.Value with
        {
            Date = FieldDate,
            Security = new([], [], Administration: [first, other]),
            Constitution = null
        };
        WorldState Close(WorldState world, int offset, params RegionalAdministration[] regions)
        {
            var next = world with
            {
                Date = FieldDate.AddDays(offset),
                Security = world.Security! with { Administration = [.. regions] }
            };
            return TerritorialControl.PreserveTitles(world, next);
        }

        var unchanged = Close(opening, 1, other, first with { Administrator = "C" });
        Assert.Null(unchanged.Security!.FormerSovereignty);
        var ceded = Close(unchanged, 4, second, other);
        var restored = Close(ceded, 8, other);
        var saved = JsonSerializer.Serialize(restored.Security);
        var ledger = JsonSerializer.Deserialize<SecurityState>(saved)!;
        Assert.Null(opening.Security!.FormerSovereignty);
        Assert.Single(ceded.Security!.FormerSovereignty!.Value);
        Assert.Equal(2, ledger.FormerSovereignty!.Value.Length);
        Assert.Null(ledger.SovereignAt("east", FieldDate.AddDays(-1)));
        Assert.Equal("A", ledger.SovereignAt("east", FieldDate));
        Assert.Equal("A", ledger.SovereignAt("east", FieldDate.AddDays(3)));
        Assert.Equal("B", ledger.SovereignAt("east", FieldDate.AddDays(4)));
        Assert.Equal("B", ledger.SovereignAt("east", FieldDate.AddDays(7)));
        Assert.Null(ledger.SovereignAt("east", FieldDate.AddDays(8)));
        Assert.Equal("C", ledger.SovereignAt("west", FieldDate.AddDays(8)));

        var side = SuppliedLine();
        var line = new FieldFront(FieldDate, "Holding", 0, 100, .1, 1, .2, .8, side, side, [new(.5, .4, 0, 0)], 0, 0, 0);
        var battle = new BattleState("sector", "east", "B", FieldDate, 0, 1, 0, 0, [0]);
        var war = new DisputeState("war", "", "A", "B", "", "", 0, 0, FieldDate, null, null, "", [battle]);
        ConflictSide? Occupant(int offset) => FrontControl.From(restored, "home", war, battle,
            line with { On = FieldDate.AddDays(offset) }).NonSovereign;
        Assert.Equal(ConflictSide.B, Occupant(3));
        Assert.Equal(ConflictSide.A, Occupant(4));
        Assert.Null(Occupant(8));
    }

    [Fact]
    public void FieldControlFollowsDatedSovereigntyAndTheLocalPartiesDuringALiberation()
    {
        var side = SuppliedLine();
        var line = new FieldFront(FieldDate, "Holding", 0, 100, .1, 1, .2, .8, side, side,
            [new(.5, .4, 0, 0)], 0, 0, 0);
        var battle = new BattleState("sector", "east", "B", FieldDate, 0, 1, 0, 0, [0]);
        var war = new DisputeState("war", "", "A", "B", "", "", 0, 0, FieldDate, null, null, "", [battle]);
        var world = February.Value with { Security = new([], [war]), Constitution = null };
        Assert.Equal(ConflictSide.A, FrontControl.From(world, "B", war, battle, line).NonSovereign);
        Assert.Equal(ConflictSide.B, FrontControl.From(world, "A", war, battle, line).NonSovereign);
        Assert.Null(FrontControl.From(world, "unrelated", war, battle, line).NonSovereign);
        var local = battle with { LocalParties = new("partner", "B") };
        Assert.Equal(ConflictSide.B, FrontControl.From(world, "partner", war, local, line).NonSovereign);
        Assert.Null(FrontControl.From(world, "A", war, local, line).NonSovereign);
        var later = FieldDate.AddDays(1);
        world = world with
        {
            Constitution = new([], [new("partner", "", "", "parent", ["east"], FieldDate)], []),
            Security = world.Security! with
            {
                Administration = [new("east", "parent", "B", "B", "peace", later, "", "B")]
            }
        };
        Assert.Equal(ConflictSide.B, FrontControl.From(world, "parent", war, local, line).NonSovereign);
        Assert.Equal(ConflictSide.A, FrontControl.From(world, "parent", war, local, line with { On = later }).NonSovereign);
        world = world with
        {
            Constitution = null,
            Security = world.Security with { Occupations = [new("east", "partner", "B", "war", "war", "first", FieldDate)] }
        };
        Assert.Equal(ConflictSide.B, FrontControl.From(world, "parent", war, local, line).NonSovereign);
        var domestic = war with { SideB = "A", DomesticOpposition = new("opposition", "Opposition", .4, .5, "") };
        Assert.Equal(new FrontControl(ConflictSide.B, true, true),
            FrontControl.From(world, "A", domestic, battle, line with { LimitedTheatre = true }));
    }

    [Theory]
    [InlineData("Consolidation", 0, 0)]
    [InlineData("Unopposed", 0, 0)]
    [InlineData("Holding", 0, 0)]
    [InlineData("Holding", 6, 1)]
    public void FieldChronicleSeparatesOperationsFromContact(string phase, int hours, int days)
    {
        var side = SuppliedLine();
        var front = new FieldFront(FieldDate, phase, 0, 100, .1, 1, .2, .8, side, side,
            [new(.5, .4, 0, 0) { Hours = hours, EngagedA = 700, EngagedB = 800 }, new(.4, .55, 0, 0)], 0, 0, 0);
        var battle = new BattleState("sector", "east", "B", FieldDate, 0, 1, 0, 0, [0]) { Line = front };
        var war = new DisputeState("war", "", "A", "B", "", "", 0, 0, FieldDate, null, null, "", [battle]);
        var state = new SecurityState([], [war]);
        var day = new BattleDay(battle.Id, FieldDate, "Active", 0, 0, 1, null, "",
            Calculation: new(0, 0, 0, 0, 0, 0, 0, 0), RegionId: battle.RegionId)
        { Line = front };
        var result = new ConflictEvolution(Scenario).Record(state, state with { BattleUpdates = [day] }, FieldDate,
            ImmutableArray.CreateBuilder<WorldEvent>());
        var history = result.Disputes.Single().Chronicle!;
        Assert.Equal(days, history.Days);
        Assert.Equal(days, history.FrontDays);
        Assert.Equal(days == 1 ? FieldDate : null, history.FirstContact);
        var month = Assert.Single(history.FrontMonths!.Value);
        Assert.Equal(days, month.Days);
        Assert.Equal(1 - days, month.QuietDays);
        Assert.Equal(days * 1500, month.PersonDays);
        Assert.Equal(hours, month.ContactHours);
    }
}
