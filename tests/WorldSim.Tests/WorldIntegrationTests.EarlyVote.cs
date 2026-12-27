using System.Collections.Immutable;
using System.Text.Json;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Theory]
    [InlineData(EarlyVoteRule.Absolute, 120, 61)]
    [InlineData(EarlyVoteRule.TwoThirds, 460, 307)]
    [InlineData(EarlyVoteRule.ThreeFifths, 141, 85)]
    public void EarlyVoteCountsVacanciesInTheStatutoryMajority(EarlyVoteRule rule, int total, int required)
    {
        var vote = new EarlyElectionVote(Scenario.Start, rule, new(total, required - 1, 5, 12));
        Assert.False(vote.Approved);
        Assert.Equal(required, vote.Required);
        Assert.True((vote with { Votes = vote.Votes with { Yes = required } }).Approved);
        Assert.False((vote with { Votes = new(total, total, 5) }).Approved);
    }

    [Fact]
    public void EarlyVoteDistinguishesAttendanceFromAbstentions()
    {
        var vote = new EarlyElectionVote(Scenario.Start, EarlyVoteRule.Cast, new(90, 27, 16, 25));
        Assert.True(vote.Approved);
        Assert.Equal(25, vote.Required);
        Assert.Equal(30, vote.Quorum);
        Assert.Equal(46, (vote with { Rule = EarlyVoteRule.Present }).Quorum);
        Assert.False((vote with { Rule = EarlyVoteRule.Present }).Approved);
        Assert.False((vote with { Votes = new(90, 29, 0, 61) }).Approved);
        Assert.True((vote with { Votes = new(90, 16, 0, 60) }).Approved);
        Assert.False((vote with { Rule = EarlyVoteRule.Present, Votes = new(90, 45, 0, 45) }).Approved);
        Assert.True((vote with { Rule = EarlyVoteRule.Present, Votes = new(90, 24, 0, 44) }).Approved);
        Assert.Equal(vote, JsonSerializer.Deserialize<EarlyElectionVote>(JsonSerializer.Serialize(vote)));
    }

    [Theory]
    [InlineData("AUT", EarlyVoteRule.Cast)]
    [InlineData("HUN", EarlyVoteRule.Present)]
    [InlineData("ISR", EarlyVoteRule.Absolute)]
    [InlineData("HRV", EarlyVoteRule.Absolute)]
    [InlineData("LTU", EarlyVoteRule.ThreeFifths)]
    [InlineData("POL", EarlyVoteRule.TwoThirds)]
    public void EarlyVoteUsesTheCurrentCharterAndRespectsEmergencies(string id, EarlyVoteRule rule)
    {
        var c = RegimeCountry("CZE");
        var g = c.Institutions!.Government!;
        var on = g.Reviewed;
        var charter = Scenario.Countries.Single(d => d.Id == id).Charter!;
        Assert.Equal(rule, charter.Procedure.EarlyVote);
        Assert.False(LegislativeConsent.MayVoteOnTerm(c, on));
        var amended = WithOrder(c, g with { Charter = charter });
        Assert.True(LegislativeConsent.MayVoteOnTerm(amended, on));
        Assert.False(LegislativeConsent.MayVoteOnTerm(WithOrder(c, g with
        {
            Charter = charter,
            Emergency = new(EmergencyCause.Invasion, on, on.AddMonths(3))
        }), on));
        Assert.False(LegislativeConsent.MayVoteOnTerm(amended with
        {
            Assembly = amended.Assembly! with { Provisional = true }
        }, on));
        var failed = amended with
        {
            Assembly = amended.Assembly! with { EarlyVote = new(on, rule, new(100, 25)) }
        };
        Assert.False(LegislativeConsent.MayVoteOnTerm(failed, on.AddMonths(2)));
        Assert.True(LegislativeConsent.MayVoteOnTerm(failed, on.AddMonths(3)));
    }

    [Fact]
    public void EarlyVoteReducesAppetiteForAnotherCampaignButAllowsARealDeadlock()
    {
        var poll = new DateOnly(2002, 1, 1);
        var on = poll.AddMonths(6);
        var recent = PoliticalMonth.RepeatPollCost(poll, poll, on, 0);
        Assert.InRange(recent, .15, .25);
        Assert.Equal(0, PoliticalMonth.RepeatPollCost(poll, null, on, 0));
        Assert.Equal(0, PoliticalMonth.RepeatPollCost(poll, poll.AddMonths(-1), on, 0));
        Assert.Equal(0, PoliticalMonth.RepeatPollCost(poll, poll, poll.AddYears(2), 0));
        Assert.Equal(0, PoliticalMonth.RepeatPollCost(poll, poll, on, 4));
        Assert.InRange(PoliticalMonth.RepeatPollCost(poll, poll, on, 2), 0, recent);
        Assert.InRange(PoliticalMonth.RepeatPollCost(poll, poll, on.AddMonths(6), 0), 0, recent);
    }

    [Fact]
    public void EarlyVoteCanEndATermWithoutRemovingTheGovernmentByNoConfidence()
    {
        var c = RegimeCountry("CZE");
        var def = Scenario.Countries.Single(d => d.Id == c.Id);
        var g = c.Institutions!.Government!;
        var charter = g.Charter! with { Articles = g.Charter.Articles! with { EarlyVote = EarlyVoteRule.Absolute } };
        var current = c.Politics!.PartiesDetail!;
        var state = WithOrder(c, g with { Charter = charter }) with
        {
            GovernmentSupport = 8,
            NextElection = new(2004, 1, 1),
            Politics = c.Politics with
            {
                PartiesDetail = current with { Pact = current.Pact with { Months = 15, Term = c.GovernmentTerm, Disputes = 9 } }
            }
        };
        var date = new DateOnly(2001, 6, 1);
        Assert.False(LegislativeConsent.MayDissolve(state, date, false));
        var regions = February.Value.Regions.ToDictionary(r => r.Id);
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var votes = def.Regions.Select(r => (r, regions[r.Id], r.Population)).ToArray();
        for (var seed = 0; seed < 100; seed++)
        {
            events.Clear();
            var result = new PoliticalMonth(def, state, date, seed, events).Close(votes);
            if (result.Assembly?.EarlyVote is not { Approved: true } motion) continue;
            Assert.True(motion.Votes.Yes >= 101);
            Assert.Equal(200, motion.Votes.Total);
            Assert.True(result.Assembly.Caretaker);
            Assert.Null(result.Assembly.ConfidenceLostOn);
            Assert.Equal(date.AddDays(60), result.NextElection);
            Assert.Equal(date, result.ElectionCycle!.EarlyElectionCalledOn);
            Assert.False(LegislativeConsent.MayVoteOnTerm(result, date.AddMonths(1)));
            var decision = Assert.Single(events, e => e.Title == "Vote on early elections");
            Assert.Equal(decision.Id, Assert.Single(events, e => e.Type == "early_election_called").CauseId);
            var outcome = ElectionCalendar.Advance(result, def, result.NextElection, events);
            Assert.Null(outcome.Assembly!.EarlyVote);
            Assert.Null(outcome.ElectionCycle!.EarlyElectionCalledOn);
            Assert.Equal(result.NextElection, outcome.Assembly.Election);
            return;
        }
        Assert.Fail("A legal parliamentary majority never shortened its term.");
    }

    [Fact]
    public void CabinetAdviceIsDistinctFromAUnilateralDissolution()
    {
        var c = RegimeCountry("CZE");
        var g = c.Institutions!.Government!;
        var on = g.Reviewed;
        var charter = Scenario.Countries.Single(d => d.Id == "ESP").Charter!;
        var state = WithOrder(c, g with { Charter = charter });
        Assert.False(LegislativeConsent.MayDissolve(state, on, false));
        Assert.True(LegislativeConsent.MayDissolve(state, on, false, cabinet: true));
        Assert.False(LegislativeConsent.MayDissolve(state with
        {
            Assembly = state.Assembly! with { EarlyVote = new(on, EarlyVoteRule.Cast, new(200, 8)) }
        }, on, false, cabinet: true));
        Assert.Equal(on.AddDays(54), LegislativeConsent.ElectionDate(on, charter));
        Assert.Equal(on.AddDays(45), LegislativeConsent.ElectionDate(on, Scenario.Countries.Single(d => d.Id == "ISL").Charter));
        Assert.False(LegislativeConsent.MayDissolve(state with { NextElection = on.AddDays(54) }, on, false, cabinet: true));
        Assert.False(LegislativeConsent.MayDissolve(WithOrder(state, g with
        {
            Charter = charter,
            Legislature = new(0, 0, "Funded", on.AddMonths(-11))
        }), on, false, cabinet: true));
        Assert.Throws<InvalidDataException>(() =>
            (charter with { Articles = charter.Articles! with { ElectionDays = 0 } }).Validate("X"));
        Assert.Throws<InvalidDataException>(() =>
            (charter with { Articles = new(Dissolution: DissolutionRule.Fixed) { EarlyVote = EarlyVoteRule.Cast } }).Validate("X"));
    }
}
