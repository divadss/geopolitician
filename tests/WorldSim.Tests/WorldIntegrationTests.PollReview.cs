using System.Collections.Immutable;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void CurrentInstitutionsAndWorldSeedDetermineReviewEvenAfterReplacement(bool replacement)
    {
        var crisis = Crisis();
        var original = Scenario.Countries.Single(d => d.Id == crisis.Id);
        var definition = original with
        {
            ModeledPolitics = false,
            Assembly = replacement ? null : original.Assembly! with { PollReviews = null }
        };
        var order = crisis.Institutions!.Government! with
        {
            Authority = RegimeState.Civil,
            NewConstitution = replacement,
            Level = RegimeState.Electoral,
            System = RegimeState.Parliamentary,
            Charter = new(ExecutiveModel.Parliamentary, HeadSelection.Parliament, 14),
            PartyTerms = 1
        };
        var poll = new DateOnly(2002, 8, 7);
        var state = WithOrder(crisis, order) with { NextElection = poll };
        var seeds = Enumerable.Range(1, 1000);
        var contested = seeds.First(seed => RandomEventCalendar.Sample(seed, poll, "poll-review", state.Id) < .15);
        var regular = seeds.First(seed => RandomEventCalendar.Sample(seed, poll, "poll-review", state.Id) >= .15);
        Assert.True(CivicContinuity.ReviewPoll(state, definition, poll, contested));
        Assert.False(CivicContinuity.ReviewPoll(WithOrder(state, order with { Level = RegimeState.Closed }), original, poll, contested));
        Assert.False(CivicContinuity.ReviewPoll(WithOrder(state, order with { Authority = RegimeState.Junta }), original, poll, contested));
        var regularVote = ElectionCalendar.Advance(state, definition, poll, seed: regular);
        Assert.False(regularVote.Assembly!.Provisional);
        Assert.Null(regularVote.ElectionCycle!.ReviewOn);

        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var vote = ElectionCalendar.Advance(state, definition, poll, events, seed: contested);
        Assert.True(vote.Assembly!.Provisional);
        Assert.Null(vote.Assembly.Pending);
        Assert.Null(vote.LegislativeWinner);
        Assert.Equal(state.GovernmentTerm, vote.GovernmentTerm);
        var review = poll.AddDays(7);
        var loaded = ElectionCalendar.Restore(vote, definition, poll.AddDays(3), null);
        Assert.Equal(review, loaded.ElectionCycle!.ReviewOn);
        Assert.True(ElectionCalendar.IsDue(loaded, definition, review));
        var annulled = ElectionCalendar.Advance(loaded, definition, review, events, seed: contested);
        var rerun = review.AddDays(60);
        Assert.Equal(rerun, annulled.NextElection);
        // Even a second draw below the threshold cannot loop the review.
        var second = seeds.First(seed => RandomEventCalendar.Sample(seed, rerun, "poll-review", state.Id) < .15);
        var elected = ElectionCalendar.Advance(annulled, definition, rerun, events, seed: second);
        Assert.False(elected.Assembly!.Provisional);
        Assert.NotNull(elected.LegislativeWinner);
        Assert.Null(elected.ElectionCycle!.ReviewOn);
        var type = replacement ? "constitutional_poll" : "general_election";
        var firstVote = Assert.Single(events, e => e.Type == type && e.Date == poll);
        var verdict = Assert.Single(events, e => e.Type == "poll_annulled");
        var secondVote = Assert.Single(events, e => e.Type == type && e.Date == rerun);
        Assert.Equal(firstVote.Id, verdict.CauseId);
        Assert.Equal(verdict.Id, secondVote.CauseId);
    }

    [Fact]
    public void ANewLegislatureCanBeSuspendedAndReplacedWithoutAnOpeningChamber()
    {
        var crisis = Crisis();
        var definition = Scenario.Countries.Single(d => d.Id == crisis.Id) with { ModeledPolitics = false, Assembly = null };
        var day = February.Value.Date;
        var state = WithOrder(crisis, crisis.Institutions!.Government! with
        {
            NewConstitution = true,
            Authority = RegimeState.Civil,
            Level = RegimeState.Electoral,
            System = RegimeState.Parliamentary
        }) with
        {
            Assembly = crisis.Assembly! with { Election = day.AddYears(-2), Pending = null },
            NextElection = day.AddYears(2)
        };
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var paused = ElectionCalendar.Advance(state, definition, day, events);
        Assert.Null(paused.Assembly);
        Assert.Equal(day.AddDays(90), paused.NextElection);
        var renewed = ElectionCalendar.Advance(paused, definition, paused.NextElection, events);
        Assert.NotNull(renewed.Assembly);
        Assert.False(renewed.Assembly.Provisional);
        Assert.Null(renewed.ElectionCycle!.SuspendedOn);
        var cause = Assert.Single(events, e => e.Type == "legislature_suspended");
        Assert.Equal(cause.Id, Assert.Single(events, e => e.Type == "legislature_replaced").CauseId);
    }

    [Fact]
    public void SustainedCourtFailureCanTriggerPollReviewInAnInitiallyHighTrustCountry()
    {
        var crisis = Crisis();
        var source = Scenario.Countries.Single(c => c.Id == crisis.Id);
        var opening = (source.Opening ?? OpeningStatistics.Default) with { GovernmentSupport = 60 };
        var assembly = source.Assembly! with { PollReviews = null };
        var definition = source with { Opening = opening, Assembly = assembly };
        var model = new PublicSafetyModel(definition, [], definition.Regions.ToDictionary(r => r.Id, r => r.Population));
        var population = definition.Regions.Sum(r => r.Population);
        var safety = model.Create();
        var poll = Enumerable.Range(0, 365).Select(i => Scenario.Start.AddYears(1).AddDays(i))
            .First(date => RandomEventCalendar.Sample(0, date, "poll-review", crisis.Id) < .15);
        Assert.False(CivicContinuity.ReviewPoll(crisis with { Safety = safety }, definition, poll));

        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        for (var month = 0; month < 10; month++)
        {
            safety = model.Settle(safety, Scenario.Start.AddMonths(month), opening.PurchasingPower, 0, null, events, population);
            if (month == 0) Assert.False(CivicContinuity.ReviewPoll(crisis with { Safety = safety }, definition, poll));
        }

        var failed = crisis with { Safety = safety };
        Assert.True(safety.CourtTrust > 40);
        Assert.True(CivicContinuity.ReviewPoll(failed, definition, poll));
        var scheduled = definition with
        {
            Assembly = assembly with
            {
                PollReviews = [new(poll, poll.AddDays(7), poll.AddDays(67), "Catalog review")]
            }
        };
        Assert.False(CivicContinuity.ReviewPoll(failed, scheduled, poll));
    }
}
