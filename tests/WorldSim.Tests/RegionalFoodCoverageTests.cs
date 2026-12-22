using WorldSim.Core;
using WorldSim.Data;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed class RegionalFoodCoverageTests
{
    private static Scenario Load() => ScenarioLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "scenarios", "00-world.json"));

    [Fact]
    public void CzechAndSlovakHarvestSharesPreserveThePilotAndEachDirectionalTradeEstimate()
    {
        var scenario = Load();
        var market = scenario.FoodMarket!;
        var profiles = market.Regions.ToDictionary(r => r.RegionId);
        var owners = scenario.Countries.SelectMany(c => c.Regions.Select(r => (r.Id, Country: c.Id)))
            .ToDictionary(r => r.Id, r => r.Country);
        var flows = market.Links.ToLookup(l => (owners[l.FromRegionId], owners[l.ToRegionId]));
        var centralEurope = new[] { "CZE", "SVK", "AUT", "DEU", "POL" };
        foreach (var from in centralEurope)
            foreach (var to in centralEurope.Where(c => c != from))
                Assert.NotEmpty(flows[(from, to)]);
        Assert.Equal(17.214, 12 * flows[("CZE", "SVK")].Sum(l => l.MonthlyCapacity), 7);
        Assert.Equal(25.039, 12 * flows[("SVK", "CZE")].Sum(l => l.MonthlyCapacity), 7);
        Assert.Equal(29.412, market.Links.Single(l => l.FromRegionId == "CZ-20" && l.ToRegionId == "CZ-10").MonthlyCapacity);
        var engine = new WorldEngine(scenario with { ReferenceExperiment = true });
        var opening = engine.Create();
        var august = engine.Advance(opening with { Date = new(2000, 8, 31) }, true);
        var settled = august.Regions.ToDictionary(r => r.Id, r => r.Accounts!.Food!);
        Assert.Equal(24.207, settled["CZ-10"].Harvest);
        Assert.Equal(715.046, settled["CZ-20"].Harvest);
        Assert.Equal((3693.519 - 24.207 - 715.046) * 354.7 / (6454.2 - 42.3 - 1249.5), settled["CZ-80"].Harvest, 6);
        Assert.Equal(1258.583 * 113 / 2201, settled["SK-BL"].Harvest, 6);
        Assert.Equal(1258.583 * 1498 / 2201,
            settled["SK-NI"].Harvest + settled["SK-TA"].Harvest + settled["SK-TC"].Harvest, 6);
        Assert.Equal(2814.795, profiles.Values.Where(r => owners[r.RegionId] == "CZE").Sum(r => r.OpeningStock), 6);
        Assert.Equal(1058.118, profiles.Values.Where(r => owners[r.RegionId] == "SVK").Sum(r => r.OpeningStock), 6);
    }

    [Fact]
    public void ReliefUsesRealRemainingCapacityAndDoesNotBookANewCommercialOrder()
    {
        var scenario = Load();
        var market = scenario.FoodMarket!;
        var plans = market.ReliefProgrammes.ToDictionary(p => p.CountryId);
        Assert.Equal(91.443461, plans["ETH"].MonthlyUnits);
        Assert.Equal(17.080295, plans["ERI"].MonthlyUnits);
        Assert.Equal(1.915298, plans["SLE"].MonthlyUnits);
        Assert.Null(plans["GIN"].MonthlyUnits);
        Assert.Null(plans["COD"].MonthlyUnits);
        Assert.Equal(10_000_000d / 67_411_494, plans["ETH"].Reach, 8);
        var recipients = scenario.Countries.Single(c => c.Id == "ETH").Regions.Select(r => r.Id).ToHashSet();
        var donors = plans["ETH"].Routes.Select(i => market.Links[i].FromRegionId).ToHashSet();
        Assert.NotEmpty(donors);
        var profiles = market.Regions.ToDictionary(r => r.RegionId);
        var engine = new WorldEngine(scenario);
        var opening = engine.Create();
        // Keep only four months at connected suppliers. They can draw one
        // month from reserves for relief even while seasonal sales are limited.
        var stress = opening with
        {
            Date = new(2000, 1, 31),
            Regions = [.. opening.Regions.Select(r => recipients.Contains(r.Id) ? r with { FoodStock = 0 } :
                donors.Contains(r.Id) ? r with { FoodStock = 4 * profiles[r.Id].MonthlyDemand } : r)]
        };
        var closed = engine.Advance(stress, true);
        var ordinary = new WorldEngine(scenario with { FoodMarket = market with { ReliefProgrammes = [] } }).Advance(stress, true);
        var served = closed.Regions.Where(r => recipients.Contains(r.Id)).Select(r => r.Accounts!.Food!).ToArray();
        var without = ordinary.Regions.Where(r => recipients.Contains(r.Id)).Select(r => r.Accounts!.Food!).ToArray();
        var delivered = served.Sum(r => r.AidReceived) - without.Sum(r => r.AidReceived);
        Assert.True(delivered > 0 && delivered <= plans["ETH"].MonthlyUnits!.Value + 1e-8);
        Assert.Equal(without.Sum(r => r.Imports), served.Sum(r => r.Imports), 7);
        Assert.Equal(delivered, without.Sum(r => r.UnmetDemand) - served.Sum(r => r.UnmetDemand), 7);
        Assert.Equal(0, closed.Regions.Sum(r => r.Accounts!.Food!.AidSent - r.Accounts.Food.AidReceived), 7);
        var available = plans["ETH"].Routes.Select(i => closed.FoodMarket!.Flows[i]).Sum(f => f.Capacity - f.Delivered);
        Assert.True(delivered <= available + 1e-8);
        Assert.Contains(closed.Events, e => e.CountryId == "ETH" && e.Type == "aid_delivered");
    }
}
