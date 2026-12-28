using System.Text.Json;
using WorldSim.Core;
using WorldSim.Data;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed class WorldDynamicsTests
{
    private static readonly Lazy<Scenario> Earth = new(() => ScenarioLoader.Load(
        Path.Combine(AppContext.BaseDirectory, "data", "scenarios", "00-world.json")));

    [Fact]
    public void World2000ReconcilesCzechFoodShipmentsHospitalReferralsAndTourism()
    {
        var scenario = Earth.Value;
        var engine = new WorldEngine(scenario);
        var state = engine.Create();
        var route = scenario.FoodMarket!.Links.Single(link => link.FromRegionId == "CZ-20" && link.ToRegionId == "CZ-10");
        var careRoute = scenario.PublicServices!.HealthcareLinks.Single(link =>
            link.ResidenceRegionId == "CZ-20" && link.ProviderRegionId == "CZ-10");
        var delivered = 0d;
        for (var month = 1; month <= 8; month++)
        {
            var before = state;
            state = Advance(engine, state, state.Date.AddMonths(1));
            var prague = Region(state, "CZ-10");
            var bohemia = Region(state, "CZ-20");
            var food = prague.Accounts!.Food!;
            var supply = bohemia.Accounts!.Food!;
            var shipment = state.FoodMarket!.Flows.Single(flow =>
                flow.FromRegionId == route.FromRegionId && flow.ToRegionId == route.ToRegionId);
            Assert.InRange(shipment.Delivered, 0, route.MonthlyCapacity);
            Assert.Equal(state.FoodMarket.Flows.Where(flow => flow.ToRegionId == prague.Id).Sum(flow => flow.Delivered),
                food.Imports, 8);
            Assert.Equal(state.FoodMarket.Flows.Where(flow => flow.FromRegionId == bohemia.Id).Sum(flow => flow.Delivered),
                supply.Exports, 8);
            Assert.Equal(Region(before, prague.Id).FoodStock + food.Harvest + food.Imports + food.AidReceived
                - food.Exports - food.AidSent - food.Consumed - food.StorageLoss, food.ClosingStock, 8);
            Assert.Equal(Region(before, bohemia.Id).FoodStock + supply.Harvest + supply.Imports + supply.AidReceived
                - supply.Exports - supply.AidSent - supply.Consumed - supply.StorageLoss, supply.ClosingStock, 8);
            Assert.InRange(supply.StorageLoss, 0, .004 * Math.Max(0, Region(before, bohemia.Id).FoodStock - 12 * supply.Demand));
            if (month == 1) Assert.True(supply.StorageLoss > 0);
            delivered += shipment.Delivered;

            var referral = state.PublicServices!.Referrals.Single(item =>
                item.ProviderRegionId == careRoute.ProviderRegionId && item.ResidenceRegionId == careRoute.ResidenceRegionId);
            Assert.Equal(careRoute.MonthlyCapacity, referral.Treated);
            Assert.Equal(referral.Treated, prague.PublicServices!.Healthcare!.IncomingTreatments);
            Assert.Equal(referral.Treated, bohemia.PublicServices!.Healthcare!.TreatedElsewhere);

            var visit = Assert.Single(state.Tourism!.Flows, flow => flow.FromRegionId == "CZ-20" && flow.ToRegionId == "CZ-10");
            Assert.False(visit.CrossBorder);
            Assert.Equal(state.Tourism.Flows.Where(flow => flow.ToRegionId == "CZ-10").Sum(flow => flow.BedNights),
                prague.Accounts.Tourism!.BedNights);
            Assert.InRange(visit.OvernightTrips + visit.DayTrips, 1, visit.PassengerCapacity);
            Assert.InRange(visit.BedNights, 0, prague.Accounts.Tourism.AvailableBedNights);
        }
        Assert.True(delivered > 0);
    }

    [Fact]
    public void SeasonalEnergyPreservesAnnualDemandAndMonthlyEnergyBalances()
    {
        var scenario = Earth.Value;
        var engine = new WorldEngine(scenario);
        var state = engine.Create();
        var prague = scenario.Countries.SelectMany(country => country.Regions).Single(region => region.Id == "CZ-10");
        var australia = scenario.Countries.Single(country => country.Id == "AUS").Regions.MinBy(region => region.Latitude)!;
        var northernDemand = new List<double>();
        var southernDemand = new List<double>();
        for (var month = 1; month <= 12; month++)
        {
            var before = state;
            state = Advance(engine, state, state.Date.AddMonths(1));
            var pragueState = Region(state, prague.Id);
            var accounts = pragueState.Accounts!;
            northernDemand.Add(accounts.EnergyHouseholdDemand!.Value);
            southernDemand.Add(Region(state, australia.Id).Accounts!.EnergyHouseholdDemand!.Value);
            Assert.Equal(Region(before, prague.Id).EnergyStock + prague.EnergyProduction
                + pragueState.EnergyImports - pragueState.EnergyExports,
                accounts.EnergyHouseholdUse + accounts.EnergyIndustrialUse + pragueState.EnergyStock, 8);
        }
        Assert.Equal(12 * prague.EssentialEnergy, northernDemand.Sum(), 8);
        Assert.Equal(12 * australia.EssentialEnergy, southernDemand.Sum(), 8);
        Assert.True(northernDemand[0] > northernDemand[6]);
        Assert.True(southernDemand[6] > southernDemand[0]);
    }

    [Fact]
    public void NeighboringHarvestsShareWeatherAndKeepTheirHistoricalDrought()
    {
        var historical = Earth.Value;
        var scenario = historical with { ReferenceExperiment = true, HarvestWeather = historical.HarvestWeather! with { ObservedHarvests = null } };
        var engine = new WorldEngine(scenario);
        var before = Advance(engine, engine.Create(), new(2000, 8, 31));
        var observed = engine.Advance(before, true);
        var baseline = new WorldEngine(scenario with { HarvestWeather = null }).Advance(before, true);
        var favorable = Assert.Single(observed.Events, item => item.Type == "harvest_weather_gain" && item.CountryId == "CZE");
        var area = scenario.HarvestWeather!.Areas.Single(item => favorable.Id.EndsWith("/" + item.Id, StringComparison.Ordinal));
        var regions = area.RegionIds.Where(id => id.StartsWith("CZ-", StringComparison.Ordinal)).ToArray();
        Assert.True(regions.Length > 1);
        var multiplier = Region(observed, regions[0]).Accounts!.Food!.Harvest / Region(baseline, regions[0]).Accounts!.Food!.Harvest;
        foreach (var id in regions)
        {
            var region = Region(observed, id);
            Assert.Equal(favorable.Id, region.Accounts!.Food!.CauseId);
            var normalHarvest = Region(baseline, id).Accounts!.Food!.Harvest;
            Assert.Equal(normalHarvest * multiplier, region.Accounts.Food.Harvest, 8);
            Assert.True(region.Accounts.Food.Harvest > normalHarvest);
        }
        Assert.Equal(Region(baseline, "SK-BL").Accounts!.Food!.Harvest, Region(observed, "SK-BL").Accounts!.Food!.Harvest);
        var replay = new WorldEngine(scenario).Advance(before, true);
        Assert.Equal(favorable, Assert.Single(replay.Events, item => item.Id == favorable.Id));
        var nextYear = Advance(engine, observed, new(2001, 9, 1));
        Assert.Contains(nextYear.Events, item => item.Type == "harvest_weather_loss");
    }

    [Fact]
    public void OldAgePensionsReachHouseholdsAndReplaceTheGenericTransferTheyCover()
    {
        var scenario = Earth.Value;
        var engine = new WorldEngine(scenario);
        var opening = engine.Create();
        var withoutPensions = new WorldEngine(scenario with { Pensions = null });
        var observed = Advance(engine, opening, new(2000, 2, 1));
        var baseline = Advance(withoutPensions, withoutPensions.Create(), observed.Date);
        var budget = Country(observed, "CZE").Budget!;
        var calibration = Assert.Single(scenario.Pensions ?? [], item => item.CountryId == "CZE");
        Assert.Equal(calibration.OpeningBeneficiaries, budget.Pensions!.Beneficiaries);
        Assert.Equal(calibration.AnnualSpendingMillions / 12, budget.Pensions.Payments, 8);
        var pensions = 0d;
        foreach (var definition in scenario.Countries.Single(item => item.Id == "CZE").Regions)
        {
            var actual = Region(observed, definition.Id).Accounts!;
            var old = Region(baseline, definition.Id).Accounts!;
            var extra = Math.Max(0, actual.PensionPayments - definition.MonthlyOutputMillions * 0.03);
            Assert.Equal(extra, actual.Transfers - old.Transfers, 8);
            Assert.Equal(extra, actual.HouseholdIncome - old.HouseholdIncome, 8);
            pensions += actual.PensionPayments;
        }
        Assert.Equal(pensions, budget.Pensions.Payments, 8);
        Assert.Equal(budget.Revenue + budget.CustomsSettlement + budget.CompactNet + budget.DevelopmentAid + budget.EuropeanGrants - budget.EuropeanContribution - budget.PublicConsumption - budget.Transfers - budget.Interest - budget.PublicInvestment,
            budget.Balance, 8);
        Assert.True(Country(observed, "SVK").Budget!.Pensions!.Payments > 0);
    }

    [Fact]
    public void MaintenanceSpendingControlsAvailabilityAndCarriesThroughSavedMonths()
    {
        var scenario = Earth.Value;
        var engine = new WorldEngine(scenario);
        const string terminal = "kushiro-energy-terminal";
        // Schools admit in September. Fund August maintenance explicitly so
        // earlier budget arrears do not count as a missed month in this test.
        var august = Advance(engine, engine.Create(), new(2000, 8, 31));
        var funded = engine.Advance(WithRevenue(august, 1_000_000), true);
        var before = Advance(engine, funded, new(2000, 9, 30));
        Assert.Equal(1, Maintenance(before, terminal, PublicCapacityKind.Energy).Condition);
        var normal = engine.Advance(WithRevenue(before, 1_000_000), true);
        var worn = engine.Advance(WithRevenue(before, 0), true);
        Assert.Equal(0.97, Maintenance(worn, "CZ-10", PublicCapacityKind.Education).Condition, 8);
        Assert.Equal(0.97, Maintenance(worn, terminal, PublicCapacityKind.Energy).Condition, 8);
        Assert.Equal(0, Country(worn, "CZE").Budget!.PublicMaintenance);
        Assert.True(Region(worn, "CZ-10").PublicServices!.Education!.Capacity.PhysicalUnits <
            Region(normal, "CZ-10").PublicServices!.Education!.Capacity.PhysicalUnits);
        Assert.True(Region(worn, "SK-BL").PublicServices!.Healthcare!.Capacity.PhysicalUnits <
            Region(normal, "SK-BL").PublicServices!.Healthcare!.Capacity.PhysicalUnits);
        Assert.True(TerminalCapacity(worn) < TerminalCapacity(normal),
            $"The terminal had {TerminalCapacity(worn)} worn and {TerminalCapacity(normal)} funded capacity, revenue {Country(before, "JPN").Budget!.Revenue}, pensions {Country(before, "JPN").Budget!.Pensions?.Payments}");

        var serialized = JsonSerializer.Serialize(worn.PublicMaintenance, ScenarioLoader.JsonOptions);
        var restored = JsonSerializer.Deserialize<PublicMaintenanceAccount[]>(serialized, ScenarioLoader.JsonOptions)!;
        var october = Advance(engine, worn with { PublicMaintenance = [.. restored] }, new(2000, 10, 31));
        var repaired = engine.Advance(WithRevenue(october, 1_000_000), true);
        var repair = Maintenance(repaired, "CZ-10", PublicCapacityKind.Education);
        Assert.Equal(1, repair.Condition);
        Assert.True(repair.SpentMillionsUsd > repair.RequiredMillionsUsd);
        var costs = Region(repaired, "CZ-10").Accounts!;
        var domesticRegions = scenario.Countries.Single(item => item.Id == "CZE").Regions.Select(item => item.Id);
        Assert.Equal(domesticRegions.Sum(id => Region(repaired, id).Accounts!.PublicMaintenance),
            Country(repaired, "CZE").Budget!.PublicMaintenance, 8);
        Assert.Equal(0, costs.StatisticalDiscrepancy, 8);
        Assert.Equal(1, Maintenance(repaired, terminal, PublicCapacityKind.Energy).Condition);
        AssertThroughput(october, repaired, 1);

        // Two missed months cause six points of wear. A funded month repairs at most four.
        var deferred = engine.Advance(WithRevenue(october, 0), true);
        Assert.Equal(0.94, Maintenance(deferred, terminal, PublicCapacityKind.Energy).Condition, 8);
        var november = Advance(engine, deferred, new(2000, 11, 30));
        var partial = engine.Advance(WithRevenue(november, 1_000_000), true);
        var asset = Maintenance(partial, terminal, PublicCapacityKind.Energy);
        Assert.Equal(0.98, asset.Condition, 8);
        Assert.Equal(2 * asset.RequiredMillionsUsd, asset.SpentMillionsUsd, 8);
        AssertThroughput(november, partial, 0.98);
        var december = Advance(engine, partial, new(2000, 12, 31));
        var complete = engine.Advance(WithRevenue(december, 1_000_000), true);
        Assert.Equal(1, Maintenance(complete, terminal, PublicCapacityKind.Energy).Condition);
        AssertThroughput(december, complete, 1);

        void AssertThroughput(WorldState opening, WorldState settled, double condition)
        {
            // Temporary disruption affects throughput independently of physical condition.
            var expansions = scenario.PublicInvestment!.Projects.Where(p => p.TargetId == terminal &&
                p.Kind == PublicCapacityKind.Energy && (opening.PublicProjects ?? []).Any(a => a.ProjectId == p.Id && a.CompletedOn != null));
            var capacity = scenario.CivilTransport!.Terminals.Single(t => t.Id == terminal).MonthlyCapacity.Energy
                + expansions.Sum(p => p.AddedCapacity);
            var daysLost = opening.Security?.Transport?.Exposure.FirstOrDefault(e => e.TerminalId == terminal)?.LostCapacityDays ?? 0;
            var localLoss = InfrastructureLedger.Transport(Region(opening, "JP-01"));
            var reduction = Math.Max(localLoss, Math.Clamp(daysLost / (double)opening.Date.Day, 0, 1));
            Assert.Equal(capacity * condition * (1 - reduction), TerminalCapacity(settled), 8);
        }
    }

    private static double TerminalCapacity(WorldState state) => state.CivilTransport!.Terminals
        .Single(item => item.TerminalId == "kushiro-energy-terminal").Available.Energy;

    private static PublicMaintenanceAccount Maintenance(WorldState state, string target, PublicCapacityKind kind) =>
        (state.PublicMaintenance ?? []).Single(asset => asset.TargetId == target && asset.Kind == kind);

    private static RegionState Region(WorldState state, string id) => state.Regions.Single(region => region.Id == id);
    private static CountryState Country(WorldState state, string id) => state.Countries.Single(country => country.Id == id);

    private static WorldState WithRevenue(WorldState state, double revenue) => state with
    {
        Countries = [.. state.Countries.Select(country => country.Id is "CZE" or "SVK" or "JPN"
            ? country with { Budget = country.Budget! with
                { Revenue = revenue > 0 ? revenue + (country.Budget!.Pensions?.Payments ?? 0) : 0,
                    PaymentArrears = revenue > 0 ? 0 : country.Budget!.PaymentArrears } } : country)]
    };

    private static WorldState Advance(WorldEngine engine, WorldState state, DateOnly through)
    {
        while (state.Date < through) state = engine.Advance(state, true);
        return state;
    }
}
