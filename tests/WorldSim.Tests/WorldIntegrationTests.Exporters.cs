using System.Text.Json;
using WorldSim.Core;
using WorldSim.Data;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void ExporterRegionsKeepNationalFoodBalanceAndUseAlternativeSuppliers()
    {
        var regions = Scenario.Countries.Single(c => c.Id == "QAT").Regions.ToDictionary(r => r.Id);
        Assert.Equal("Finance", RegionalProfile.Specialization("QA-DA"));
        Assert.Equal("Energy", RegionalProfile.Specialization("QA-KH"));
        Assert.NotEqual(regions["QA-KH"].MonthlyOutputMillions / regions["QA-KH"].Population,
            regions["QA-DA"].MonthlyOutputMillions / regions["QA-DA"].Population);
        var food = Scenario.FoodMarket!;
        var crops = food.Regions.Where(r => regions.ContainsKey(r.RegionId)).ToDictionary(r => r.RegionId);
        Assert.Equal(.12, crops.Values.Sum(r => r.AnnualHarvest) / (12 * crops.Values.Sum(r => r.MonthlyDemand)), 6);
        Assert.True(crops["QA-MS"].AnnualHarvest / crops["QA-MS"].MonthlyDemand >
            crops["QA-DA"].AnnualHarvest / crops["QA-DA"].MonthlyDemand);
        var suppliers = food.Links.Where(l => regions.ContainsKey(l.ToRegionId) && l.FlexibleImport && l.Shipping != null);
        Assert.True(suppliers.Select(l => l.Shipping!.FromPort).Distinct().Count() >= 2);
    }

    [Fact]
    public void ExporterReservesUseSpareDomesticRoadCapacityOnly()
    {
        var world = February.Value;
        var index = world.Regions.Index().ToDictionary(p => p.Item.Id, p => p.Index);
        var population = Scenario.Countries.SelectMany(c => c.Regions).ToDictionary(r => r.Id, r => r.Population);
        var owners = new int[index.Count];
        var food = Scenario.FoodMarket!;
        var capital = food.Regions.Single(r => r.RegionId == "BH-13");
        var island = food.Regions.Single(r => r.RegionId == "BH-15");
        Assert.Equal(capital.Island!.Land, island.Island!.Land);
        Assert.Contains(food.Links, route => route.FromRegionId == "BH-16" &&
            route.ToRegionId == "BH-15" && route.Shipping == null);
        var a = index["BH-16"];
        var b = index["BH-15"];
        world = world with
        {
            Regions = world.Regions.SetItem(a, world.Regions[a] with { FoodStock = 2.5 })
                .SetItem(b, world.Regions[b] with { FoodStock = 0 })
        };
        var market = new FoodMarket(new(1, [new("BH-16", 1, 0, 9, 0), new("BH-15", 1, 0, 9, 0)],
            [new("BH-16", "BH-15", .5)], null), index, Scenario.Start, population, scenario: Scenario);
        FoodSupply Supply() => market.Close(world, world.Date, false, populationChanges: new Dictionary<string, long>(),
            owners: owners).Supplies[b]!.Value;
        Assert.Equal(.5, Supply().Imports, 6);
        owners[b] = 1;
        Assert.Equal(0, Supply().Imports);
    }

    [Fact]
    public void ExporterResidentsReconcileWithEmploymentAndPayroll()
    {
        var countries = new[] { "QAT", "ARE", "BHR", "KWT", "SAU", "OMN" };
        Assert.Equal(countries.Length, countries.Select(WorkPermits.ContractShare).Distinct().Count());
        foreach (var id in countries)
        {
            var country = February.Value.Countries.Single(c => c.Id == id);
            var labour = country.EconomyReport!.Labour;
            var groups = Assert.IsType<ResidentLabour>(labour.Residents);
            Assert.Equal(country.Development!.Observation.Population, groups.Citizens + groups.ContractWorkers + groups.OtherResidents);
            Assert.True(groups.Citizens > 0 && groups.ContractWorkers > 0 && groups.OtherResidents > 0);
            Assert.Equal(labour.Workforce, groups.CitizenWorkforce + groups.ForeignWorkforce, 5);
            Assert.Equal(labour.Unemployed, groups.CitizenUnemployed + groups.ForeignUnemployed, 5);
            var employed = labour.Workforce - labour.Unemployed;
            Assert.Equal(employed, groups.PublicJobs + groups.PrivateJobs, 5);
            Assert.Equal(employed, groups.PublicJobs * groups.PublicWageIndex + groups.PrivateJobs * groups.PrivateWageIndex, 5);
            Assert.True(groups.PublicWageIndex > groups.PrivateWageIndex);
            Assert.True(labour.Mobility!.RemittancesPaidUsd > 0);
            Assert.True(ResidentWorkforce.CitizenApproval(groups, 50, 0) > ResidentWorkforce.CitizenApproval(groups, 50, 1));
        }
    }

    [Fact]
    public void ExporterPowerReflectsDifferentInstitutions()
    {
        PowerBalance Power(string id) => February.Value.Countries.Single(c => c.Id == id).Politics!.Power!;
        Assert.Contains(Power("QAT").Blocs, b => b.Name == "Consultative council");
        Assert.Equal("Federal monarchy", Power("ARE").Regime);
        Assert.Contains(Power("ARE").Blocs, b => b.Name == "Emirate governments");
        Assert.Contains(Power("KWT").Blocs, b => b.Name == "National Assembly");
        Assert.Equal("Absolute monarchy", Power("SAU").Regime);
    }

    [Fact]
    public void ExporterWaterSupplyDependsOnElectricity()
    {
        var world = February.Value;
        var country = world.Countries.Single(c => c.Id == "QAT");
        var region = world.Regions.Single(r => r.Id == "QA-DA") with { EnergyCoverage = 1 };
        var old = region.Community!.Resilience!;
        Assert.True(old.Desalination > 0 && old.ElectricityShare > 0);
        LocalResilience Close(double grid) => CivicExposure.Region(country, region, old, world.Date, 1,
            0, true, .5, 1, 0, 0, .9, grid);
        Assert.True(Close(0).Groundwater < Close(1).Groundwater);
    }

    [Fact]
    public void ExporterGasExpansionRequiresPaidStages()
    {
        var power = February.Value.Power!;
        var source = power.Countries["QAT"];
        var order = new PowerConstruction();
        order.GasAdditions["QAT"] = 3;
        PowerAccount Settle(double funding)
        {
            var book = source with { InvestmentUsd = 20, GasBuildMonths = 9, Fuels = (FuelBook[])source.Fuels.Clone() };
            var system = power with { Countries = new() { ["QAT"] = book } };
            order.Settle(system, _ => funding);
            return system.Countries["QAT"];
        }
        var blocked = Settle(0);
        Assert.Equal(9, blocked.GasBuildMonths);
        Assert.Equal(source.Fuels[1].Capacity, blocked.Fuels[1].Capacity);
        var built = Settle(1000);
        Assert.Equal(10, built.GasBuildMonths);
        Assert.Equal(source.Fuels[1].Capacity + 3, built.Fuels[1].Capacity, 6);
        Assert.Equal(20, built.InvestmentUsd, 6);
    }

    [Fact]
    public void ExporterFundTransfersRespectTheMandateExchangeAndCash()
    {
        var budget = new BudgetAccounts(100, 50, 0, 0, 0, 0, 20) { StabilizationFund = 10 };
        var law = February.Value.Countries.Single(c => c.Id == "QAT").PublicAccounts!.Law;
        Assert.Equal(0, ResourceFinance.Saving(law, new(2005, 1, 1), 100, 100));
        var invested = ResourceFinance.Invest(budget, null, default, 10, .6, 3.64);
        Assert.Equal(6, invested.ForeignFundPurchase);
        Assert.Equal(6 / 3.64, invested.ForeignFundUsd, 8);
        Assert.Equal(14, invested.Cash);
        Assert.Equal(4, invested.StabilizationFund);
        var restored = JsonSerializer.Deserialize<BudgetAccounts>(JsonSerializer.Serialize(invested, ScenarioLoader.JsonOptions),
            ScenarioLoader.JsonOptions);
        Assert.Equal(invested, restored);
        var trade = ResourceFinance.Liquidate(restored!.ForeignFundUsd, .02, 40 - restored.Cash, 3.64, 0);
        var deficit = Economy.SettleBudget(10, 50, 0, 0, 0, restored.Cash + trade.Sale);
        var sale = ResourceFinance.Invest(deficit, restored, trade, 0, .6, 3.64);
        Assert.Equal(0, sale.Cash, 8);
        Assert.Equal(25.88, sale.NewBorrowing, 8);
        Assert.Equal(-.12, sale.ForeignFundPurchase, 8);
        Assert.Equal(6, sale.ForeignFundUsd * 3.64 - sale.ForeignFundPurchase, 8);
        Assert.Equal(deficit.Revenue, sale.Revenue);
    }
}
