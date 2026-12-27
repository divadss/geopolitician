using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Theory]
    [InlineData("HUN", 176, 210, 5, "HU998")]
    [InlineData("LTU", 71, 70, 5, "LT998")]
    [InlineData("RUS", 225, 225, 5, "RU998")]
    [InlineData("UKR", 225, 225, 4, "UA998")]
    [InlineData("KOR", 253, 46, 5, "KR998")]
    [InlineData("MEX", 300, 200, 2, null)]
    public void NationalTierHasTwoIndependentMagnitudes(string country, int local, int lists,
        double threshold, string? independent)
    {
        var c = RegimeCountry(country);
        var definition = Scenario.Countries.Single(d => d.Id == country);
        var plan = definition.Assembly!.Map!.National!;
        var house = c.Assembly!;
        var life = c.Politics!;
        Assert.Equal("Parallel", life.System.Method);
        Assert.Equal(threshold, life.System.Threshold);
        Assert.True(plan.Applies(life.System, house.OrdinarySize(life.System.Act)));
        Assert.False(plan.Applies(life.System, local + lists + 1));
        Assert.False(plan.Applies(life.System with { Method = "Plurality" }, local + lists));
        Assert.False(plan.Applies(life.System with { Act = null }, local + lists));
        Assert.False((plan with { Independent = "unallocated-seats" }).Valid(definition.Assembly));
        Assert.False((plan with { ListSeats = 0 }).Valid(definition.Assembly));
        var (seats, ballots) = PoliticalBallots.Count(definition, house, life, c.NextElection, false);
        Assert.Equal(local + lists, seats.Values.Sum());
        Assert.Equal(local, ballots.Sum(b => b.Seats?.Values.Sum() ?? 0));
        Assert.Equal(life.Regions.Length, ballots.Count);
        Assert.All(ballots, b =>
        {
            Assert.Equal(b.Turnout, b.Votes.Values.Sum());
            if (plan.SingleVote)
            {
                Assert.Equal(SeatTier.SingleVote, b.Tier);
                Assert.Null(b.ListVotes);
            }
            else
            {
                Assert.Equal(plan.Pools == null ? SeatTier.ParallelNational : SeatTier.TerritorialCompensation, b.Tier);
                Assert.Equal(b.Turnout, b.ListVotes!.Values.Sum());
                if (independent != null) Assert.DoesNotContain(independent, b.ListVotes.Keys);
            }
        });
        if (independent != null)
        {
            Assert.Contains(ballots, b => b.Votes.GetValueOrDefault(independent) > 0);
            Assert.Equal(ballots.Sum(b => b.Seats?.GetValueOrDefault(independent) ?? 0), seats.GetValueOrDefault(independent));
        }
        var (repeated, _) = PoliticalBallots.Count(definition, house, life, c.NextElection, false);
        Assert.Equal(seats.OrderBy(x => x.Key), repeated.OrderBy(x => x.Key));
        var silent = life with { Regions = [.. life.Regions.Select(r => r with { Turnout = 0 })] };
        var (empty, _) = PoliticalBallots.Count(definition, house, silent, c.NextElection, false);
        Assert.Equal(local + lists, empty["vacant"]);
    }

    [Theory]
    [InlineData("KOR", "KR-50", "KR-44", 1)]
    [InlineData("MEX", "MEX+99?", "MX-YUC", 2)]
    [InlineData("RUS", "RUS+99?", "RU-YAN", 1)]
    public void NationalTierPoolsOnlyTheCandidateVoteAndHonoursRepresentation(string country,
        string part, string main, int minimum)
    {
        var c = RegimeCountry(country);
        var def = Scenario.Countries.Single(d => d.Id == c.Id);
        var plan = def.Assembly!.Map!.National!;
        var life = c.Politics!;
        var ids = life.Regions.Select(r => r.Id).ToHashSet();
        Assert.True(plan.Covers(ids));
        Assert.False((plan with { Within = new Dictionary<string, string> { [part] = main, [main] = part } }).Covers(ids));
        Assert.False((plan with { MinimumDistricts = plan.Districts }).Covers(ids));
        var shares = DistrictShares.National(life.Regions, plan, out var common);
        Assert.Equal(minimum, plan.MinimumDistricts);
        Assert.All(shares, pair => Assert.True(pair.Value >= minimum));
        Assert.Equal(plan.Districts, shares.Values.Sum());
        Assert.DoesNotContain(part, shares.Keys);
        Assert.Same(common![main], common[part]);
        var (seats, ballots) = PoliticalBallots.Count(def, c.Assembly!, life, c.NextElection, false);
        var child = ballots.Single(b => b.RegionId == part);
        var parent = ballots.Single(b => b.RegionId == main);
        Assert.Equal(main, child.DistrictRegion);
        Assert.Null(child.Seats);
        Assert.Null(parent.DistrictRegion);
        Assert.Equal(shares[main], parent.Seats!.Values.Sum());
        Assert.Equal(plan.Districts + plan.ListSeats, seats.Values.Sum());

        // Losing the parent must not discard the remaining electorate.
        var changed = life with { Regions = [.. life.Regions.Where(r => r.Id != main)] };
        var (later, current) = PoliticalBallots.Count(def, c.Assembly!, changed, c.NextElection, false);
        var separate = current.Single(b => b.RegionId == part);
        Assert.Null(separate.DistrictRegion);
        Assert.True(separate.Seats!.Values.Sum() >= minimum);
        Assert.Equal(plan.ListSeats + plan.Districts, later.Values.Sum());
    }

    [Fact]
    public void NationalTierUsesPooledVotesAndRecomputesTheQuotaAfterSmallAreas()
    {
        var group = new JointDistrict("a");
        group.Include(700, 500, new() { ["x"] = 251, ["y"] = 249 });
        group.Include(22, 10, new() { ["y"] = 10 });
        Assert.Equal(722, group.Eligible);
        Assert.Equal(510, group.Turnout);
        Assert.Equal(259, group.Votes["y"]);
        var weights = new Dictionary<string, double> { ["a"] = 2, ["b"] = 20, ["c"] = 78 };
        var seats = DistrictShares.Allocate(weights, 10, 2);
        Assert.Equal(2, seats["a"]);
        Assert.Equal(2, seats["b"]);
        Assert.Equal(6, seats["c"]);
        var few = DistrictShares.Allocate(weights, 2, 1);
        Assert.Equal(2, few.Values.Sum());
        Assert.Equal(3, weights.Count);
    }

    [Fact]
    public void NationalTierUnfilledConstituenciesAreNotIndependentVotes()
    {
        var chamber = RegimeCountry("RUS").Assembly!;
        Assert.Equal(450, chamber.Seats.Values.Sum());
        Assert.Equal(441, PoliticalBallots.Occupied(chamber));
        Assert.Equal(9, chamber.Seats["unallocated-seats"]);
        Assert.Equal(105, chamber.Seats["RU998"]);
    }

    [Fact]
    public void NationalTierExcludesIndependentsFromTheListEvenUnderASingleBallot()
    {
        var rules = new NationalTier(253, 46, SingleVote: true, DistrictExemption: 5, EntrySeat: 3);
        var result = NationalTickets.Allocate(new()
        {
            ["major"] = 700,
            ["regional"] = 20,
            ["small"] = 30,
            ["minor"] = 29
        }, 1000, new Dictionary<string, int> { ["regional"] = 5 }, rules, 5);
        Assert.Equal(46, result.Values.Sum());
        Assert.Equal(1, result["small"]);
        Assert.True(result["regional"] > 0);
        Assert.DoesNotContain("minor", result.Keys);
        Assert.True(NationalTickets.LocalOdds(225, 100, 100, 20) > NationalTickets.LocalOdds(225, 100, 100, 80));
        Assert.True(NationalTickets.LocalOdds(225, 100, 160, 50) > NationalTickets.LocalOdds(225, 100, 100, 50));
    }

    [Fact]
    public void NationalTierCountsTheSingleDistrictAndJointListsSeparately()
    {
        var state = RegimeCountry("LTU");
        var def = Scenario.Countries.Single(d => d.Id == state.Id);
        var plan = def.Assembly!.Map!.National!;
        Assert.Equal(141, state.Assembly!.Seats.Values.Sum());
        Assert.Equal(137, PoliticalBallots.Occupied(state.Assembly));
        Assert.Equal(67, state.Assembly.Seats["LT5"]);
        Assert.Equal(70, def.Assembly.Opening.Seats["LT5"]);
        Assert.True(plan.Runoff!.Decisive(51, 100, 40.01));
        Assert.False(plan.Runoff.Decisive(51, 100, 40));
        Assert.False(plan.Runoff.Decisive(51, 100, 39));
        Assert.False(plan.Runoff.Decisive(50, 100, 70));
        var pact = new Dictionary<string, string> { ["a"] = "b" };
        var results = NationalTickets.Allocate(new() { ["a"] = 30, ["b"] = 30, ["c"] = 50, ["d"] = 890 },
            1000, new Dictionary<string, int>(), plan, 5, pact);
        Assert.Equal(70, results.Values.Sum());
        Assert.DoesNotContain("a", results.Keys);
        Assert.DoesNotContain("b", results.Keys);
        Assert.True(results["c"] > 0);
        var joint = NationalTickets.Allocate(new() { ["a"] = 30, ["b"] = 40, ["c"] = 50, ["d"] = 880 },
            1000, new Dictionary<string, int>(), plan, 5, pact);
        Assert.True(joint["a"] > 0 && joint["b"] > 0);
        Assert.Equal(70, joint.Values.Sum());
    }

    [Fact]
    public void NationalTierAdmitsTiedListsTogetherAndRedistributesOnlyWithinLegalCaps()
    {
        var plan = new NationalTier(50, 50, Coverage: 60);
        var weights = new Dictionary<string, double> { ["a"] = 50, ["b"] = 20, ["c"] = 20, ["d"] = 10 };
        var winners = new Dictionary<string, int>();
        var joint = NationalTickets.Allocate(weights, 100, winners, plan, 25);
        Assert.InRange(Math.Abs(joint["b"] - joint["c"]), 0, 1);
        Assert.Equal(50, joint.Values.Sum());
        Assert.DoesNotContain("d", joint.Keys);
        var caps = new NationalTier(300, 200, SeatLimit: 300, SeatPremium: 8);
        var district = new Dictionary<string, int> { ["a"] = 250, ["b"] = 50 };
        var limited = NationalTickets.Allocate(weights, 100, district, caps, 2);
        Assert.Equal(40, limited["a"]);
        Assert.Equal(200, limited.Values.Sum());
        Assert.Equal(250, district["a"]);
        var landslide = NationalTickets.Allocate(new() { ["a"] = 80, ["b"] = 20 }, 100, district, caps, 2);
        Assert.Equal(50, landslide["a"]);
        Assert.Equal(90, landslide["b"]);
        Assert.Equal(60, landslide["vacant"]);
    }
}
