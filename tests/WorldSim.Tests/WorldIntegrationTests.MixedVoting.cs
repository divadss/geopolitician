using System.Text.Json;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Theory]
    [InlineData("DEU", 598, 299, 3, 13)]
    [InlineData("NZL", 120, 67, 1, 0)]
    [InlineData("BOL", 130, 68, 0, 0)]
    public void MixedVotingSeparatesTwoVotesAndExpiresOnlyTheExcess(string id, int total, int direct,
        int exemption, int openingExtra)
    {
        var c = RegimeCountry(id);
        var life = c.Politics!;
        var def = life.WithParties(Scenario.Countries.Single(d => d.Id == id));
        var plan = def.Assembly!.Map!.Mixed!;
        Assert.Equal(exemption, plan.Exemption);
        Assert.Equal(openingExtra, c.Assembly!.CorrectiveSeats);
        var restored = AssemblyCalendar.Restore(c with { Assembly = c.Assembly with { CorrectiveSeats = 0 } },
            def, Scenario.Start);
        Assert.Equal(openingExtra, restored!.CorrectiveSeats);
        var elected = AssemblyCalendar.Elect(c, def, c.NextElection, null, null, 50).Assembly!;
        Assert.Equal(total, elected.OrdinarySize(null));
        var ballots = elected.Ballots!;
        Assert.Equal(life.Regions.Length, ballots.Count);
        Assert.All(ballots, b =>
        {
            Assert.Equal(b.Turnout, b.Votes.Values.Sum());
            Assert.Equal(b.Turnout, b.ListVotes!.Values.Sum());
            if (plan.Districts != null) Assert.Equal(plan.Districts[b.RegionId], b.Seats!.Values.Sum());
            if (plan.Magnitudes != null)
                Assert.Equal(plan.Magnitudes[b.RegionId], b.Seats!.Values.Sum() + b.ListSeats!.Values.Sum());
        });
        Assert.Contains(ballots, b => b.ListVotes!.Any(p => b.Votes.GetValueOrDefault(p.Key) != p.Value));
        Assert.Equal(direct, ballots.Sum(b => b.Seats!.Values.Sum()));
        foreach (var (party, held) in elected.Seats)
        {
            var local = ballots.Sum(b => b.Seats!.GetValueOrDefault(party));
            Assert.True(local <= held);
            if (plan.Districts != null)
                Assert.Equal(held, local + ballots.Sum(b => b.ListSeats!.GetValueOrDefault(party)));
        }
        var copy = JsonSerializer.Deserialize<AssemblyState>(JsonSerializer.Serialize(elected))!;
        Assert.Equal(total, copy.OrdinarySize(null));
        var next = PoliticalBallots.Count(def, copy, life, c.NextElection.AddYears(5), false);
        Assert.Equal(direct, next.Item2.Sum(b => b.Seats!.Values.Sum()));
        Assert.InRange(next.Item1.Values.Sum(), total, total + direct);
        var change = life with { System = life.System with { Act = new(Seats: 67, Districts: 20) } };
        var replacement = PoliticalBallots.Count(def, copy, change, c.NextElection.AddYears(5), false);
        Assert.Equal(67, replacement.Item1.Values.Sum());
        Assert.All(replacement.Item2, r => Assert.Equal(SeatTier.Standard, r.Tier));
    }

    private static RegionalBallot SplitBallot(string id, long a, long b, int first, int second) =>
        new(id, a + b, a + b, new Dictionary<string, long> { ["a"] = b, ["b"] = a },
            new Dictionary<string, int> { ["a"] = first, ["b"] = second })
        { ListVotes = new Dictionary<string, long> { ["a"] = a, ["b"] = b } };

    [Fact]
    public void MixedVotingReconstructsTheOpeningDelegationsFromTheOfficialListPoll()
    {
        // Electoral Commission, 1999 general election, part I. Only the
        // list votes and the constituency wins enter the allocation.
        var def = Scenario.Countries.Single(d => d.Id == "NZL");
        var votes = new Dictionary<string, long>
        {
            ["NZ24"] = 145493,
            ["NZ600"] = 159859,
            ["NZ17"] = 106560,
            ["NZ3"] = 800199,
            ["NZ9"] = 629932,
            ["NZ21"] = 87926,
            ["NZ25"] = 11065,
            ["animals"] = 3244,
            ["alcp"] = 22687,
            ["chp"] = 49154,
            ["freedom"] = 454,
            ["future"] = 23033,
            ["libertarianz"] = 5949,
            ["mgs"] = 3191,
            ["mana"] = 5190,
            ["mauri"] = 4008,
            ["nlp"] = 1712,
            ["nmp"] = 936,
            ["onenz"] = 1311,
            ["republican"] = 292,
            ["south"] = 2912,
            ["choice"] = 387
        };
        var districtWins = new Dictionary<string, int>
        {
            ["NZ600"] = 1,
            ["NZ17"] = 1,
            ["NZ3"] = 41,
            ["NZ9"] = 22,
            ["NZ21"] = 1,
            ["NZ25"] = 1
        };
        var plan = def.Assembly!.Map!.Mixed!;
        Assert.Equal(2065494, votes.Values.Sum());
        Assert.Equal(plan.Direct, districtWins.Values.Sum());
        var poll = new RegionalBallot("national", 2065494, 2065494, new Dictionary<string, long>(), districtWins)
        {
            ListVotes = votes
        };
        var actual = MixedMemberVoting.Distribute(plan, def.Charter!.Representation!.Threshold!.Value, [poll]);
        Assert.Equal(def.Assembly.Opening.Seats.OrderBy(kv => kv.Key), actual.OrderBy(kv => kv.Key));
    }

    [Fact]
    public void MixedVotingHonoursTheThresholdOrRequiredNumberOfDirectWins()
    {
        var law = new MixedDistricts(100, 50, 3, MixedDistribution.FederalRemainders);
        var below = MixedMemberVoting.Distribute(law, 5, [SplitBallot("one", 4, 96, 2, 48)]);
        Assert.Equal(2, below["a"]);
        Assert.Equal(98, below["b"]);
        var qualifies = MixedMemberVoting.Distribute(law, 5, [SplitBallot("one", 4, 96, 3, 47)]);
        Assert.Equal(4, qualifies["a"]);
        var exactly = MixedMemberVoting.Distribute(law, 5, [SplitBallot("one", 5, 95, 0, 50)]);
        Assert.Equal(5, exactly["a"]);
        var single = law with { Exemption = 1, Distribution = MixedDistribution.NationalDivisors };
        var exception = MixedMemberVoting.Distribute(single, 5, [SplitBallot("one", 4, 96, 1, 49)]);
        Assert.Equal(4, exception["a"]);
        var excess = MixedMemberVoting.Distribute(single, 5, [SplitBallot("one", 4, 96, 7, 43)]);
        Assert.Equal(7, excess["a"]);
        Assert.Equal(96, excess["b"]);
    }

    [Fact]
    public void MixedVotingKeepsFederalOverhangsAtTheLevelWhereTheyOccurred()
    {
        var law = new MixedDistricts(100, 50, 3, MixedDistribution.FederalRemainders);
        List<RegionalBallot> votes = [SplitBallot("one", 10, 40, 13, 12), SplitBallot("two", 25, 25, 5, 20)];
        var total = MixedMemberVoting.Distribute(law, 5, votes);
        Assert.Equal(38, total["a"]);
        Assert.Equal(65, total["b"]);
        Assert.Equal(0, votes[0].ListSeats!.GetValueOrDefault("a"));
        Assert.Equal(20, votes[1].ListSeats!["a"]);
        var national = MixedMemberVoting.Distribute(law with { Distribution = MixedDistribution.NationalDivisors }, 5, votes);
        Assert.Equal(35, national["a"]);
        Assert.Equal(100, national.Values.Sum());
    }

    [Fact]
    public void MixedVotingProtectsDistrictWinnersBelowAStrictNationalThresholdWithinAFixedDelegation()
    {
        var plan = new MixedDistricts(100, 50, 0, MixedDistribution.RegionalDivisors,
            Magnitudes: new Dictionary<string, int> { ["one"] = 20, ["two"] = 80 }, StrictThreshold: true);
        List<RegionalBallot> votes = [SplitBallot("one", 30, 170, 2, 8), SplitBallot("two", 0, 800, 0, 40)];
        var total = MixedMemberVoting.Distribute(plan, 3, votes);
        Assert.Equal(2, total["a"]);
        Assert.Equal(98, total["b"]);
        var ok = MixedMemberVoting.Distribute(plan with { StrictThreshold = false }, 3, votes);
        Assert.Equal(3, ok["a"]);
        Assert.Equal(97, ok["b"]);
        Assert.Equal(1, votes[0].ListSeats!["a"]);
        Assert.Equal(9, votes[0].ListSeats!["b"]);
    }

    [Fact]
    public void MixedVotingChecksRegionalMapAndTheNumberOfDirectSeats()
    {
        var def = Scenario.Countries.Single(d => d.Id == "BOL");
        var plan = def.Assembly!.Map!.Mixed!;
        var life = RegimeCountry(def.Id).Politics!;
        var moved = life.Regions.SetItem(0, life.Regions[0] with { Id = "transferred" });
        Assert.False(plan.Applies(life.System, moved, plan.Total));
        Assert.Throws<InvalidDataException>(() => new DistrictPlan(Mixed: plan with { Exemption = 70 }).Validate(def));
        Assert.Throws<InvalidDataException>(() => new DistrictPlan(Mixed: plan with { Magnitudes = null }).Validate(def));
        Assert.Throws<InvalidDataException>(() => new DistrictPlan(Mixed: plan with { Districts = null }).Validate(def));
    }

    [Fact]
    public void MixedVotingDistinguishesTheDistrictAndNationalThresholdsForAdjustmentSeats()
    {
        var c = RegimeCountry("SWE");
        var def = Scenario.Countries.Single(d => d.Id == c.Id);
        var life = c.Politics!;
        var plan = def.Assembly!.Map!.Adjustment!;
        Assert.Equal(29, life.Regions.Sum(r => plan.Subdivisions.GetValueOrDefault(r.Id)?.Length ?? 1));
        var held = PoliticalBallots.Count(def, c.Assembly!, life, c.NextElection, false);
        Assert.Equal(310, held.Item2.Sum(r => r.Seats!.Values.Sum()));
        Assert.Equal(349, held.Item1.Values.Sum());
        Assert.All(held.Item2, b => Assert.Equal(SeatTier.Adjustment, b.Tier));
        var votes = new Dictionary<string, long> { ["a"] = 12, ["b"] = 11, ["c"] = 77 };
        var allowed = new Dictionary<string, double> { ["c"] = 96000 };
        var fixedSeats = AdjustmentSeats.FixedSeats(votes, allowed, 12, 1.4, 20);
        Assert.True(fixedSeats["a"] > 0);
        Assert.False(fixedSeats.ContainsKey("b"));
        var extra = PoliticalBallots.Divide(allowed, 30, 0, sainte: true, initial: new(fixedSeats), firstDivisor: 1.4);
        Assert.Equal(fixedSeats["a"], extra["a"]);
        Assert.Equal(50, extra.Values.Sum());
        var invalid = plan with { Subdivisions = new Dictionary<string, int[]> { ["SE-AB"] = [15, 0] } };
        Assert.Throws<InvalidDataException>(() => new DistrictPlan(Adjustment: invalid).Validate(def));
    }
}
