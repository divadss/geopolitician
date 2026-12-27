using System.Collections.Immutable;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Theory]
    [InlineData("BRA", 513)]
    [InlineData("ESP", 350)]
    [InlineData("JPN", 480)]
    [InlineData("DNK", 179)]
    public void DistrictPlanFollowsTheElectoralLawAndRegionalMap(string country, int size)
    {
        var original = Scenario.Countries.Single(d => d.Id == country);
        var c = RegimeCountry(country);
        var house = c.Assembly!;
        var life = c.Politics!;
        var at = new DateOnly(2035, 7, 1);
        var def = original with { Id = "TST" };
        def.Assembly!.Map!.Validate(def);
        var (result, ballots) = PoliticalBallots.Count(def, house, life, at, false);
        var reference = PoliticalBallots.Count(original, house, life, at, false);
        Assert.Equal(size, result.Values.Sum());
        Assert.Equal(reference.Item1.OrderBy(x => x.Key), result.OrderBy(x => x.Key));
        Assert.Equal(life.Regions.Length, ballots.Count);
        Assert.All(ballots, b => Assert.Equal(b.Turnout, b.Votes.Values.Sum()));

        var change = life with { System = new("Plurality", 0, 0, false) { Act = new(Seats: 67) } };
        var (revised, districts) = PoliticalBallots.Count(def, house, change, at, false);
        Assert.Equal(67, revised.Values.Sum());
        Assert.DoesNotContain(districts, x => x.ListVotes != null);

        var missing = life.Regions[0].Id;
        var moved = life with { Regions = life.Regions.RemoveAt(0).Add(life.Regions[0] with { Id = "new-territory" }) };
        var (reapportioned, votes) = PoliticalBallots.Count(def, house, moved, at, false);
        Assert.Equal(size, reapportioned.Values.Sum());
        Assert.DoesNotContain(votes, x => x.RegionId == missing);
        Assert.Contains(votes, x => x.RegionId == "new-territory");
    }

    [Fact]
    public void DistrictPlanKeepsProvincialThresholdsLocalAndReapportionsTheResidual()
    {
        var def = Scenario.Countries.Single(d => d.Id == "ESP");
        var c = RegimeCountry(def.Id);
        var life = c.Politics!;
        var plan = def.Assembly!.Map!.ClosedLists!;
        Assert.Equal(350, plan.Opening.Values.Sum());
        Assert.Equal(52, plan.Opening.Count);
        Assert.Equal(34, plan.Opening["ES-M"]);
        Assert.Equal(31, plan.Opening["ES-B"]);
        Assert.True(plan.Applies(life.System, life.Regions, 350));
        Assert.False(plan.Applies(life.System, life.Regions, 349));
        Assert.False(plan.Applies(life.System with { Preferential = true }, life.Regions, 350));
        Assert.False(plan.Applies(life.System with { Act = new(Districts: 50) }, life.Regions, 350));
        Assert.Throws<InvalidDataException>(() => new DistrictPlan(ClosedLists:
            plan with { Fixed = ["ES-CE", "ES-CE"] }).Validate(def));

        var (result, ballots) = PoliticalBallots.Count(def, c.Assembly!, life, new(2000, 3, 12), false);
        var votes = ballots.Sum(b => b.Votes.GetValueOrDefault("ES15"));
        Assert.InRange(votes / (double)ballots.Sum(b => b.Turnout), .005, .0299);
        Assert.True(result.GetValueOrDefault("ES15") > 0);
        Assert.Equal(result["ES15"], ballots.Sum(b => b.Seats!.GetValueOrDefault("ES15")));
        Assert.Equal(350, ballots.Sum(b => b.Seats!.Values.Sum()));
        Assert.All(ballots, b => Assert.InRange(b.Seats!.Values.Sum(), plan.Fixed.Contains(b.RegionId) ? 1 : 2, 350));
        Assert.All(ballots.Where(b => plan.Fixed.Contains(b.RegionId)), b => Assert.Equal(1, b.Seats!.Values.Sum()));
        var moved = life.Regions.Select(r => r with { Eligible = r.Id == "ES-M" ? 300_000 : 1000 }).ToImmutableArray();
        var redrawn = RegionalLists.Redistribute(plan, moved);
        Assert.Equal(350, redrawn.Values.Sum());
        Assert.True(redrawn["ES-M"] > 200);
        Assert.Equal(1, redrawn["ES-CE"]);
        Assert.Equal(1, redrawn["ES-ML"]);
        Assert.Equal(plan.Opening, RegionalLists.Redistribute(plan,
            life.Regions.Select(r => r with { Eligible = 0 }).ToImmutableArray()));
        Assert.False(RegionalLists.SharedDistrict(life, "ES15", "ES627", 3));
    }

    [Fact]
    public void DistrictPlanComparesThresholdWithValidVotesInTheConstituency()
    {
        var partners = new Dictionary<string, string>(StringComparer.Ordinal);
        Assert.Equal(3, RegionalLists.Allocate(new() { ["A"] = 97, ["B"] = 3 }, 100, partners, 3)["B"]);
        Assert.False(RegionalLists.Allocate(new() { ["A"] = 98, ["B"] = 2 }, 100, partners, 3).ContainsKey("B"));
        Assert.Equal(1, RegionalLists.Allocate(new() { ["A"] = 51, ["B"] = 49 }, 1, partners, 3)["A"]);
        Assert.Equal(5, RegionalLists.Allocate([], 5, partners, 3)["vacant"]);
        partners.Add("C", "B");
        var combined = RegionalLists.Allocate(new() { ["A"] = 97, ["B"] = 2, ["C"] = 1 }, 100, partners, 3);
        Assert.Equal(2, combined["B"]);
        Assert.Equal(1, combined["C"]);
    }

    [Fact]
    public void DistrictPlanNoTurnoutPostponesBothConstitutionalPollsWithoutInventingAWinner()
    {
        var c = RegimeCountry("BRA");
        var at = new DateOnly(2002, 1, 21);
        var order = c.Institutions!.Government! with
        {
            Level = RegimeState.Electoral,
            System = RegimeState.Presidential,
            Authority = RegimeState.Civil,
            NewConstitution = true,
            Presidency = null
        };
        var life = c.Politics! with { Regions = [.. c.Politics!.Regions.Select(r => r with { Turnout = 0 })] };
        var election = WithOrder(c, order) with { NextElection = at, Politics = life };
        var result = CharterBallot.Hold(election, order, at, null);
        Assert.Equal(at.AddMonths(1), result.NextElection);
        Assert.Same(c.Assembly, result.Assembly);
        Assert.Null(result.Institutions!.Government!.Presidency);
        Assert.Equal(c.GovernmentTerm, result.GovernmentTerm);
        var failed = CharterBallot.Hold(election with { NextElection = new(9999, 12, 1) },
            order, new(9999, 12, 1), null);
        Assert.Equal(DateOnly.MaxValue, failed.NextElection);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void DistrictPlanReleasesOnlyTheDepartingDelegationAndKeepsTheOriginalVotes(bool beforePoll)
    {
        var def = Scenario.Countries.Single(d => d.Id == "DNK");
        var state = RegimeCountry(def.Id);
        var life = state.Politics!;
        var house = state.Assembly!;
        var at = new DateOnly(2002, 1, 21);
        if (!beforePoll)
        {
            var (original, ballots) = PoliticalBallots.Count(def, house, life, at, false);
            state = state with { Assembly = house = house with { Seats = original, Ballots = ballots } };
        }
        var separated = new HashSet<string> { "GRL" };
        var first = CompensatorySeats.Release(state, def, separated)!;
        Assert.Equal(177, first.Seats.Values.Sum());
        Assert.Same(house.Ballots, first.Ballots);
        Assert.Equal(179, house.Seats.Values.Sum());
        Assert.DoesNotContain(first.Seats.Keys, id => id.StartsWith("GL-", StringComparison.Ordinal));
        var rest = life with { Regions = [.. life.Regions.Where(r => !separated.Contains(r.Id))] };
        var (next, votes) = PoliticalBallots.Count(def, first, rest, at.AddYears(4), false);
        Assert.Equal(177, next.Values.Sum());
        Assert.Equal(2, next.Where(s => s.Key.StartsWith("FO-", StringComparison.Ordinal)).Sum(s => s.Value));
        Assert.DoesNotContain(votes, r => r.RegionId == "GRL");
        var parent = state with { Assembly = first, Politics = rest };
        Assert.Same(first, CompensatorySeats.Release(parent, def, separated));
        var second = CompensatorySeats.Release(parent, def, new HashSet<string> { "FRO" })!;
        Assert.Equal(175, second.Seats.Values.Sum());
        Assert.DoesNotContain(second.Seats.Keys, id => id.StartsWith("FO-", StringComparison.Ordinal));
        var reformed = state with { Politics = life with { System = new("Plurality", 0, 0, false) } };
        Assert.Same(house, CompensatorySeats.Release(reformed, def, separated));
    }

    [Theory]
    [InlineData("BRA", 513)]
    [InlineData("DNK", 179)]
    [InlineData("JPN", 480)]
    [InlineData("CZE", 200)]
    [InlineData("DEU", 598)]
    [InlineData("NZL", 120)]
    [InlineData("BOL", 130)]
    [InlineData("SWE", 349)]
    public void DistrictPlanRequiresVotesBeforeAwardingSeats(string id, int expected)
    {
        var country = Scenario.Countries.Single(d => d.Id == id);
        var c = RegimeCountry(id);
        var life = c.Politics! with { Regions = [.. c.Politics!.Regions.Select(r => r with { Turnout = 0 })] };
        var (empty, returns) = PoliticalBallots.Count(country, c.Assembly!, life, new(2003, 10, 4), false);
        Assert.Equal(expected, empty["vacant"]);
        Assert.Single(empty);
        Assert.All(returns, r => Assert.Empty(r.Votes));
        Assert.Empty(PoliticalBallots.Divide(new() { ["x"] = 0 }, 3, 0));
    }

    [Fact]
    public void DistrictPlanDoesNotChangeTheDivisorAtAPredefinedDate()
    {
        var def = Scenario.Countries.Single(d => d.Id == "DNK");
        var c = RegimeCountry(def.Id);
        var a = PoliticalBallots.Count(def, c.Assembly!, c.Politics!, new(2001, 11, 20), false);
        var b = PoliticalBallots.Count(def, c.Assembly!, c.Politics!, new(2301, 11, 20), false);
        Assert.Equal(a.Item1.OrderBy(x => x.Key), b.Item1.OrderBy(x => x.Key));
        Assert.Equal(a.Item2.SelectMany(x => x.Seats!), b.Item2.SelectMany(x => x.Seats!));
        var votes = new Dictionary<string, double> { ["lead"] = 73, ["partner"] = 27 };
        var first = PoliticalBallots.Divide(votes, 2, 0, true, firstDivisor: 1.4);
        var second = PoliticalBallots.Divide(votes, 2, 0, true);
        Assert.Equal(2, first["lead"]);
        Assert.Equal(1, second["lead"]);
        Assert.False(CompensatorySeats.Qualifies(1.5, 100, false, 1, 2, 2));
        Assert.True(CompensatorySeats.Qualifies(1.5, 100, false, 1, 1, 2));
        Assert.False(CompensatorySeats.Qualifies(0, 0, false, 0, 0, 2));
    }

    [Fact]
    public void DistrictPlanConservesTinyElectoratesAndRejectsAnUnmappedBlock()
    {
        var votes = new Dictionary<string, long> { ["a"] = 3, ["b"] = 1, ["c"] = 1 };
        var reciprocal = new Dictionary<string, string> { ["b"] = "a" };
        var tiny = RegionalLists.Allocate(votes, 4, reciprocal);
        Assert.Equal(4, tiny.Values.Sum());
        Assert.All(tiny.Values, n => Assert.True(n > 0));
        Assert.Empty(RegionalLists.Allocate(votes, 0, reciprocal));
        var vacant = RegionalLists.Allocate([], 8, reciprocal);
        Assert.Equal(8, vacant["vacant"]);
        var country = Scenario.Countries.Single(d => d.Id == "JPN");
        var two = country.Assembly!.Map!.Parallel!;
        var invalid = new DistrictPlan(Parallel: two with { Blocks = new Dictionary<string, int>() });
        Assert.Throws<InvalidDataException>(() => invalid.Validate(country));
        var wrongPartner = two.Pact! with { Partner = two.Pact!.Main };
        var inconsistent = new DistrictPlan(Parallel: two with { Pact = wrongPartner });
        Assert.Throws<InvalidDataException>(() => inconsistent.Validate(country));
        Assert.Throws<InvalidDataException>(() => new DistrictPlan(Parallel: two, JointNominations: true).Validate(country));
        Assert.Throws<InvalidDataException>(() => new DistrictPlan().Validate(country));
    }
}
