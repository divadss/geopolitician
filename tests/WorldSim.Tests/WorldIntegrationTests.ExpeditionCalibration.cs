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
