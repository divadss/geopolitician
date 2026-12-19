using WorldSim.Core;
using WorldSim.Data;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed class InvestmentCalibrationTests
{
    private static readonly OpeningDemandCalibration Demand = new(.60, .24, .03, .20);

    [Fact]
    public void CatchUpRequiresDeliveredInvestmentBeyondReplacementAndPopulationGrowth()
    {
        static double Rate(double investment, double growth) =>
            DevelopmentModel.InvestmentCatchUp(Demand, .6, investment, growth);

        Assert.Equal(0, Rate(.11, 0));
        Assert.Equal(0, Rate(.17, .02));
        Assert.True(Rate(.20, .02) > 0);
        Assert.True(Rate(.20, .02) < Rate(.20, 0));
        Assert.Equal(Rate(.20, 0), Rate(.20, -.01));
        Assert.Equal(.022, Rate(.40, 0), 10);
    }

    [Fact]
    public void CatchUpFadesAtTheProductivityFrontierAndDoesNotStackOnAnOpeningBoom()
    {
        static double Rate(double technology, OpeningDemandCalibration demand) =>
            DevelopmentModel.InvestmentCatchUp(demand, technology, .25, 0);

        Assert.True(Rate(.40, Demand) > Rate(.60, Demand));
        Assert.Equal(0, DevelopmentModel.InvestmentCatchUp(Demand, .4, .17, .02));
        Assert.Equal(0, Rate(.40, Demand with { PotentialGrowth = .065 }));
        Assert.True(Rate(.60, Demand) > Rate(.90, Demand));
        Assert.Equal(0, Rate(1, Demand));
        Assert.Equal(0, Rate(.60, Demand with { PotentialGrowth = .065 }));
        Assert.True(Rate(.60, Demand with { OpeningCycle = .04 }) < Rate(.60, Demand));
        Assert.Equal(0, Rate(.60, Demand with { OpeningCycle = .08 }));
        Assert.Equal(0, Rate(.60, Demand with { OpeningCycle = -.08 }));
    }

    [Fact]
    public void StrongPreOpeningGrowthDoesNotReceiveTheFullDemographicImpulseAgain()
    {
        var scenario = ScenarioLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "scenarios", "00-world.json"));
        // Benin and Togo both start with strong growth, fast natural increase
        // and investment below the opening capital-deepening threshold.
        foreach (var id in new[] { "BEN", "TGO" })
        {
            var country = scenario.Countries.Single(c => c.Id == id);
            var first = country.Historical!.Single(y => y.Year == scenario.Start.Year);
            var naturalGrowth = first.BirthRate!.Value - first.DeathRate!.Value;
            Assert.True(naturalGrowth > .025);
            Assert.True(country.OpeningDemand!.InvestmentShare < .20);
            Assert.InRange(country.OpeningDemand.PotentialGrowth, .05, .065);
        }
    }
}
