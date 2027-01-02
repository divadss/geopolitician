using System.Collections.Immutable;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void LegislativePollCanRenewAnAssemblyWithoutAnOpeningElectionLaw()
    {
        var c = RegimeCountry("JOR");
        var d = PoliticalOpening.Prepare(Scenario.Countries.Single(x => x.Id == c.Id), Scenario.Start);
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var vote = ElectionCalendar.Advance(c, d with { ElectionLaw = null, Assembly = d.Assembly! with { Chamber = null } },
            c.NextElection, events, seed: Scenario.EventSeed);
        Assert.Equal(c.NextElection, vote.Assembly!.Election);
        Assert.True(vote.NextElection > vote.Assembly.Election);
        Assert.Equal(c.Assembly!.Seats.Values.Sum(), vote.Assembly.Seats.Values.Sum());
        Assert.Contains(events, e => e.Type == "general_election");
    }

    [Theory]
    [InlineData("JOR", "Single non-transferable vote", 2001, 80, false)]
    [InlineData("LSO", "Plurality", 2000, 80, true)]
    [InlineData("MAR", "Plurality", 2002, 325, false)]
    [InlineData("SLE", "Largest remainder", 2001, 80, false)]
    public void RestrictedChambersCanHoldElectionsWithoutElectingTheHeadOfState(
        string id, string method, int year, int size, bool cabinet)
    {
        var c = RegimeCountry(id);
        var input = Scenario.Countries.Single(d => d.Id == id);
        var d = PoliticalOpening.Prepare(input, Scenario.Start);
        var law = d.ElectionLaw!;
        Assert.Equal("Closed autocracy", d.Regime);
        Assert.Equal(method, c.Politics!.System.Method);
        Assert.Equal(cabinet, law.FormsGovernment);
        Assert.Equal(year, c.NextElection.Year);
        Assert.Equal(law.FirstElection, c.NextElection);
        Assert.NotEqual(input.ElectionLaw!.FirstElection, c.NextElection);
        Assert.False(law.HasObservedFirstPoll);
        Assert.Equal(method, PoliticalBallots.Rules(d with { Id = "NEW" }, 27).Method);
        Assert.Equal("Non-competitive selection", PoliticalBallots.Rules(d with { ElectionLaw = null }, 27).Method);

        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var vote = ElectionCalendar.Advance(c, d, c.NextElection, events, seed: Scenario.EventSeed);
        var chamber = vote.Assembly!;
        Assert.Equal(c.NextElection, chamber.Election);
        Assert.True(vote.NextElection > chamber.Election);
        Assert.Equal(size, chamber.Seats.Values.Sum());
        Assert.False(chamber.Provisional);
        Assert.Equal(c.Politics.Regions.Length, chamber.Ballots!.Count);
        Assert.All(chamber.Ballots, b => Assert.Equal(b.Turnout, b.Votes.Values.Sum()));
        if (c.ExecutiveCycle?.NextElection == c.NextElection)
        {
            // The head and the legislature can come up for separate votes
            // on the same day. Only the presidential race needs a runoff.
            Assert.Equal(c.ExecutiveCycle.Officeholder, vote.ExecutiveCycle!.Officeholder);
            Assert.Equal(c.NextElection, vote.ExecutiveCycle.Runoff!.FirstRound);
            Assert.Equal(c.NextElection.AddDays(14), vote.ExecutiveCycle.NextElection);
            var separate = c with { ExecutiveCycle = c.ExecutiveCycle with { NextElection = c.NextElection.AddDays(90) } };
            var alone = ElectionCalendar.Advance(separate, d, c.NextElection, seed: Scenario.EventSeed);
            Assert.Equal(separate.ExecutiveCycle, alone.ExecutiveCycle);
            Assert.Equal(chamber.Seats, alone.Assembly!.Seats);
        }
        else Assert.Equal(c.ExecutiveCycle, vote.ExecutiveCycle);
        Assert.Equal(c.NationalOffice, vote.NationalOffice);
        Assert.Equal(c.ParliamentaryOffices, vote.ParliamentaryOffices);
        Assert.Equal(cabinet, chamber.Pending != null || chamber.Formation != null);
        Assert.NotEmpty(events);
        Assert.Null(ElectionField.Campaign(d, vote, chamber.Election));
        if (id == "SLE")
        {
            Assert.Equal(12, chamber.Seats["paramount-chiefs"]);
            Assert.All(chamber.Ballots, b => Assert.False(b.Votes.ContainsKey("paramount-chiefs")));
        }
    }

    [Fact]
    public void RestrictedPollNoticeAndSupportAreSeparateFromSeatsAndLaterOutcomes()
    {
        var c = RegimeCountry("LSO");
        Assert.Equal(new DateOnly(2000, 5, 13), c.NextElection);
        Assert.Equal(79, c.Assembly!.Seats["lesotho-congress-for-democracy"]);
        var parties = c.Politics!.Parties;
        Assert.InRange(parties.Single(p => p.Id == "lesotho-congress-for-democracy").Base, 55, 67);
        Assert.InRange(parties.Single(p => p.Id == "basotho-national-party").Base, 21, 29);
        Assert.Contains(parties, p => p.Id == "basutoland-congress-party" && p.Admitted && p.Base > 9);
        Assert.Contains(parties, p => p.Id == "marematlou-freedom-party" && p.Base > 0);
        Assert.Equal(2, c.Assembly.Seats.Count);
        Assert.Contains(RegimeCountry("SLE").Politics!.Parties, p => p.Id == "national-democratic-alliance");
        Assert.Contains(RegimeCountry("MAR").Politics!.Parties, p => p.Id == "movement-for-democracy");
    }

    [Fact]
    public void SingleChoiceDistrictLawTransfersToAnotherCountryAndExpiresOnReplacement()
    {
        var c = RegimeCountry("JOR");
        var life = c.Politics!;
        var d = life.WithParties(Scenario.Countries.Single(x => x.Id == c.Id));
        var map = d.Assembly!.Map!;
        var plan = map.SingleChoice!;
        var sizes = plan.Magnitudes.Values.SelectMany(x => x).ToArray();
        Assert.Equal(21, sizes.Length);
        Assert.Equal(80, sizes.Sum());
        Assert.Equal(6.55, plan.NominationsPerSeat);
        Assert.False(life.System.Preferential);
        var tally = PoliticalBallots.Count(d with { Id = "NEW" }, c.Assembly!, life, c.NextElection, false);
        Assert.Equal(80, tally.Seats.Values.Sum());
        Assert.Equal(life.Regions.Length, tally.Ballots.Count);
        Assert.All(tally.Ballots, b =>
        {
            Assert.Equal(SeatTier.SingleChoice, b.Tier);
            Assert.Equal(plan.Magnitudes[b.RegionId], b.DistrictSizes);
            Assert.Equal(b.DistrictSizes!.Sum(), b.Seats!.Values.Sum());
            Assert.Equal(b.Turnout, b.Votes.Values.Sum());
        });
        Assert.Equal(tally.Seats, PoliticalBallots.Count(d, c.Assembly!, life, c.NextElection, false).Seats);
        var changed = life with { System = life.System with { Method = "Transferable vote" } };
        Assert.Null(PreferenceBoundaries.For(d, changed, plan, 80));
        Assert.All(PoliticalBallots.Count(d, c.Assembly!, changed, c.NextElection, false).Ballots,
            b => Assert.NotEqual(SeatTier.SingleChoice, b.Tier));
        var replacement = life with { System = life.System with { Act = new(Method: "Single non-transferable vote") } };
        Assert.Null(PreferenceBoundaries.For(d, replacement, plan, 80));
        Assert.All(PoliticalBallots.Count(d, c.Assembly!, replacement, c.NextElection, false).Ballots,
            b => Assert.Null(b.DistrictSizes));
        Assert.Throws<InvalidDataException>(() => (map with { Transferable = plan }).Validate(d));
        Assert.Throws<InvalidDataException>(() =>
            (map with { SingleChoice = plan with { NominationsPerSeat = double.NaN } }).Validate(d));
    }

    [Fact]
    public void SingleChoiceUsesWholeBallotsAndNeverTransfersAWinningCandidatesSurplus()
    {
        var ballots = new double[3];
        CandidateCount.SplitVotes([5, 2, 1], ballots, 101, 8);
        Assert.Equal(101, ballots.Sum());
        Assert.All(ballots, n => Assert.True(n > 0 && n == Math.Truncate(n)));
        var seats = new int[2];
        Assert.Equal(0, CandidateCount.FillByVote([0, 0, 0, 1, 1], [70, 1, 1, 12, 10], seats, 3));
        Assert.Equal((1, 2), (seats[0], seats[1]));
        Assert.Equal(3, CandidateCount.FillByVote([0, 1], [1, 0], seats, 4));
        Assert.Equal((2, 2), (seats[0], seats[1]));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void SingleChoiceAndTransferableVotesLeaveVacanciesWhenTheElectorateIsTooSmall(bool singleChoice)
    {
        var parties = PreferenceParties(2);
        var tally = new DistrictPreferences(parties, false, null, singleChoice: singleChoice);
        var weights = new Dictionary<string, double> { [parties[0].Id] = 100 };
        var seats = tally.Count(weights, 9, "region", Scenario.Start, 100, 1, 9);
        Assert.Equal(1, seats[parties[0].Id]);
        Assert.Equal(8, seats["vacant"]);
        var again = tally.Count(weights, 9, "region", Scenario.Start, 100, 1000, 9);
        Assert.Equal(9, Assert.Single(again).Value);
    }

    [Fact]
    public void LargestRemainderRoundsOnlyUnderAnActiveWholePercentageRule()
    {
        var c = RegimeCountry("SLE");
        var rule = Scenario.Countries.Single(d => d.Id == c.Id).Charter!.Representation!;
        var system = c.Politics!.System;
        Assert.True(rule.RoundsThreshold(system));
        Assert.Equal(5, system.Threshold);
        Assert.False(rule.RoundsThreshold(system with { Act = new(Threshold: 5) }));
        Assert.False(rule.RoundsThreshold(system with { Method = "Plurality" }));
        var votes = new Dictionary<string, double> { ["a"] = 9101, ["b"] = 450, ["c"] = 449 };
        var rounded = PoliticalBallots.LargestRemainder(votes, 68, 5, true);
        Assert.Equal(68, rounded.Values.Sum());
        Assert.Equal(3, rounded["b"]);
        Assert.False(rounded.ContainsKey("c"));
        Assert.Equal(68, Assert.Single(PoliticalBallots.LargestRemainder(votes, 68, 5)).Value);
    }
}
