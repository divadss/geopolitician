using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed class PowerPlanningTests
{
    [Fact]
    public void PlanFollowsSeasonalDemandAndReachableNetExchange()
    {
        Assert.Equal(10, PowerMarket.DispatchPlan(8, 10, 0, 0, 0, 0, 0));
        Assert.Equal(8, PowerMarket.DispatchPlan(8, 7, 3, 0, 0, 0, 0));
        Assert.Equal(9, PowerMarket.DispatchPlan(8, 7, 3, 1, 0, 0, 0));
        Assert.Equal(11, PowerMarket.DispatchPlan(8, 10, 3, 4, 0, 0, 0));
        Assert.Equal(9, PowerMarket.DispatchPlan(8, 7, 2, 4, .125, 0, 0));
        Assert.Equal(8, PowerMarket.DispatchPlan(8, 6, -2, 4, 0, 0, 0));
        Assert.Equal(7, PowerMarket.DispatchPlan(8, 6, -2, 4, 0, 1, 0));
        Assert.Equal(6, PowerMarket.DispatchPlan(8, 6, -2, 4, 0, 2, 2));
        Assert.Equal(0, PowerMarket.DispatchPlan(1, 2, 0, 4, 0, 0, 3));
    }

    [Fact]
    public void ExportReinforcementNeedsCongestionSpilledPowerAndUnservedCustomers()
    {
        var exporter = new PowerGrid("region", 10, 4, -2, 1, 0, 2, 1);
        Assert.Equal(3, PowerMarket.ExportBottleneck(exporter, 5, 6));
        Assert.Equal(1, PowerMarket.ExportBottleneck(exporter, 1, 6));
        Assert.Equal(0, PowerMarket.ExportBottleneck(exporter, 0, 6));
        Assert.Equal(0, PowerMarket.ExportBottleneck(exporter, 4, 0));
        Assert.Equal(0, PowerMarket.ExportBottleneck(exporter with { NetIn = -1 }, 4, 6));
        Assert.Equal(0, PowerMarket.ExportBottleneck(exporter with { NetIn = 2 }, 4, 6));
    }

    [Theory]
    [InlineData(false, 10, 10)]
    [InlineData(true, 5, 7)]
    [InlineData(true, 10, 4)]
    public void DispatchKeepsEnoughBackupWhenGasIsUnavailable(bool access, double gas, double backup)
    {
        static FuelBook Fuel(double supplied) => new(0, supplied, 0, 0, 10, supplied, 0, 0, 0, 0, 10);
        static GeneratorFleet Plant(double volume, double cost) =>
            new("site", volume, volume, 0, 0, 0, 0, 0, cost, 0);
        GeneratorFleet[] plants = [Plant(0, 34), Plant(6, 39), Plant(10, 61)];
        PowerMarket.PlanDispatch(plants, [Fuel(10), Fuel(gas), Fuel(10), Fuel(10)], access, 10);
        Assert.Equal(backup, plants[2].Output, 9);
        Assert.Equal(6, plants[1].Output);
    }

    [Fact]
    public void IsolatedGridsCallLocalReservesAndShareAFiniteFuelStock()
    {
        static FuelBook Fuel(double stock) => new(stock, 0, 0, 0, 0, 0, stock, 0, 0, 0, 0, stock);
        static GeneratorFleet Plant(double volume) => new("region", volume, 0, 0, 0, 0, 0, 0, 10, 0);
        GeneratorFleet[] plants = [Plant(0), Plant(10), Plant(5)];
        FuelBook[] fuels = [Fuel(0), Fuel(1), Fuel(0), Fuel(1)];
        PowerMarket.ReserveGrid[] grids = [new(-.5, .5, .5), new(.5, .1, 0), new(1, .4, 0), new(2, 0, .5)];
        Assert.Equal(.45 + .34, PowerMarket.BackupGeneration(plants, fuels, 31, grids), 10);
        Assert.Equal(0, grids[0].Supplied);
        Assert.Equal(.15, grids[1].Supplied, 10);
        Assert.Equal(.30, grids[2].Supplied, 10);
        Assert.Equal(.34, grids[3].Supplied, 10);
        Assert.All(fuels, f => Assert.Equal(0, f.Closing, 10));
        Assert.Equal(0, PowerMarket.BackupGeneration(plants, fuels, 31, grids));
        fuels[1] = Fuel(2);
        PowerMarket.ReserveGrid[] disconnected = [new(0, 1, 0), new(.8, 0, 1)];
        Assert.Equal(0, PowerMarket.BackupGeneration(plants, fuels, 31, disconnected));
        Assert.Equal(2, fuels[1].Closing);
    }

    [Theory]
    [InlineData("US-CA", 0.3)]
    [InlineData("CL-RM", 0.9)]
    public void BackupUsesOnlyIdleUnitsAndSettledFuelStocks(string region, double load)
    {
        static FuelBook Fuel(double stock) => new(stock, 0, 0, 0, 0, 0, stock, 0, 0, 0, 0, stock);
        GeneratorFleet Plant(double volume, double offline) =>
            new(region, volume, 0, 0, offline, 0, 0, 0, 10, 0);
        GeneratorFleet[] plants = [Plant(0, 0), Plant(.65, .2), Plant(1, 0)];
        FuelBook[] fuels = [Fuel(0), Fuel(2), Fuel(0), Fuel(.5)];
        var power = PowerMarket.BackupGeneration(plants, fuels, 31, load);
        Assert.Equal(Math.Min(load, .45 + .17), power, 9);
        Assert.Equal(.45 * fuels[1].Used + .34 * fuels[3].Used, power, 9);
        Assert.All(fuels, f => Assert.Equal(f.Opening - f.Used, f.Closing, 9));
        Assert.All(plants, p => Assert.InRange(p.Output, 0, p.Capacity - p.Offline));
        Assert.Equal(0, PowerMarket.BackupGeneration(plants, fuels, 31, 0));
    }

    [Fact]
    public void ProjectSelectionRequiresGasAccessAndUsesTheDeliveredFuel()
    {
        static FuelBook Fuel(double supplied) => new(0, supplied, 0, 0, 10, supplied, 0, 0, 0, 0, 10);
        FuelBook[] fuels = [Fuel(10), Fuel(6), Fuel(2), Fuel(4)];
        Assert.Equal(0, PowerMarket.FuelCoverage(1, null, false));
        Assert.Equal(0, PowerMarket.FuelCoverage(1, fuels, false));
        Assert.Equal(.6, PowerMarket.FuelCoverage(1, fuels, true));
        Assert.Equal(.2, PowerMarket.FuelCoverage(0, fuels, true));
        Assert.Equal(.4, PowerMarket.FuelCoverage(2, fuels, false));
        Assert.Equal(1, PowerMarket.FuelCoverage(5, fuels, false));
    }

    [Fact]
    public void PlanDiscountsMaintenanceAndMissingFuelAndIncludesPendingCapacityOnce()
    {
        var fleet = new GeneratorFleet("site", 10, 0, 32, 0, 0, 2, 5, 39, 0);
        Assert.Equal((10 * .947 + 2 * .982) * .6, PowerMarket.DependableOutput(1, fleet, .6), 9);
        Assert.Equal(0, PowerMarket.DependableOutput(1, fleet, 0));
    }

    [Fact]
    public void EmergencyFuelNetsStocksAndContractsAndCannotFillStorage()
    {
        Assert.Equal(0, PowerMarket.EssentialFuel(0, 3.4, 20, 0));
        Assert.Equal(0, PowerMarket.EssentialFuel(1, 0, 20, 0));
        Assert.Equal(8.5, PowerMarket.EssentialFuel(1, 3.4, 20, 0), 9);
        Assert.Equal(2.25, PowerMarket.EssentialFuel(.5, 3.4, 20, 2), 9);
        Assert.Equal(0, PowerMarket.EssentialFuel(.5, 3.4, 20, 5));
        Assert.Equal(3, PowerMarket.EssentialFuel(1, 3.4, 5, 2));
    }

    [Fact]
    public void IslandPlanningUsesOneYearOfMissingGenerationWithoutBankingSurpluses()
    {
        static PowerPoint Month(double generation) => new(default, 1, 10, generation, 0, 0, 0, 0, 0);
        var year = Enumerable.Repeat(Month(10), 12).ToArray();
        year[0] = Month(0);
        Assert.Equal(0, PowerMarket.IslandDeficit(year));
        Assert.Equal(0, PowerMarket.IslandDeficit(year[..11]));
        Assert.Equal(0, PowerMarket.IslandDeficit([Month(0), .. year]));
        year[1] = Month(25);
        year[2] = Month(0);
        Assert.InRange(PowerMarket.IslandDeficit(year), .2, .23);
        Assert.Equal(1, PowerMarket.IslandDeficit([.. Enumerable.Repeat(Month(1), 12)]));
        Assert.Equal(0, PowerMarket.IslandDeficit(null));
    }

    [Fact]
    public void ForecastUsesSeasonallyMatchedYearsAndBoundsGrowth()
    {
        static PowerPoint[] History(double growth) => Enumerable.Range(0, 24).Select(m =>
            new PowerPoint(new DateOnly(2000, 1, 1).AddMonths(m), 1, (m % 12 + 1) * (m < 12 ? 1 : growth),
                0, 0, 0, 0, 0, 0)).ToArray();
        Assert.Equal(1, PowerMarket.DemandForecast(History(1.05)[..23], 30));
        Assert.Equal(1, PowerMarket.DemandForecast(History(1), 30));
        Assert.Equal(Math.Pow(1.05, 2.5), PowerMarket.DemandForecast(History(1.05), 30), 9);
        Assert.Equal(Math.Pow(1.06, 3), PowerMarket.DemandForecast(History(2), 84), 9);
    }
}
