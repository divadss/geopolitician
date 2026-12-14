using WorldSim.Core;
using WorldSim.Data;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed class DemographicCalibrationTests
{
    [Fact]
    public void WorldOpeningProfilesRetainHistoricalSharesAndReconcileAfterJanuary()
    {
        var scenario = ScenarioLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "scenarios", "00-world.json"));
        var engine = new WorldEngine(scenario);
        var world = engine.Create();
        while (world.Date < scenario.Start.AddMonths(1)) world = engine.Advance(world, true);

        Assert.Equal(198, world.Countries.Length);
        foreach (var country in world.Countries)
        {
            var report = Assert.IsType<Development>(country.Development);
            var age = report.Ages;
            var bands = age.Bands!.Value;
            Assert.Equal(18, bands.Length);
            Assert.All(bands, value => Assert.True(double.IsFinite(value) && value >= 0));
            Assert.Equal(report.Observation.Population, age.Children + age.WorkingAge + age.Seniors);
            Assert.Equal((double)report.Observation.Population, bands.Sum(), 5);
            Assert.Equal(1, age.InitialChildShare + age.InitialWorkingShare + age.InitialSeniorShare, 12);
        }

        AgeStructure Ages(string id) => world.Countries.Single(c => c.Id == id).Development!.Ages;
        // Eurostat, including both parts of the opening federation.
        Assert.Equal(1_707_205d / 10_278_098, Ages("CZE").InitialChildShare, 12);
        Assert.Equal(615_187d / 5_398_657, Ages("SVK").InitialSeniorShare, 12);
        Assert.Equal(1_374_971d / 8_131_104, Ages("SRB").InitialChildShare, 12);
        // Adjacent July estimates, with South Sudan included and Kosovo separate.
        Assert.Equal(15_296_113.5 / 33_375_627, Ages("SDN").InitialChildShare, 12);
        Assert.Equal(650_549 / 1_837_010.5, Ages("KOS").InitialChildShare, 12);
        Assert.Equal(21_772_786d / 126_914_677, Ages("JPN").InitialSeniorShare, 12);

        double Size(string id) => world.Regions.Single(r => r.Id == id).District!.HouseholdSize;
        var senegal = scenario.Countries.Single(c => c.Id == "SEN").Regions[0].Id;
        // January's rent and demographic adjustments move the survey mean only gradually.
        Assert.InRange(Size(senegal), 9.40, 9.42);
        Assert.InRange(Size("JP-13"), 2.66, 2.68);
        Assert.InRange(Size("SD-GZ"), 5.94, 5.96);
        Assert.InRange(Size("SS-BN"), 5.55, 5.57);
        Assert.InRange(Size("PRI"), 2.97, 2.99);
        Assert.InRange(Size("BMU"), 2.46, 2.48);
    }

    [Fact]
    public void ObservedNetInflowAlreadyIncludesOrdinaryVisaRestrictions()
    {
        static long Limit(double entry, bool observed, double employment = .95) =>
            MigrationMarket.AdmissionLimit(1_200_000, .03, employment, 50, 0, entry, observed);
        Assert.True(Limit(.64, true) >= 3000);
        Assert.True(Limit(.64, true) < Limit(0, true));
        Assert.True(Limit(.64, false) < 1000);
        Assert.True(Limit(.64, true, .6) < Limit(.64, true));
        Assert.True(Limit(.85, true) < Limit(.64, true));
        Assert.Equal(0, Limit(1, true));
    }

    [Fact]
    public void HistoricalMigrationWaveDoesNotBecomeAPermanentQuota()
    {
        HistoricalYearCalibration[] records =
        [
            new(2000, NetMigration: 4000), new(2001, NetMigration: 6000), new(2002, NetMigration: 5000)
        ];
        Assert.Equal(5000, MigrationMarket.AnnualBalance(records, 2005, 100000, true));
        Assert.Equal(4800, MigrationMarket.AnnualBalance(records, 2006, 100000, true));
        Assert.Equal(5000, MigrationMarket.AnnualBalance(records, 2025, 100000, false));
        Assert.InRange(MigrationMarket.AnnualBalance(records, 2025, 100000, true)!.Value, 2000, 2500);
    }

    [Theory]
    [InlineData(-40000, -18800)]
    [InlineData(-15000, -14100)]
    [InlineData(25000, 23500)]
    [InlineData(75000, 37600)]
    public void MigrationPersistsWithinBoundsAndFadesFasterAfterFiveYears(int opening, int firstEstimate)
    {
        HistoricalYearCalibration[] records = [new(2000, NetMigration: opening)];
        int Balance(int year) => MigrationMarket.AnnualBalance(records, year, 1_000_000, true)!.Value;
        Assert.Equal(opening, Balance(2000));
        Assert.Equal(firstEstimate, Balance(2001));
        Assert.True(Math.Abs(Balance(2005)) < Math.Abs(firstEstimate));
        Assert.InRange(Math.Abs(Balance(2006) / (double)Balance(2005)), .7999, .8001);
        Assert.Equal(0, Balance(2100));
        Assert.Null(MigrationMarket.AnnualBalance(records, 2001, 1_000_000, false));
    }

    [Fact]
    public void MissingYearsDoNotReadFutureMigrationOrDelayTheExtrapolation()
    {
        HistoricalYearCalibration[] records =
        [
            new(2000, NetMigration: 5000), new(2001, Inflation: .08),
            new(2002, NetMigration: -90000), new(2003, NetMigration: 10000)
        ];
        Assert.Null(MigrationMarket.AnnualBalance(records, 1999, 1_000_000, true));
        Assert.Equal(4700, MigrationMarket.AnnualBalance(records, 2001, 1_000_000, true));
        Assert.Equal(-90000, MigrationMarket.AnnualBalance(records, 2002, 1_000_000, true));
        Assert.Equal(-25000, MigrationMarket.AnnualBalance(records, 2004, 1_000_000, true));
    }

    [Fact]
    public void EarlyFertilityAdjustmentRequiresBothOpeningRatesAndRespectsMortality()
    {
        var opening = new HistoricalYearCalibration(2000, .030, .006);
        double Adjustment(HistoricalYearCalibration? row) => PopulationDynamics.EarlyFertilityAdjustment(row, 1);
        Assert.Equal(0, Adjustment(null));
        Assert.Equal(0, Adjustment(opening with { DeathRate = null }));
        Assert.Equal(0, Adjustment(opening with { BirthRate = .010 }));
        Assert.Equal(0, Adjustment(opening with { DeathRate = .016 }));
        Assert.Equal(.075, Adjustment(opening), 8);
        Assert.InRange(Adjustment(opening with { DeathRate = .011 }), .0374, .0376);
        Assert.True(PopulationDynamics.EarlyFertilityAdjustment(opening, .5) < Adjustment(opening));
    }
}
