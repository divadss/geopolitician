using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Theory]
    [InlineData("DZA")]
    [InlineData("FRA")]
    public void LegislativeDeadlockBelongsToTheChamberButUnfundedServicesSurviveAnElection(string id)
    {
        var c = RegimeCountry(id);
        var order = c.Institutions!.Government!;
        var on = order.Reviewed.AddMonths(1);
        var elected = on.AddDays(-12);
        var dissolved = elected.AddMonths(-2);
        var prior = new LegislativeCrisis(18, 8, "Shutdown", dissolved, elected.AddDays(-1));
        var g = order with
        {
            Influence = null,
            Charter = order.Charter! with { Articles = new(AppropriationMonths: 1) },
            Legislature = prior
        };
        var first = c.Assembly! with
        {
            Election = elected,
            Caretaker = true,
            ConfidenceLostOn = null,
            Pending = null,
            Formation = null
        };
        var current = c with
        {
            Politics = c.Politics! with { Congress = null, PartiesDetail = null, Bills = [] },
            ElectionCycle = null,
            Assembly = first
        };
        Assert.Equal(0, LegislativeConsent.PriorStall(first, g, on));
        Assert.Equal(18, LegislativeConsent.PriorStall(first with { Election = on.AddYears(-2) }, g, on));
        var review = LegislativeConsent.Track(current, g, on, 1);
        Assert.Equal(1, review.StalledMonths);
        Assert.Equal(9, review.BudgetMonths);
        Assert.Equal("Shutdown", review.Appropriations);
        Assert.Null(review.LastRejection);
        Assert.Equal(dissolved, review.Dissolved);

        // Exercise the regular monthly decision with a draw that would
        // dissolve an eligible chamber in its sixth month of deadlock.
        var rules = g.Charter! with
        {
            Articles = new(Dissolution: DissolutionRule.Discretionary, DissolutionInterval: 0,
                Impeachment: false, AppropriationMonths: 1)
        };
        var seed = Enumerable.Range(1, 1000)
            .First(s => RandomEventCalendar.Sample(s, on, "constitution/dissolution", id) < .05);
        CountryState Chamber(DateOnly poll) => WithOrder(current with
        {
            ElectionCycle = new(poll, 4),
            NextElection = on.AddYears(2),
            Assembly = first with { Election = poll, Premier = null, Nomination = null }
        }, g with { Charter = rules, Cooldown = 3 });
        var fresh = Chamber(elected);
        Assert.True(LegislativeConsent.MayDissolve(fresh, on, false));
        var after = ReviewOrder(fresh, new(Army: false), seed);
        Assert.Equal(1, after.Institutions!.Government!.Legislature!.StalledMonths);
        Assert.Null(after.ElectionCycle!.EarlyElectionCalledOn);
        Assert.Equal(fresh.NextElection, after.NextElection);
        var existing = ReviewOrder(Chamber(on.AddMonths(-5)), new(Army: false), seed);
        Assert.Equal(6, existing.Institutions!.Government!.Legislature!.StalledMonths);
        Assert.Equal(on, existing.ElectionCycle!.EarlyElectionCalledOn);

        // A genuine new impasse can reach the normal dissolution threshold.
        for (var month = 1; month <= 5; month++)
            review = LegislativeConsent.Track(current, g with { Legislature = review }, on.AddMonths(month), 1);
        Assert.Equal(6, review.StalledMonths);
        Assert.Equal(14, review.BudgetMonths);
        var agreement = current with { Assembly = first with { Caretaker = false } };
        var resolved = LegislativeConsent.Track(agreement, g with { Legislature = review }, on.AddMonths(6), 1);
        Assert.Equal(0, resolved.StalledMonths);
        Assert.Equal(0, resolved.BudgetMonths);
        Assert.Null(resolved.Dispute);
        Assert.Equal("Funded", resolved.Appropriations);
    }
}
