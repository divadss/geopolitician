using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void PriceTrendIgnoresLaterObservationsAndIsRobustToOnePriceShock()
    {
        var country = Scenario.Countries.Single(c => c.Id == "UGA");
        double Trend(double spike, double future, bool anchored = false) => MarketDynamics.PriceTrend(country with
        {
            Historical = [
                new(1999, Inflation: .80),
                new(2000, Inflation: .03),
                new(2001, Inflation: .07),
                new(2002, Inflation: .08),
                new(2003, Inflation: .04),
                new(2004, Inflation: spike),
                new(2005, Inflation: future)
            ]
        }, 2000, anchored);

        Assert.Equal(Trend(.09, .01), Trend(1, .95));
        Assert.True(Trend(1, .95, true) < Trend(1, .95));
        Assert.InRange(MarketDynamics.PriceTrend(country with { Historical = null }, 2000, false), .01, .085);
    }

    [Fact]
    public void GradualIndexationDoesNotRepriceAnEarlierBasket()
    {
        Assert.Equal(1, MarketDynamics.Indexation(.05, 0));
        Assert.Equal(Math.Pow(1.02, 10), MarketDynamics.Indexation(.02, 120), 10);
        Assert.InRange(MarketDynamics.Indexation(.06, 12), 1.02, 1.04);
        var previous = 1d;
        for (var month = 1; month <= 240; month++)
        {
            var next = MarketDynamics.Indexation(.06, month);
            Assert.InRange(Math.Pow(next / previous, 12), 1.019999, 1.060001);
            previous = next;
        }
        Assert.Equal(1.06, MarketDynamics.Indexation(.06, 240) / MarketDynamics.Indexation(.06, 228), 9);
    }

    [Fact]
    public void SpendingUsesOnlySurplusSavingsAndFallsWithRisk()
    {
        static double Extra(double savings, double jobs = .95, double stress = 0) =>
            MarketDynamics.SpendingFromSavings(savings, 100, jobs, stress);
        Assert.Equal(0, Extra(300));
        Assert.InRange(Extra(301), .00001, 1);
        Assert.True(Extra(500, .8) < Extra(500));
        Assert.True(Extra(500, stress: .4) < Extra(500));
        Assert.Equal(0, Extra(500, stress: 1));
        Assert.Equal(6, Extra(1e8));
        Assert.Equal(.25, Extra(400), 10);
        Assert.Equal(0, Extra(900, jobs: .60));
        Assert.Equal(0, MarketDynamics.SpendingFromSavings(100, 0, .95, 0));
    }

    [Fact]
    public void ProductivityCannotBeImputedFromPopulationGrowthOrJobCuts()
    {
        static EconomicPoint Point(double real, double employed) =>
            new(new(2000, 1, 1), real, 1, 1, real, 0, 0, 0, 0, 0) { EmployedPeople = employed };
        var year = Enumerable.Range(0, 12).Select(i => Point(100, 100) with { Month = new DateOnly(2000, i + 1, 1) }).ToArray();
        double? Gain(double real, double employed) => MarketDynamics.ProductivityGrowth(
            [.. year, Point(real, employed) with { Month = new(2001, 1, 1) }]);
        Assert.Null(MarketDynamics.ProductivityGrowth([.. year]));
        Assert.Null(Gain(100, 0));
        Assert.Equal(0, Gain(110, 110)!.Value, 12);
        Assert.Equal(.1, Gain(110, 100)!.Value, 12);
        Assert.Equal(.02, Gain(112.2, 110)!.Value, 12);
        Assert.Equal(-.05, Gain(95, 80)!.Value, 12);
    }

    [Fact]
    public void DomesticAppreciationNeedsGrowthAndDoesNotMaskACurrencyRun()
    {
        var full = MarketDynamics.DomesticAppreciation(.04, .03, 0);
        Assert.Equal(0, MarketDynamics.DomesticAppreciation(.04, .03, 0, 0));
        Assert.Equal(.5 * full, MarketDynamics.DomesticAppreciation(.04, .03, 0, 6), 12);
        Assert.Equal(full, MarketDynamics.DomesticAppreciation(.04, .03, 0, 180), 12);
        Assert.Equal(0, MarketDynamics.DomesticAppreciation(null, .03, 0));
        Assert.Equal(0, MarketDynamics.DomesticAppreciation(.07, null, 0));
        Assert.Equal(0, MarketDynamics.DomesticAppreciation(-.02, .08, 0));
        Assert.Equal(0, MarketDynamics.DomesticAppreciation(.04, .08, 1));
        Assert.InRange(MarketDynamics.DomesticAppreciation(.15, .95, 0), .0001, .002);
    }

    [Fact]
    public void HigherInflationErodesTheInterestAdvantageWithoutExtrapolatingCrisisRates()
    {
        Assert.Equal(.04, MarketDynamics.RealSpread(.04, .06, .02, 60));
        Assert.Equal(.04, MarketDynamics.RealSpread(.04, null, .02, 120));
        Assert.Equal(.04, MarketDynamics.RealSpread(.04, .06, null, 120));
        Assert.Equal(.04, MarketDynamics.RealSpread(.04, .02, .02, 120));
        Assert.InRange(MarketDynamics.RealSpread(.04, .06, .02, 120), 0, .039);
        Assert.True(MarketDynamics.RealSpread(.04, .01, .02, 120) > .04);
        Assert.Equal(MarketDynamics.RealSpread(.04, .15, .02, 120),
            MarketDynamics.RealSpread(.04, 1.8, .02, 120));
    }
}
