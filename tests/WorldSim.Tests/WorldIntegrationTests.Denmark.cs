using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void DanishRegionalAccountsSeparateOffshoreTerritoriesAndPreserveLabour()
    {
        var c = Scenario.Countries.Single(c => c.Id == "DNK");
        var mainland = c.Regions.Where(r => !PopulationScope.Separate(c.Id, r.Id)).ToArray();
        var capital = mainland.Single(r => r.Id == "DK-84");
        Assert.Equal("Capital Region of Denmark", capital.Name);
        var total = mainland.Sum(r => r.MonthlyOutputMillions);
        Assert.Equal(65149.76 / (65149.76 + 18722.09 + 35124.42 + 36771.80 + 16658.04),
            capital.MonthlyOutputMillions / total, 10);
        Assert.Equal(5, mainland.Select(r => r.IndustrialShare).Distinct().Count());
        var workforce = mainland.Sum(r => r.Population) * c.Opening!.LaborForceShare;
        Assert.Equal(workforce, mainland.Sum(r => r.Population * r.Opening!.LaborForceShare), 4);
        Assert.Equal(workforce * c.Opening.Employment,
            mainland.Sum(r => r.Population * r.Opening!.LaborForceShare * r.Opening.Employment), 4);
        var islands = c.Regions.Except(mainland).ToArray();
        Assert.Equal(2, islands.Length);
        Assert.All(islands, r => Assert.Null(RegionalProfile.For(r.Id)?.Output));
    }

    [Fact]
    public void DanishBandUsesClosingEuroWhileCrisisRestoresMarketPricing()
    {
        var world = February.Value;
        var euro = world.Currencies.Single(c => c.Id == "EUR");
        var krone = world.Currencies.Single(c => c.Id == "DKK");
        var fx = world.Countries.Single(c => c.Id == "DNK").EconomyReport!.External;
        Assert.InRange(krone.UnitsPerDollar / euro.UnitsPerDollar, NorthSeaEconomy.Lower, NorthSeaEconomy.Upper);
        var candidate = krone with { UnitsPerDollar = 18 };
        var moved = NorthSeaEconomy.Band(krone, candidate, euro with { PolicyRate = .08 }, euro.UnitsPerDollar,
            fx with { ExchangePressure = .25 });
        Assert.True(moved.PolicyRate > krone.PolicyRate);
        Assert.InRange(moved.UnitsPerDollar / euro.UnitsPerDollar, NorthSeaEconomy.Lower, NorthSeaEconomy.Upper);
        Assert.Equal(candidate, NorthSeaEconomy.Band(krone, candidate, euro, euro.UnitsPerDollar, fx with { FloatingAfterCrisis = true }));
        Assert.All(world.Countries.Where(c => c.Id is "FIN" or "NLD" or "AUT"),
            c => Assert.Equal(0, c.EconomyReport!.External.InterventionUsd));
        Assert.False(fx.FloatingAfterCrisis);
        Assert.True(fx.ReservesUsd >= 0);
    }

    [Fact]
    public void DanishIslandsHaveSeparateBudgetsBallotsAndSupplyRequirements()
    {
        var world = February.Value;
        var state = world.Countries.Single(c => c.Id == "DNK");
        var definition = Scenario.Countries.Single(c => c.Id == "DNK");
        Assert.Equal(179, state.Assembly!.Seats.Values.Sum());
        Assert.Equal(2, state.Politics!.System.Threshold);
        var (seats, ballots) = PoliticalBallots.Count(definition, state.Assembly, state.Politics, new(2001, 11, 20), false);
        Assert.Equal(179, seats.Values.Sum());
        Assert.Equal(135, ballots.Where(b => b.RegionId.StartsWith("DK-", StringComparison.Ordinal))
            .Sum(b => b.Seats?.Values.Sum() ?? 0));
        Assert.True(CompensatorySeats.Qualifies(2, 100, false, 0, 2, 2));
        Assert.True(CompensatorySeats.Qualifies(1, 100, true, 0, 2, 2));
        Assert.True(CompensatorySeats.Qualifies(1, 100, false, 2, 2, 2));
        Assert.False(CompensatorySeats.Qualifies(1, 100, false, 1, 2, 2));
        foreach (var id in new[] { "GRL", "FRO" })
        {
            var r = world.Regions.Single(x => x.Id == id);
            var home = Assert.IsType<HomeAdministration>(r.Community!.Autonomy);
            Assert.False(home.EuMember);
            Assert.True(home.BlockGrant > 0 && home.CostIndex > 1);
            Assert.Equal(home.OwnRevenue + home.BlockGrant, home.Spending, 8);
            var local = ballots.Single(b => b.RegionId == id);
            Assert.Equal(2, local.Seats!.Values.Sum());
            Assert.All(local.Votes.Keys, party => Assert.StartsWith(id == "GRL" ? "GL-" : "FO-", party));
            var field = Scenario.FoodMarket!.Regions.Single(x => x.RegionId == id);
            Assert.True(field.AnnualHarvest < field.MonthlyDemand * 12);
            Assert.True(home.FoodMonths > 2);
            var capacity = Scenario.CivilTransport!.Terminals.Where(t => t.Mode == "port" && t.RegionId == id)
                .Sum(t => t.MonthlyCapacity.Food);
            Assert.True(capacity > field.MonthlyDemand * 1.25);
            Assert.Equal(1, Enumerable.Range(1, 12).Sum(field.Fraction), 10);
        }
    }

    [Fact]
    public void DanishZonesAndIsolatedGridsCannotMovePowerAcrossMissingLinks()
    {
        var grid = February.Value.Power!.Countries["DNK"];
        Assert.Equal("DK-83", grid.Plants[5].Region);
        Assert.Equal(0, grid.Regions.Where(r => r.Region is "DK-84" or "DK-85").Sum(r => r.NetIn), 8);
        Assert.Equal(0, grid.Regions.Where(r => r.Region is "DK-81" or "DK-82" or "DK-83").Sum(r => r.NetIn), 8);
        Assert.All(grid.Regions.Where(r => r.Region is "GRL" or "FRO"), r => Assert.Equal(0, r.NetIn));
        Assert.True(February.Value.Regions.Single(r => r.Id == "DK-83").Accounts!.Production.RealElectricity > 0);
    }

    [Fact]
    public void DanishBackupCannotBurnMoreFuelOrUseMoreCapacityThanAvailable()
    {
        var grid = February.Value.Power!.Countries["DNK"];
        var plants = grid.Plants.ToArray();
        var fuels = grid.Fuels.ToArray();
        plants[1] = plants[1] with { Output = .5, Capacity = 1, Offline = .05 };
        plants[2] = plants[2] with { Output = 0, Capacity = 2, Offline = 0 };
        fuels[1] = fuels[1] with { Closing = 2 };
        fuels[3] = fuels[3] with { Closing = .5 };
        var used = fuels[1].Used;
        Assert.Equal(.45 + .17, PowerMarket.BackupGeneration(plants, fuels, 31, 1), 9);
        Assert.Equal(.95, plants[1].Output, 9);
        Assert.Equal(1, fuels[1].Closing, 9);
        Assert.Equal(used + 1, fuels[1].Used, 9);
        Assert.Equal(0, fuels[3].Closing, 9);
        Assert.Equal(0, PowerMarket.BackupGeneration(plants, fuels, 31, 1), 9);
    }

    [Fact]
    public void OresundOpensInJulyAndInsuranceIsDistinctFromTreatment()
    {
        var before = NorthSeaEconomy.Crossing("SE-M", "DK-84", new(2000, 6, 1));
        var after = NorthSeaEconomy.Crossing("DK-84", "SE-M", new(2000, 7, 1));
        Assert.True(after > before);
        Assert.True(NorthSeaEconomy.Crossing("SE-M", "DK-84", new(2004, 1, 1)) > after);
        var care = February.Value.Regions.Single(r => r.Id == "DK-84").PublicServices!.Healthcare!;
        Assert.InRange(care.InsuredShare!.Value, .99, 1);
        Assert.InRange(care.CareQuality!.Value, 0, 1);
        Assert.True(care.CareProvided <= care.Capacity.UsableUnits);
    }
}
