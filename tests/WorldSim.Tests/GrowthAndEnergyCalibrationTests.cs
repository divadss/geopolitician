using System.Collections.Immutable;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed class GrowthAndEnergyCalibrationTests
{
    [Fact]
    public void ExperimentalChannelsAreDisabledByDefaultAndIndependentlyTunable()
    {
        var baseline = CalibrationParameters.Default;
        Assert.Equal(0, baseline.FieldAppraisal);
        Assert.Equal(0, baseline.GridPlanning);
        Assert.Equal(0, baseline.ManufacturingLearning);
        var oil = CalibrationParameters.Read("""{"FieldAppraisal":0.8}""");
        Assert.Equal(baseline with { FieldAppraisal = .8 }, oil);
        Assert.Equal(0, FieldDevelopment.Appraisal(10, 100, 1, 1, 120, baseline.FieldAppraisal));
        Assert.True(FieldDevelopment.Appraisal(10, 100, 1, 1, 120, oil.FieldAppraisal) > 0);
    }

    [Fact]
    public void AppraisalRequiresProvenReservesAndItsContributionTapersOff()
    {
        static double Addition(double reserves, int month = 120, double effort = 1, double production = 1) =>
            FieldDevelopment.Appraisal(production, reserves, effort, 1, month, .80);

        Assert.Equal(0, Addition(0));
        Assert.Equal(0, Addition(12, production: 0));
        Assert.Equal(0, Addition(12, effort: 0));
        Assert.Equal(0, Addition(12, month: 60));
        Assert.Equal(0, Addition(240));
        Assert.True(Addition(96) > Addition(168));
        Assert.Equal(.5 * Addition(96), Addition(96, effort: .5), 10);
        Assert.Equal(2 * Addition(120), Addition(240, production: 2), 10);
        Assert.True(Addition(96, month: 72) < Addition(96));
        Assert.True(Addition(96, month: 600) < Addition(96));
    }

    [Fact]
    public void WindAndSolarShareAPipelineThatGrowsWithGridExperience()
    {
        static double Room(double committed, int years = 10, double technology = 1, double shortage = 0) =>
            PowerMarket.ConnectionRoom(100, committed, years, technology, .45, shortage);

        Assert.Equal(0, PowerMarket.ConnectionRoom(0, 0, 10, 1, .45, 0));
        Assert.Equal(0, Room(Room(0)));
        Assert.Equal(0, Room(10));
        Assert.Equal(Room(0) / 2, Room(Room(0) / 2), 10);
        Assert.True(Room(0, 20) > Room(0));
        Assert.True(Room(0, technology: 1.5) > Room(0));
        Assert.True(Room(0, shortage: .5) > Room(0));
        Assert.Equal(Room(0, 30), Room(0, 80));
        Assert.Equal(8.4, Room(0, 80, 4, 1), 10);
    }

    [Fact]
    public void ManufacturingLearningRequiresWorkingInputsAndFadesWithConvergence()
    {
        static double Return(string group, double output = 1.2, double supply = 1, double share = .16, double stress = 0)
        {
            var point = new EconomicPoint(default, output, 1, 1, 1, 1, 1, 1, 1, 1) { EmployedPeople = 12000 };
            var year = Enumerable.Repeat(point, 12).ToImmutableArray();
            return DevelopmentModel.ProductivityAdjustment(group, year, 12000, 1, 12000, share, 1, supply, stress, manufacturingLearning: .035);
        }

        Assert.True(Return("industrializing") > Return("islands"));
        Assert.Equal(0, Return("industrializing", supply: 0));
        Assert.Equal(0, Return("industrializing", share: .08));
        Assert.Equal(0, Return("industrializing", stress: 1));
        Assert.Equal(Return("islands", 3), Return("industrializing", 3), 10);
    }
}
