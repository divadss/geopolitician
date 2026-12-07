using System.Text.Json;
using Microsoft.Data.Sqlite;
using WorldSim.Application;
using WorldSim.Core;
using WorldSim.Data;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed class PublicServiceTests : IDisposable
{
    private static readonly DateOnly SchoolSettlement = new(2000, 10, 1);
    private static readonly DateOnly RoadSettlement = new(2000, 11, 1);
    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("worldsim-services-");

    [Fact]
    public void SchoolIntakeIsLimitedByStaffEvenWhenMoreClassroomsAreAvailable()
    {
        var scenario = Scenario();
        var original = Advance(scenario, SchoolSettlement);
        var expanded = WithCapacity(scenario, "LYD-01", region =>
            region with { Education = region.Education! with { PhysicalUnits = 10_500 } });
        var fundedLess = WithCapacity(scenario, "LYD-01", region =>
            region with { Education = region.Education! with { FundedUnits = 8_000 } });

        var affected = Services(original, "LYD-01").Education!;
        Assert.Equal(10_000, affected.Capacity.Demand);
        Assert.Equal(9500, affected.Capacity.PhysicalUnits);
        Assert.Equal(8800, affected.Capacity.StaffedUnits);
        Assert.Equal(8800, affected.Admitted);
        Assert.Equal(1200, affected.UnmetDemand);
        Assert.Equal(8800, Services(Advance(expanded, SchoolSettlement), "LYD-01").Education!.Admitted);
        Assert.Equal(8000, Services(Advance(fundedLess, SchoolSettlement), "LYD-01").Education!.Admitted);
    }

    [Fact]
    public void CapacityAndTransportCreateDistinctCounterfactuals()
    {
        using var store = Store();
        var runner = new WorldRunner(Scenario(), store, TimeProvider.System);
        var (schoolObserved, schoolBaseline) = Assert.Single(runner.CompareSchoolStaffing());
        Assert.Equal(SchoolSettlement, schoolObserved.Date);
        Assert.Equal(8800, Services(schoolObserved, "LYD-01").Education!.Admitted);
        Assert.Equal(9500, Services(schoolBaseline, "LYD-01").Education!.Admitted);
        Assert.Equal(Services(schoolObserved, "LYD-01").Healthcare, Services(schoolBaseline, "LYD-01").Healthcare);

        var (limited, usual) = Assert.Single(runner.CompareHealthcareAccess());
        Assert.Equal(RoadSettlement, limited.Date);
        var resident = Services(limited, "LYD-01").Healthcare!;
        var normal = Services(usual, "LYD-01").Healthcare!;
        Assert.Equal(normal.Capacity, resident.Capacity);
        Assert.Equal(9000, resident.TreatedLocally);
        Assert.Equal(100, resident.TreatedElsewhere);
        Assert.Equal(9100, resident.ResidentTreatments);
        Assert.Equal(900, resident.UnmetDemand);
        Assert.Equal(9400, normal.ResidentTreatments);
        Assert.Equal(600, normal.UnmetDemand);
        Assert.Equal(200, Services(usual, "LYD-02").Healthcare!.UnusedCapacity);
        Assert.Equal(500, Services(limited, "LYD-02").Healthcare!.UnusedCapacity);
        Assert.Equal(100, Assert.Single(limited.PublicServices!.Referrals).Capacity);
        Assert.Equal(400, Assert.Single(usual.PublicServices!.Referrals).Capacity);
        Assert.Equal(Services(limited, "LYD-01").Education, Services(usual, "LYD-01").Education);
        Assert.Equal(new DateOnly(2000, 1, 1), runner.Current.World.Date);
    }

    [Fact]
    public void CompetingReferralsDivideOnlyTheProvidersSpareCapacity()
    {
        var scenario = Scenario();
        var country = scenario.Countries[1];
        var additionalRegion = country.Regions[0] with { Id = "LYD-03" };
        var settings = scenario.PublicServices!;
        var referral = new HealthcareLink("LYD-03", "LYD-02", 400, 50);
        var expanded = scenario with
        {
            Countries = scenario.Countries.SetItem(1, country with { Regions = country.Regions.Add(additionalRegion) }),
            PublicServices = settings with
            {
                Regions = settings.Regions.Add(new("LYD-03", null, settings.Regions[0].Healthcare)),
                HealthcareLinks = settings.HealthcareLinks.Add(referral)
            }
        };
        var first = Advance(expanded, new DateOnly(2000, 2, 1));
        var reverse = Advance(expanded with
        {
            PublicServices = expanded.PublicServices! with { HealthcareLinks = [.. expanded.PublicServices.HealthcareLinks.Reverse()] }
        }, new DateOnly(2000, 2, 1));
        Assert.Equal(300, Services(first, "LYD-01").Healthcare!.TreatedElsewhere);
        Assert.Equal(300, Services(first, "LYD-03").Healthcare!.TreatedElsewhere);
        Assert.Equal(600, Services(first, "LYD-02").Healthcare!.IncomingTreatments);
        Assert.Equal(10_000, Services(first, "LYD-02").Healthcare!.CareProvided);
        Assert.Equal(0, Services(first, "LYD-02").Healthcare!.UnusedCapacity);
        Assert.Equal(Services(first, "LYD-01"), Services(reverse, "LYD-01"));
        Assert.Equal(Services(first, "LYD-03"), Services(reverse, "LYD-03"));
    }

    [Fact]
    public void ResidentAndProviderAccountsReconcileWithoutChargingThePublicBudgetTwice()
    {
        var scenario = Scenario();
        var engine = new WorldEngine(scenario);
        var world = engine.Create();
        for (var month = 0; month < 24; month++)
        {
            var next = world;
            do next = engine.Advance(next, true);
            while (next.Date.Day != 1);
            var valley = next.Regions.Single(region => region.Id == "LYD-01");
            var capital = next.Regions.Single(region => region.Id == "LYD-02");
            var reports = new[] { valley.PublicServices!.Healthcare!, capital.PublicServices!.Healthcare! };
            Assert.Equal(reports.Sum(report => report.ResidentTreatments), reports.Sum(report => report.CareProvided));
            Assert.Equal(next.PublicServices!.Referrals.Sum(route => route.Treated), reports.Sum(report => report.IncomingTreatments));
            Assert.All(reports, report => Assert.InRange(report.CareProvided, 0, report.Capacity.UsableUnits));

            var budgets = new[] { valley.Accounts!.Expenditure.GovernmentConsumption, capital.Accounts!.Expenditure.GovernmentConsumption };
            CloseEnough(budgets[0] * 0.35, reports[0].Capacity.MonthlyAppropriation);
            CloseEnough(budgets[1] * 0.37, reports[1].Capacity.MonthlyAppropriation);
            CloseEnough(budgets.Sum(), next.Countries.Single(country => country.Id == "LYD").Budget!.PublicConsumption);
            CloseEnough(valley.NominalOutput, valley.OutputExpenditure);
            if (world.Date.Month == 9)
            {
                CloseEnough(budgets[0] * 0.25, valley.PublicServices!.Education!.Capacity.MonthlyAppropriation);
            }
            world = next;
        }
    }

    [Fact]
    public void SavingAnIntakeAndARoadRestrictionPreservesTheirIndependentCauses()
    {
        using (var store = Store())
        {
            var runner = new WorldRunner(Scenario(), store, TimeProvider.System);
            while (runner.Current.World.Date < RoadSettlement)
            {
                runner.Execute(new(Guid.NewGuid(), "month", null));
            }
        }
        using var reopened = Store();
        var restored = new WorldRunner(Scenario(), reopened, TimeProvider.System);
        var world = restored.Current.World;
        Assert.Equal(RoadSettlement, world.Date);
        var report = Services(world, "LYD-01");
        Assert.Equal(8800, report.Education!.Admitted);
        Assert.Equal("teacher_shortage", restored.Event(report.Education.CauseId!)!.Type);
        Assert.Equal(100, Assert.Single(world.PublicServices!.Referrals).Treated);
        var local = restored.Event(report.Healthcare!.CauseId!)!;
        Assert.Equal("healthcare_referrals_lost", local.Type);
        Assert.Equal("healthcare_connection_restricted", restored.Event(local.CauseId!)!.Type);
        restored.Execute(new(Guid.NewGuid(), "month", null));
        Assert.Equal(400, Assert.Single(restored.Current.World.PublicServices!.Referrals).Treated);
    }

    [Fact]
    public void ImportRejectsServiceAppropriationsThatExceedTheRegionalBudget()
    {
        var broken = WithCapacity(Scenario(), "LYD-01", region =>
            region with { Education = region.Education! with { PublicBudgetShare = 0.80 } });
        var path = Path.Combine(_directory.FullName, "invalid.json");
        using (var stream = File.Create(path))
        {
            JsonSerializer.Serialize(stream, broken, ScenarioLoader.JsonOptions);
        }
        Assert.Throws<InvalidDataException>(() => ScenarioLoader.Load(path));
    }

    private SqliteRunStore Store() => new(Path.Combine(_directory.FullName, "services.db"));

    private static Scenario Scenario() =>
        ScenarioLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "fixtures", "laboratory.json"));

    private static WorldState Advance(Scenario scenario, DateOnly end)
    {
        var engine = new WorldEngine(scenario);
        var state = engine.Create();
        while (state.Date < end) state = engine.Advance(state, true);
        return state;
    }

    private static Scenario WithCapacity(Scenario scenario, string id, Func<RegionalServiceDefinition, RegionalServiceDefinition> edit)
    {
        var settings = scenario.PublicServices!;
        return scenario with
        {
            PublicServices = settings with { Regions = [.. settings.Regions.Select(region => region.RegionId == id ? edit(region) : region)] }
        };
    }

    private static RegionalPublicServices Services(WorldState state, string id) =>
        state.Regions.Single(region => region.Id == id).PublicServices!;

    private static void CloseEnough(double expected, double actual) =>
        Assert.InRange(Math.Abs(expected - actual), 0, Math.Max(1, Math.Abs(expected)) * 1e-10);

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        foreach (var file in _directory.EnumerateFiles()) file.Delete();
        _directory.Delete();
    }
}
