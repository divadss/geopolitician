using System.Collections.Immutable;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void ExpeditionReviewsAreStaggeredAndReproducible()
    {
        var world = February.Value;
        var state = world.Security!;
        var forces = state.Defense.ToDictionary(f => f.CountryId);
        var countries = world.Countries.ToDictionary(c => c.Id);
        var calendar = new WarStrategyCalendar(Scenario);
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        int FirstReview(int id)
        {
            var war = Claim("CZE", "USA", "US-ME", Scenario.Start) with { Id = $"claim-{id}" };
            for (var day = 1; day <= 42; day++)
            {
                var date = Scenario.Start.AddDays(day);
                war = calendar.Review(war, state, countries, forces, date, events);
                if (war.Chronicle!.Strategy!.Reviewed != date) continue;
                Assert.Same(war, calendar.Review(war, state, countries, forces, date, events));
                return day;
            }
            return -1;
        }
        var dates = Enumerable.Range(0, 40).Select(FirstReview).ToArray();
        Assert.All(dates, d => Assert.InRange(d, 30, 42));
        Assert.True(dates.Distinct().Count() >= 5);
        Assert.Equal(dates, Enumerable.Range(0, 40).Select(FirstReview).ToArray());
    }

    [Fact]
    public void TransportAvailabilityTracksTheCrewsThatCanUseTheirAirfieldToday()
    {
        var world = February.Value;
        var force = world.Security!.Defense.Single(f => f.CountryId == "USA") with { Bases = null };
        var calendar = new OverseasCalendar(Scenario);
        var governments = world.Countries.ToDictionary(c => c.Id);
        var first = new ArmyFormation("first", "US-CA", MilitaryBranch.Air, 2000);
        var second = first with { Id = "second" };
        TransportFleet Fleet(ArmyFormation a, ArmyFormation b, bool blocked = false)
        {
            var roster = force.Composition! with { Formations = [a, b] };
            var state = blocked ? world.Security with { BufferRegions = ["US-CA"] } : world.Security;
            var day = new MovementDay(Scenario, state, governments, world.Date, null, null);
            return calendar.Aircraft(force with { Composition = roster }, world.Date, day);
        }

        var full = Fleet(first, second);
        Assert.True(full.Seats > 0);
        var tired = second with { RestUntil = world.Date.AddDays(1) };
        Assert.Equal(JointLogistics.Scale(full, .5), Fleet(first, tired));
        Assert.Equal(0, Fleet(first with { SuppressedUntil = world.Date }, tired).Seats);
        Assert.Equal(0, Fleet(first, second, blocked: true).Seats);
        Assert.Equal(full, Fleet(first, tired with { RestUntil = world.Date }));
    }

    [Fact]
    public void BorrowingShortHaulAircraftCannotGroundTheLongRangeFleet()
    {
        var heavy = new TransportFleet(0, 0, 3, 0, 1);
        var light = new TransportFleet(6, 0, 0, 0, 0);
        Assert.True(heavy.Capacity(11000, true) > 0);
        Assert.Equal(0, light.Capacity(11000, true));
        var shortHaul = new AirliftPool(heavy, [new("GBR", light, true)], 0);
        var longHaul = new AirliftPool(light, [new("GBR", heavy, true)], 0);
        var leg = new AirLeg(11000, true);
        Assert.Equal(heavy.Capacity(11000, true), shortHaul.Room(leg));
        Assert.Equal(shortHaul.Room(leg), longHaul.Room(leg));
        Assert.Equal(shortHaul.Cost(leg), longHaul.Cost(leg));
        Assert.Equal(heavy.Seats + light.Seats, shortHaul.Seats);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void OnlyTheOwnerOfAnAircraftThatCanFlyTheRouteIsCharged(bool borrowed)
    {
        var world = February.Value;
        var forces = world.Security!.Defense.Where(f => f.CountryId == "GBR")
            .Select(f => f with { ReturningLift = null }).ToImmutableArray();
        var heavy = new TransportFleet(0, 0, 3, 0, 1);
        var shortRange = heavy with { Refuel = 0 };
        var leg = new AirLeg(11000, true);
        var registry = new JointLogistics();
        var pool = new AirliftPool(borrowed ? shortRange : heavy, [new("GBR", borrowed ? heavy : shortRange, true)], 0);
        var freight = heavy.Capacity(leg.Km, true);
        Assert.Equal(freight, pool.Room(leg));
        var flight = new ReturnLift("airport", world.Date.AddDays(5), 0, freight, "departure");
        var (domestic, paid) = pool.Book(leg, flight, registry);
        var foreign = registry.Settle(forces).Single().ReturningLift;
        var actual = borrowed ? Assert.Single(foreign!.Value) : domestic;
        Assert.Equal(flight with { AircraftSlots = heavy.Seats }, actual);
        Assert.Equal(borrowed ? heavy.Seats : 0, paid);
        Assert.Equal(borrowed, domestic == null);
        Assert.Equal(borrowed, foreign != null);
        Assert.Equal(0, pool.Room(leg));
        Assert.Equal(shortRange.Seats, pool.Room(new(1000, false)));
    }

    [Fact]
    public void ReturningAircraftAndSupplyCommitmentsLimitSplitBookingsWithoutDoubleCountingPassengers()
    {
        var world = February.Value;
        var forces = world.Security!.Defense.Where(f => f.CountryId == "GBR")
            .Select(f => f with { ReturningLift = null }).ToImmutableArray();
        var local = new TransportFleet(1, 0, 0, 0, 0);
        var borrowed = new TransportFleet(0, 1, 0, 0, 0);
        var registry = new JointLogistics();
        var leg = new AirLeg(1000, false);
        var pool = new AirliftPool(local, [new("GBR", borrowed, true)], local.Seats * 6 - 4);
        Assert.Equal(4 + borrowed.Seats, pool.Room(leg));
        pool.ReserveSupply(pool.Rotations - 19);
        Assert.Equal(19, pool.Room(leg));
        var movement = new ReturnLift("airport", world.Date.AddDays(3), 19, 0, "departure");
        var (home, paid) = pool.Book(leg, movement, registry);
        Assert.Equal(movement with { Seats = 4, AircraftSlots = 4 }, home);
        var hired = Assert.Single(registry.Settle(forces).Single().ReturningLift!.Value);
        Assert.Equal(movement with { Seats = 15, AircraftSlots = 15 }, hired);
        Assert.Equal(15, paid);
        Assert.Equal(0, pool.Room(leg));
        var busy = new AirliftPool(borrowed, [new("GBR", local, true)], borrowed.Seats * 6);
        Assert.Equal(0, busy.Room(new(3000, false)));
        Assert.True(double.IsPositiveInfinity(busy.Cost(new(3000, true))));
        Assert.Equal(local.Seats, busy.Room(leg));
    }

    [Fact]
    public void ExpeditionAirRequiresReachableFightersCrewsAndRotations()
    {
        var world = February.Value;
        var rules = Scenario.Security!;
        var routes = new FormationRoutes(Scenario, rules.FormationNetwork!);
        var force = world.Security!.Defense.Single(f => f.CountryId == "USA");
        ExpeditionAir? Prepare(DefenseState f, string target) =>
            ExpeditionAir.Prepare(rules, routes, f, world.Date, target);
        var flight = Assert.IsType<ExpeditionAir>(Prepare(force, "US-CA"));
        Assert.InRange(routes.Distance(flight.Region, "US-CA"), 0, 1190);
        Assert.Equal(flight.Sorties, flight.Aircraft.Sum(g => g.Count));
        Assert.Null(Prepare(force, "CZ-10"));
        Assert.Null(Prepare(force with { Strikes = StrikeOperations.Stock(force, world.Date) with { Sorties = 0 } }, "US-CA"));
        var grounded = force.Composition!.Formations!.Value.Select(g => g with { RestUntil = world.Date.AddDays(1) });
        Assert.Null(Prepare(force with { Composition = force.Composition with { Formations = [.. grounded] } }, "US-CA"));
        var origins = ArmyFormations.For(force.Composition).Where(g => g.Branch == MilitaryBranch.Air)
            .Select(g => g.RegionId).Distinct().ToArray();
        var occupied = origins.ToDictionary(region => region, _ => "CAN");
        Assert.Null(ExpeditionAir.Prepare(rules, routes, force, world.Date, "US-CA", occupied));
        Assert.Null(ExpeditionAir.Prepare(rules, routes, force, world.Date, "US-CA", buffers: [.. origins]));
        occupied[flight.Region] = force.CountryId;
        var reopened = ExpeditionAir.Prepare(rules, routes, force, world.Date, "US-CA", occupied);
        Assert.Equal(flight.Region, Assert.IsType<ExpeditionAir>(reopened).Region);
    }

    [Theory]
    [InlineData(StrikePlatform.Bomber)]
    [InlineData(StrikePlatform.Fighter)]
    public void RefuellingSlotsAreSharedOnlyByAircraftThatNeedAndCanUseThem(StrikePlatform role)
    {
        var support = new AirSupport(4, 0, 0, 0, 0, 0, false, new(1, 1, 1, 1, 1, 0, 0));
        var slots = support.Refuelling;
        var radius = support.Radius(role, 50, false);
        var extended = support.Radius(role, 50, true);
        Assert.True(extended > radius);
        Assert.Equal(0, support.Reachable(role, 50, extended + 1, 5, ref slots));
        Assert.Equal(5, support.Reachable(role, 50, radius, 5, ref slots));
        Assert.Equal(4, slots);
        Assert.Equal(3, support.Reachable(role, 50, extended, 3, ref slots));
        Assert.Equal(1, support.Reachable(role, 50, radius + 1, 2, ref slots));
        Assert.Equal(0, support.Reachable(role, 50, extended, 2, ref slots));
        Assert.Equal(0, slots);
    }

    [Fact]
    public void ExpeditionAirLossesDependOnOpponentNumbersAndQuality()
    {
        var patrol = new ExpeditionAir("airfield", 100, .75, []);
        Assert.Equal(0, patrol.Losses(100, 0, .75, 1, .99));
        Assert.Equal(0, patrol.Losses(100, 1, .75, 1, .5));
        Assert.True(patrol.Losses(100, 100, .75, 1, .5) > patrol.Losses(100, 100, .2, 1, .5));
    }

    [Fact]
    public void ExpeditionInlandApproachDoesNotOccupyAnEmptyQuay()
    {
        var ship = new OverseasLift("port", "berth", 50, 0, 22);
        ArmyFormation Unit(OverseasLift lift) => new("ship", "home", MilitaryBranch.Land, 200,
            Mission: new("joint", "shore", false, lift));
        var march = Unit(ship with { Approach = ["home"] });
        Assert.True(OverseasCalendar.CanSail([march], 1));
        Assert.False(OverseasCalendar.CanSail([march], 0));
        Assert.False(OverseasCalendar.CanSail([march, Unit(ship)], 2));
        Assert.False(OverseasCalendar.CanSail([march, Unit(ship with { Loaded = 250 })], 1));
    }

    [Theory]
    [InlineData("RUS")]
    [InlineData("GBR")]
    public void ExpeditionReplacementHubMustBeSafeDomesticAndPreviouslyUsed(string country)
    {
        var calendar = new OverseasCalendar(Scenario);
        var actor = February.Value.Security!.Defense.Single(f => f.CountryId == country);
        var owners = ArmyFormations.RegionOwners(Scenario);
        var dock = Scenario.CivilTransport!.Terminals.First(t => t.Mode == "port" && owners[t.RegionId] == actor.CountryId);
        var safe = new HashSet<string> { dock.RegionId };
        string? Hub(int days, string? terminal = null)
        {
            var lift = new OverseasLift("port", terminal ?? dock.Id, 0, 400, days);
            var column = new ArmyFormation("column", "US-AK", MilitaryBranch.Land, 400,
                Mission: new("expedition", "US-AK", false, lift));
            return calendar.ReplacementHub(actor with { Composition = actor.Composition! with { Formations = [column] } }, safe);
        }
        Assert.Null(Hub(5));
        Assert.Equal(dock.RegionId, Hub(0));
        safe.Clear();
        Assert.Null(Hub(0));
        var foreign = Scenario.CivilTransport.Terminals.First(t => t.Mode == "port" && owners[t.RegionId] != actor.CountryId);
        safe.Add(foreign.RegionId);
        Assert.Null(Hub(0, foreign.Id));
    }
}
