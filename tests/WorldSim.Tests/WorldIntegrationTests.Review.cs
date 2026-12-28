using WorldSim.Core;
using WorldSim.Server;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void BudgetReasonsShowTheAmountWithoutTheLegislativeCitation()
    {
        var records = Scenario.Security!.Defense.SelectMany(d => d.BudgetRevisions ?? []).ToArray();
        Assert.NotEmpty(records);
        foreach (var record in records)
        {
            var label = HistoricalViews.BudgetReason(record.Reason);
            Assert.DoesNotContain("Annex", label);
            Assert.DoesNotContain("Act ", label);
            Assert.DoesNotContain("simulation", label);
            if (record.Reason.Contains(" million", StringComparison.Ordinal))
            {
                var amount = System.Text.RegularExpressions.Regex.Match(record.Reason, @"[A-Z]{3} [\d,.]+ million");
                Assert.True(amount.Success);
                Assert.Contains(amount.Value, label);
            }
        }
        const string current = "Increase in personnel costs";
        Assert.Equal(current, HistoricalViews.BudgetReason(current));
    }

    [Fact]
    public void MigrationAndRelocationsArePairedByProfileAndIndustry()
    {
        var world = February.Value;
        var profiles = world.Countries.Select(c => c.Progress?.Mobility).OfType<MigrationProfile>().ToArray();
        var zero = new Movement(0, 0, 0, 0, 0);
        var arrivals = profiles.Aggregate(zero, (total, x) => total + x.Arrivals);
        Assert.True(arrivals.People > 0);
        Assert.Equal(arrivals, profiles.Aggregate(zero, (total, x) => total + x.Departures));
        var reviews = world.Countries.Select(c => c.Progress?.Review).OfType<NationalReview>().ToArray();
        Assert.NotEmpty(reviews);
        foreach (var review in reviews)
        {
            Assert.Null(review.Annual);
            Assert.Equal(1, review.Period.Months);
            Assert.Equal(review.Period.Investment, review.Industries.Sum(i => i.Inflow), 6);
        }
        var industries = reviews.SelectMany(x => x.Industries).ToArray();
        foreach (var sector in industries.GroupBy(i => i.Sector))
            Assert.Equal(sector.Sum(i => i.RelocatedOut), sector.Sum(i => i.RelocatedIn), 7);
    }

    [Fact]
    public void ForeignFactoriesTransferKnowledgeAndRelocateOnlyPaidMobileCapacity()
    {
        var world = February.Value;
        var home = world.Countries.Single(x => x.Id == "USA");
        var host = world.Countries.Single(x => x.Id == "IND");
        CountryState SetPayment(CountryState c, double paid) => c with
        {
            Progress = c.Progress! with
            {
                Review = null,
                Finance = c.Progress.Finance with { Investors = [new(home.Id, paid, paid, 0, 0, 0)] }
            }
        };
        home = SetPayment(home, 0);
        var paid = SetPayment(host, 100);
        var sample = world with { Countries = [home, paid] };
        var book = IndustrialCapital.Allocate(sample, sample.Countries.ToDictionary(c => c.Id));
        var incoming = book[paid.Id];
        Assert.Equal(100, incoming.Sum(i => i.Capital), 7);
        Assert.True(incoming.Sum(i => i.Transfer) > 0);
        var moved = incoming.Sum(i => i.RelocatedIn);
        Assert.InRange(moved, .000001, 35);
        Assert.Equal(moved, book[home.Id].Sum(i => i.RelocatedOut), 7);
        foreach (var item in incoming)
            Assert.InRange(item.RelocatedIn, 0, item.Inflow);
        var empty = sample with { Countries = [home, SetPayment(host, 0)] };
        var none = IndustrialCapital.Allocate(empty, empty.Countries.ToDictionary(c => c.Id));
        Assert.All(none[host.Id], item => Assert.Equal(0, item.Transfer + item.RelocatedIn + item.Capital));
    }

    [Fact]
    public void ForcedMovementIncludesMoreDependentsAndPreservesTheNumberOfPeople()
    {
        var origin = February.Value.Countries.Single(x => x.Id == "UGA");
        var host = February.Value.Countries.Single(x => x.Id == "USA");
        var ordinary = PopulationDynamics.Migrants(origin, host, 10000, false);
        var forced = PopulationDynamics.Migrants(origin, host, 10000, true);
        Assert.Equal(10000L, ordinary.People);
        Assert.Equal(ordinary.People, forced.People);
        Assert.True(forced.Children > ordinary.Children);
        Assert.True(forced.Seniors > ordinary.Seniors);
        Assert.InRange(forced.Educated, 0, forced.Working);
        Assert.InRange(ordinary.Educated, 0, ordinary.Working);
    }

    [Fact]
    public void LongTermObjectivesSurvivePolicyChangesButImplementationTakesTime()
    {
        var c = February.Value.Countries.Single(x => x.Id == "IND");
        var course = c.Progress!.Course! with { Priority = "Industry" };
        var day = February.Value.Date;
        var start = NationalReviewModel.Plan(c, course, null, day);
        var early = NationalReviewModel.Plan(c, course, start, day.AddMonths(11));
        Assert.Equal(0, early.Implementation);
        var active = NationalReviewModel.Plan(c, course, early, day.AddMonths(12));
        Assert.True(active.Implementation > 0);
        var reform = course with { Priority = "Solvency" };
        var next = NationalReviewModel.Plan(c, reform, active, day.AddMonths(13));
        Assert.Equal("Industry", next.Goal);
        Assert.Equal(0, next.Implementation);
        Assert.True(next.Legacy > 0);
        Assert.Equal("Solvency", NationalReviewModel.Plan(c, reform, next, day.AddMonths(120)).Goal);
    }

    [Fact]
    public void YearTotalsDoNotLeakAcrossTheCalendarBoundary()
    {
        var c = February.Value.Countries.Single(x => x.Id == "CHN");
        var review = c.Progress!.Review!;
        var month = review.Period;
        var day = February.Value.Date;
        for (var i = 1; i < 12; i++)
            review = review with { Period = NationalReviewModel.Year(c, review, day.AddMonths(i), i >= 9) };
        Assert.Equal(12, review.Period.Months);
        Assert.Equal(3, review.Period.WarMonths);
        Assert.Equal(12 * month.Output, review.Period.Output, 5);
        Assert.Equal(month.Employment, review.Period.Employment, 8);
        var january = NationalReviewModel.Year(c, review, day.AddMonths(12), false);
        Assert.Equal(1, january.Months);
        Assert.Equal(month.Births, january.Births);
        Assert.Equal(month.Year + 1, january.Year);
    }

    [Fact]
    public void AnEnemyCannotRetainInfluenceThroughEarlierTradeOrAid()
    {
        var countries = February.Value.Countries.ToDictionary(c => c.Id);
        var c = countries["IND"];
        var partners = NationalReviewModel.Partners(c, countries, ["USA"], [("USA", 1e9)], new HashSet<string>());
        Assert.Contains(partners, x => x.Country == "USA");
        var hostile = NationalReviewModel.Partners(c, countries, ["USA"], [("USA", 1e9)],
            new HashSet<string> { BilateralDiplomacy.Key("USA", "IND") });
        Assert.DoesNotContain(hostile, x => x.Country == "USA");
    }

    [Fact]
    public void InterventionOutcomesIncludeOnlyLatestBaselineAndPublishedMilestones()
    {
        var o = February.Value.Countries[0].Development!.Observation;
        var rows = Enumerable.Range(-2, 17).Select(i => o with { Published = o.Published.AddMonths(i) }).ToArray();
        var sample = HistoricalViews.OutcomeSeries(rows, o.Published.AddDays(4));
        Assert.Equal<int>([0, 1, 3, 6, 12, 14], sample.Select(x => NationalReviewModel.Months(o.Published, x.Published)));
    }
}
