using WorldSim.Core;
using WorldSim.Data;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed class CivilCalibrationTests
{
    [Fact]
    public void PreparedWorldRetainsCivilAndFoodInputsAcrossServerRestarts()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "data", "scenarios", "00-world.json");
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var fresh = PreparedScenarios.Load(path, directory.FullName);
            var file = Assert.Single(directory.GetFiles("*.bin"));
            // A rebuild on the second load would hide a failed round trip.
            file.LastWriteTimeUtc = new DateTime(2000, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            var cached = PreparedScenarios.Load(path, directory.FullName);
            file.Refresh();
            Assert.Equal(2000, file.LastWriteTimeUtc.Year);

            Assert.Equal(fresh.Countries.SelectMany(c => c.Regions).Select(r => (r.Id, r.PopulationArea)),
                cached.Countries.SelectMany(c => c.Regions).Select(r => (r.Id, r.PopulationArea)));
            var food = Assert.IsType<FoodMarketDefinition>(fresh.FoodMarket);
            var market = Assert.IsType<FoodMarketDefinition>(cached.FoodMarket);
            Assert.Contains(food.Links, link => link.FlexibleImport);
            Assert.Equal(food.Links, market.Links);
            Assert.Equivalent(food.MaritimeGrants, market.MaritimeGrants, strict: true);
            Assert.Equivalent(food.ReliefProgrammes, market.ReliefProgrammes, strict: true);

            var original = Assert.IsType<CivilCalibration>(fresh.Civil);
            var restored = Assert.IsType<CivilCalibration>(cached.Civil);
            Assert.Equal(original.Permits, restored.Permits);
            Assert.Equal(original.Registered, restored.Registered);
            Assert.Equal(original.Japan, restored.Japan);
            Assert.Equal(original.WaterServices, restored.WaterServices);
            Assert.Equal(original.Homes, restored.Homes);
            Assert.Equal(original.Satisfaction, restored.Satisfaction);
            foreach (var (region, transit) in original.Transit)
                Assert.Equal(transit, restored.Transit[region]);
            foreach (var (country, rows) in original.VitalProfiles)
                foreach (var row in rows)
                {
                    var profile = Assert.IsType<VitalProfile>(restored.Profile(country, row.Year));
                    Assert.Equal(row.Exposure, profile.Exposure);
                    Assert.Equal(row.Mortality, profile.Mortality);
                }
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public void OpeningSurveysAndLocalServicesFeedTheJanuaryClose()
    {
        var scenario = ScenarioLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "scenarios", "00-world.json"));
        var evidence = Assert.IsType<CivilCalibration>(scenario.Civil);
        var governments = scenario.Countries.ToDictionary(c => c.Id);
        Assert.Equal(70.6, governments["CZE"].Opening!.Satisfaction, 8);
        Assert.Equal(60.3, governments["SVK"].Opening!.Satisfaction, 8);
        Assert.Equal(70.8, governments["DEU"].Opening!.Satisfaction, 8);
        Assert.Equal(60.9, governments["JPN"].Opening!.Satisfaction, 8);
        Assert.Null(evidence.Household("JPN", new(2000, 2, 1)));
        Assert.Null(evidence.Household("DEU", new(2000, 12, 1)));
        Assert.Equal(.498076923, evidence.Household("JPN", new(2000, 12, 1))!.Finances, 8);
        Assert.Equal(.486962071, evidence.Household("JPN", new(2001, 12, 1))!.Finances, 8);
        Assert.Null(evidence.Household("JPN", new(2002, 12, 1)));
        Assert.Equal(32, evidence.WaterServices.Count);
        Assert.Equal(.871, evidence.Networks("CZE", "CZ-10")!.PublicSupply!.Share, 8);
        Assert.Equal(.664, evidence.Networks("CZE", "CZ-10")!.Treated!.Share, 8);
        Assert.Null(evidence.Networks("DNK", "GRL"));
        Assert.Null(evidence.Networks("NLD", "ABW"));
        Assert.Null(evidence.Networks("SRB", "ME-01"));

        var migration = scenario.Migration!;
        var plzen = governments["CZE"].Regions.Single(r => r.Id == "CZ-32");
        Assert.Equal(plzen.Population + 8551, migration.Regions.Single(r => r.RegionId == plzen.Id).HousingCapacity);
        Assert.Equal(814185, migration.Regions.Single(r => r.RegionId == "CZ-42").HousingCapacity);
        var routes = migration.Routes.Where(r => r.Id.StartsWith("registered-", StringComparison.Ordinal)).ToArray();
        Assert.Equal(236, routes.Where(r => r.FromRegionId.StartsWith("SK-", StringComparison.Ordinal)).Sum(r => r.BaseMonthlyDemand));
        Assert.Equal(34, routes.Where(r => r.FromRegionId.StartsWith("CZ-", StringComparison.Ordinal)).Sum(r => r.BaseMonthlyDemand));
        Assert.Equal(1675, evidence.Permits[1]);
        var profiles = TransportMonth.Opening(scenario);
        var ids = scenario.Countries.SelectMany(c => c.Regions.Select(r => r.Id)).ToList();
        var prague = profiles[ids.IndexOf("CZ-10")];
        Assert.Equal(1_033_170_000L, prague.Transit![0].AnnualTrips);
        Assert.Equal(2_451d / 10_236, prague.Transit[0].FareCoverage, 8);
        Assert.True(prague.SubstitutedMileage > 0);
        Assert.Equal(0, profiles[ids.IndexOf("CZ-20")].SubstitutedMileage);

        var services = scenario.PublicServices!.Regions.ToDictionary(r => r.RegionId);
        Assert.Equal(10_576, services["SK-KI"].Education!.Demand);
        Assert.Equal((17_602 / 4d - 374) * 679 / 3_884, services["SK-KI"].Education!.StaffFte, 8);
        Assert.Equal(15_400, services["SK-BL"].Healthcare!.Demand);
        Assert.Equal(78_595, governments["SVK"].Regions.Sum(r => services[r.Id].Healthcare!.Demand));
        Assert.Equal(9_673, services["CZ-32"].Healthcare!.Demand);
        Assert.Equal(854.30, services["CZ-32"].Healthcare!.StaffFte, 6);
        Assert.Equal(26_330, services["CZ-10"].Healthcare!.FundedUnits);

        var engine = new WorldEngine(scenario);
        var opening = engine.Create();
        var initial = opening.Regions.ToDictionary(r => r.Id);
        var czechRegions = governments["CZE"].Regions;
        Assert.Equal(70.6, czechRegions.Sum(r => r.Population * initial[r.Id].Satisfaction)
            / czechRegions.Sum(r => r.Population), 8);
        Assert.Equal(plzen.Opening!.Satisfaction, initial[plzen.Id].Satisfaction, 8);
        Assert.NotEqual(initial["CZ-10"].Satisfaction, initial[plzen.Id].Satisfaction);
        var settled = engine.Advance(opening with { Date = new(2000, 1, 31) }, true);
        var regions = settled.Regions.ToDictionary(r => r.Id);
        Assert.NotNull(regions["CZ-32"].Community);
        Assert.True(regions["CZ-10"].Transport!.Activity!.CarKm > 0);
        Assert.Equal(12_439, regions["CZ-32"].PublicServices!.Healthcare!.Capacity.PhysicalUnits);
        Assert.True(regions["SK-KI"].PublicServices!.Healthcare!.TreatedLocally > 0);
        Assert.Contains(settled.Migration!.Flows, f => f.FromCountryId == "SVK" && f.ToCountryId == "CZE" && f.Moved > 0);
        Assert.Contains(settled.Migration.Flows, f => f.FromCountryId == "CZE" && f.ToCountryId == "SVK" && f.Moved > 0);
        foreach (var id in new[] { "CZE", "DEU" })
        {
            var country = settled.Countries.Single(c => c.Id == id);
            var development = country.Development!;
            // Hold the age composition of actual moves constant in both mortality scenarios.
            var mobility = Assert.IsType<MigrationProfile>(country.Progress!.Mobility);
            Assert.Equal(settled.Migration.Flows.Where(f => f.ToCountryId == id && f.FromCountryId != id)
                .Sum(f => (long)f.Moved), mobility.Arrivals.People);
            Assert.Equal(settled.Migration.Flows.Where(f => f.FromCountryId == id && f.ToCountryId != id)
                .Sum(f => (long)f.Moved), mobility.Departures.People);
            var ages = development.Ages;
            var observation = development.Observation;
            var profile = evidence.Profile(id, 2000)!;
            // The life table allocates the remaining deaths after the youngest cohort is settled.
            var rural = Assert.IsType<RuralConditions>(development.Rural);
            var risk = Assert.IsType<double>(rural.UnderFiveRisk);
            var youngest = Math.Min(observation.Deaths, (long)Math.Round(observation.Births * risk));
            Assert.Equal(youngest, rural.UnderFiveDeaths);
            var expected = PopulationDynamics.Advance(id, null, ages, observation, profile.Mortality, youngest, mobility);
            var unweighted = PopulationDynamics.Advance(id, null, ages, observation, underFive: youngest, migration: mobility);
            Assert.Equal(observation.Population, ages.Children + ages.WorkingAge + ages.Seniors);
            Assert.Equal(expected.Seniors, ages.Seniors);
            Assert.NotEqual(unweighted.Seniors, ages.Seniors);
            Assert.InRange(PopulationDynamics.BirthExposure(id, ages, observation.Population, profile), .95, 1.05);
        }
    }
}
