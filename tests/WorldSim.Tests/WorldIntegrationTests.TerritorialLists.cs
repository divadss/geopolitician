using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void TerritorialListsRetainCountyMagnitudesWithNoDuplicateCity()
    {
        var c = RegimeCountry("HUN");
        var def = Scenario.Countries.Single(d => d.Id == c.Id);
        var plan = def.Assembly!.Map!.National!;
        var regions = c.Politics!.Regions;
        var ids = regions.Select(r => r.Id).ToHashSet();
        Assert.True(plan.Covers(ids));
        var pools = plan.Pools!;
        Assert.Equal(20, pools.Count);
        Assert.Equal(152, pools.Values.Sum(p => p.RegionalSeats));
        var planWithDuplicates = plan with
        {
            Pools = new Dictionary<string, TerritorialPool>(pools)
            {
                ["HU-BA"] = pools["HU-BA"] with { Also = ["HU-PS", "HU-PS"] }
            }
        };
        Assert.False(planWithDuplicates.Covers(ids));
        Assert.False((plan with { ListSeats = 152 }).Covers(ids));
        Assert.False((plan with { SingleVote = true }).Valid(def.Assembly));
        var county = TerritorialLists.Create(plan, regions)!;
        Assert.Equal(176L, county.Districts.Values.Sum());
        Assert.Equal(32L, county.Districts["HU-BU"]);
        Assert.Equal(7L, county.Districts["HU-BA"] + county.Districts.GetValueOrDefault("HU-PS"));
        var changed = regions.RemoveAt(0);
        Assert.Null(TerritorialLists.Create(plan, changed));
        var (seats, ballots) = PoliticalBallots.Count(def, c.Assembly!, c.Politics with { Regions = changed },
            c.NextElection, false);
        Assert.Equal(386, seats.Values.Sum());
        Assert.All(ballots, b => Assert.Equal(SeatTier.ParallelNational, b.Tier));
        Assert.Equal(changed.Sum(r => r.Eligible), ballots.Sum(b => b.Eligible));
    }

    [Fact]
    public void TerritorialListsRespectRepeatPollsAndCountOnlyUnsuccessfulCandidates()
    {
        var life = RegimeCountry("HUN").Politics!;
        var nominees = life.Parties.Where(p => p.Admitted).Take(4).ToArray();
        Assert.Equal(4, nominees.Length);
        var rule = Scenario.Countries.Single(d => d.Id == "HUN").Assembly!.Map!.National!.Runoff!;
        var counter = new DistrictPreferences(nominees, false, rule);
        Assert.True(rule.ThirdPlace);
        Assert.Equal(15, rule.AdvanceShare);
        Assert.True(rule.Decisive(51, 100, 51));
        Assert.False(rule.Decisive(51, 100, 50));
        Assert.True(rule.Repeat(50));
        Assert.Equal(-1, counter.Winner([90, 8, 2, 0], 25));
        Assert.Equal(1, counter.Winner([35, 38, 20, 7], 26));
        Assert.Equal(0, counter.Winner([40, 25, 20, 15], 51));
        Assert.Equal(0, counter.Winner([45, 41, 14, 0], 51));
        Assert.Equal(2, counter.Winner([0, 0, 62, 38], 80));
        var unused = new CandidateRemainders(nominees);
        unused.Record([60, 30, 10, 0], 0);
        unused.Record([10, 35, 5, 0], 1);
        var votes = new Dictionary<string, long>
        {
            [nominees[0].Id] = 80,
            [nominees[1].Id] = 100,
            [nominees[2].Id] = 20
        };
        unused.Close(votes);
        Assert.Equal(20, unused.Lost[nominees[0].Id], 8);
        Assert.Equal(30, unused.Lost[nominees[1].Id], 8);
        Assert.Equal(20, unused.Lost[nominees[2].Id], 8);
        Assert.DoesNotContain(nominees[3].Id, unused.Lost);
        unused.Close(votes);
        Assert.Equal(70, unused.Lost.Values.Sum(), 8);
    }

    [Theory]
    [InlineData(269, 81, 3, 1, -31, -19)]
    [InlineData(240, 66, 2, 0, 40, 66)]
    [InlineData(241, 67, 2, 1, 41, -33)]
    public void TerritorialListsSettleSignedRemaindersAndUnfilledSeats(int a, int b, int seatsA, int seatsB,
        int creditA, int creditB)
    {
        var seats = new Dictionary<string, int>();
        var credits = new Dictionary<string, double>();
        var used = TerritorialLists.Regional(new() { ["a"] = a, ["b"] = b }, 500, 4, seats, credits);
        Assert.Equal(seatsA + seatsB, used);
        Assert.Equal(seatsA, seats["a"]);
        Assert.Equal(seatsB, seats.GetValueOrDefault("b"));
        Assert.Equal(creditA, credits["a"]);
        Assert.Equal(creditB, credits["b"]);
        var carried = TerritorialLists.Regional(new() { ["a"] = 20, ["b"] = 60 }, 80, 0, seats, credits);
        Assert.Equal(0, carried);
        Assert.Equal(creditA + 20, credits["a"]);
        Assert.Equal(creditB + 60, credits["b"]);
    }

    [Fact]
    public void TerritorialListsNeverCreateExtraSeatsAtExactQuotas()
    {
        var seats = new Dictionary<string, int>();
        var credits = new Dictionary<string, double>();
        var used = TerritorialLists.Regional(new() { ["a"] = 30, ["b"] = 30, ["c"] = 30 }, 90, 2, seats, credits);
        Assert.Equal(2, used);
        Assert.Equal(30, credits["c"]);
        Assert.Equal(2, seats.Values.Sum());
        seats.Clear();
        credits.Clear();
        // Exactly two thirds of the quota of 30 is not enough.
        Assert.Equal(0, TerritorialLists.Regional(new() { ["a"] = 20 }, 90, 2, seats, credits));
        Assert.Equal(20, credits["a"]);
    }
}
