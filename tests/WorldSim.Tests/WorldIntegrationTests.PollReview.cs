using System.Collections.Immutable;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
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
