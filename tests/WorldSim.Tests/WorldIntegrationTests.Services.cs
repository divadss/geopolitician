using System.Collections.Immutable;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void MigrationPairsAndCountryTotalsSurviveReordering()
    {
        var world = new WorldEngine(Scenario).Create();
        var indexes = world.Regions.Index().ToDictionary(x => x.Item.Id, x => x.Index);
        MigrationState Compute(Scenario scenario, WorldState state) =>
            new MigrationMarket(scenario, scenario.Migration!, indexes).Close(state, state.Security,
                scenario.Start, scenario.Start.AddMonths(1), ImmutableArray.CreateBuilder<WorldEvent>());
        var normal = Compute(Scenario, world);
        var reordered = Compute(Scenario with { Countries = [.. Scenario.Countries.Reverse()] },
            world with { Countries = [.. world.Countries.Reverse()] });
        Assert.Contains(normal.Flows, f => f.Id.StartsWith("historical-net-", StringComparison.Ordinal));
        Assert.Equal(normal.Flows.ToArray(), reordered.Flows.ToArray());
        Assert.Equal(normal.Regions.ToArray(), reordered.Regions.ToArray());
        Assert.Equal(normal.Regions.Sum(x => x.Departures), normal.Regions.Sum(x => x.Arrivals));
        Assert.All(normal.Flows.Where(f => f.FromCountryId != f.ToCountryId).GroupBy(f => f.ToCountryId),
            group => Assert.True(group.Sum(f => (long)f.Moved) <= normal.AdmissionLimits!.GetValueOrDefault(group.Key, long.MaxValue)));
    }

    [Fact]
    public void CalibrationControlsOnlyAnnualSeriesAfterOpening()
    {
        var free = ScenarioCalibration.Apply(Scenario, "free");
        var local = ScenarioCalibration.Apply(Scenario, "no-migration");
        var natural = ScenarioCalibration.Apply(Scenario, "no-vitals");
        Assert.Same(Scenario, ScenarioCalibration.Apply(Scenario, "historical"));
        Assert.Throws<ArgumentOutOfRangeException>(() => ScenarioCalibration.Apply(Scenario, "unsupported"));
        var start = Scenario.Start.Year;
        foreach (var (index, country) in Scenario.Countries.Index())
        {
            if (country.Historical == null) continue;
            Assert.Equal(country.Historical.Where(r => r.Year <= start), free.Countries[index].Historical!);
            Assert.Equal(country.Historical.Select(r => r.Year <= start ? r : r with { NetMigration = null }),
                local.Countries[index].Historical!);
            Assert.Equal(country.Historical.Select(r => r.Year <= start ? r : r with { BirthRate = null, DeathRate = null }),
                natural.Countries[index].Historical!);
        }
    }

    [Fact]
    public void SchoolDemandIsStationaryUntilADifferentBirthYearReachesAdmissionAge()
    {
        var c = Scenario.Countries.Single(x => x.Id == "CZE");
        var region = c.Regions[0];
        var country = c with { Regions = [region], Historical = null };
        var scenario = Scenario with { Countries = [country] };
        var rules = scenario.Security! with { VitalRates = [new(region.Id, .014, .014)] };
        var recovery = new ConflictRecoveryCalendar(scenario, rules);
        var state = new SecurityState([], []);
        for (var month = 0; month < 80; month++)
            state = recovery.SettleVitalBalances(state, scenario.Start.AddMonths(month), null);
        var balance = Assert.Single(state.VitalBalances!.Value);
        Assert.Equal(balance.TotalBirths, balance.TotalOrdinaryDeaths);
        var year = scenario.Start.Year;
        Assert.Equal(1d, PublicServiceModel.IntakeScale(balance, year + 6, 1, region.Population), 10);
        Assert.Equal(1.1, PublicServiceModel.IntakeScale(balance, year + 6, 1.1, region.Population), 10);
        var larger = balance with { BirthCohorts = [new(year, 100, 1.5)] };
        Assert.Equal(1d, PublicServiceModel.IntakeScale(larger, year + 5, 1, region.Population), 10);
        Assert.Equal(1.5, PublicServiceModel.IntakeScale(larger, year + 6, 1, region.Population), 10);
        Assert.Equal(1d, PublicServiceModel.IntakeScale(larger, year + 7, 1, region.Population), 10);
    }

    [Fact]
    public void CuttingOperatingFundsReducesTreatmentsAndAdmissionsWithoutRemovingBuildings()
    {
        var world = new WorldEngine(Scenario).Create();
        var indexes = world.Regions.Index().ToDictionary(x => x.Item.Id, x => x.Index);
        var settings = Scenario.PublicServices!;
        var services = new PublicServiceModel(Scenario, settings, indexes);
        var month = new DateOnly(Scenario.Start.Year, 9, 1);
        var budgets = Scenario.Countries.SelectMany(c => c.Regions.Select(_ => c.Fiscal!.CivilPurchasesShare / .20)).ToArray();
        PublicServiceSettlement Close(double ratio) => services.Close(world, month, false, false,
            fiscalFunding: [.. budgets.Select(x => x * ratio)]);
        var full = Close(1);
        var cut = Close(.5);
        var restored = Close(1);
        Assert.True(cut.Reports.Sum(r => r!.Education?.Admitted ?? 0) < full.Reports.Sum(r => r!.Education?.Admitted ?? 0));
        Assert.True(cut.Reports.Sum(r => r!.Healthcare!.ResidentTreatments) < full.Reports.Sum(r => r!.Healthcare!.ResidentTreatments));
        Assert.All(full.Reports.Index(), row =>
            Assert.Equal(row.Item!.Healthcare!.Capacity.PhysicalUnits, cut.Reports[row.Index]!.Healthcare!.Capacity.PhysicalUnits));
        Assert.Equal(full.Reports, restored.Reports);
    }

    [Fact]
    public void PoliceAndCourtsUseRealSpendingButReportNominalFunding()
    {
        var country = Scenario.Countries.Single(c => c.Id == "CZE");
        var profile = new PublicSafetyModel(country, [], country.Regions.ToDictionary(r => r.Id, r => r.Population));
        var state = profile.Create();
        var spending = country.Fiscal!.CivilPurchasesShare * country.Regions.Sum(r => r.MonthlyOutputMillions);
        SafetyMonth Close(double nominal, double index) =>
            profile.Settle(state, Scenario.Start, country.Opening!.PurchasingPower, nominal, null,
                ImmutableArray.CreateBuilder<WorldEvent>(), country.Regions.Sum(r => r.Population),
                realPublicSpending: nominal / index).Months[0];
        var initial = Close(spending, 1);
        var maintained = Close(spending * 1.25, 1.25);
        var partial = Close(spending * Math.Pow(1.25, .6), 1.25);
        Assert.Equal(initial.PoliceCapacity, maintained.PoliceCapacity);
        Assert.Equal(initial.CourtCapacity, maintained.CourtCapacity);
        Assert.True(maintained.Funding > initial.Funding);
        Assert.True(partial.PoliceCapacity < initial.PoliceCapacity);
        Assert.True(partial.CourtCapacity < initial.CourtCapacity);
    }
}
