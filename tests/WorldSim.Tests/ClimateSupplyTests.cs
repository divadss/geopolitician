using System.Text.Json;
using WorldSim.Core;
using WorldSim.Data;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed class ClimateSupplyTests
{
    [Theory]
    [InlineData(9, 1, 3.25, 2, 0, 0, 2.25)]
    [InlineData(3, 1, 3.25, 2, .25, .775, 3.5)]
    [InlineData(3, 1, 3.25, .1, .25, .1, 3.5)]
    [InlineData(3, 1, 3.25, 0, .25, 0, 3.5)]
    [InlineData(3, 3, 0, 2, .25, .75, .6666666666666666)]
    public void IslandsOrderEarlyAndOnlySeaLegsLoseCapacity(int peak, int monthNumber, double stock,
        double portLimit, double inland, double overseas, double target)
    {
        var fixture = ScenarioLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "fixtures", "laboratory.json"));
        var initial = new WorldEngine(fixture).Create();
        var regions = initial.Regions.Take(3).Select((r, i) => r with { FoodStock = i == 2 ? stock : 8 }).ToArray();
        var index = regions.Select((r, i) => (r.Id, i)).ToDictionary();
        var island = new IslandSupply("island", peak, 1);
        var buyer = regions[2].Id;
        var market = new FoodMarketDefinition(.2,
            [.. regions.Select((r, i) => new StapleRegion(r.Id, 1, 12, 4, r.FoodStock, i == 1 ? null : island))],
            [new(regions[0].Id, buyer, .25), new(regions[1].Id, buyer, 1, new("port", "island"))], null);
        var civil = new CivilTransportDefinition(
            [new("port", "Port", "port", regions[1].Id, 0, 0, new(0, 0, portLimit)),
                new("island", "Island", "port", buyer, 0, 0, new(0, 0, 2))], [], null);
        var scenario = fixture with { CivilTransport = civil, FoodMarket = market };
        var food = new FoodMarket(market, index, fixture.Start, regions.ToDictionary(r => r.Id, _ => 100L));
        var month = new DateOnly(fixture.Start.Year, monthNumber, 1);
        var network = new CivilTransportNetwork(scenario, civil);
        FoodSettlement Close()
        {
            var terminals = network.Open(month, false);
            terminals.StartShipping(scenario, initial, month, new Dictionary<string, Shipyard>());
            return food.Close(initial with { Regions = [.. regions] }, month, false, terminals,
                populationChanges: new Dictionary<string, long>());
        }
        var actual = Close();
        Assert.Equal(actual.Market.Flows.ToArray(), Close().Market.Flows.ToArray());
        Assert.Equal(.25, actual.Market.Flows[0].Capacity);
        Assert.Equal(inland, actual.Market.Flows[0].Delivered, 8);
        Assert.Equal(overseas, actual.Market.Flows[1].Delivered, 8);
        Assert.Equal(target, actual.Supplies[2]!.Value.IslandReserveMonths, 8);
        Assert.Equal(0, actual.Supplies[1]!.Value.IslandReserveMonths);
        Assert.Equal(inland + overseas, actual.Supplies.Sum(s => s!.Value.Exports), 8);
        Assert.Equal(inland + overseas, actual.Supplies[2]!.Value.Imports, 8);
    }

    [Fact]
    public void DroughtBuildsAcrossYearsAndFundedWaterWorkSpeedsRecovery()
    {
        var firstYear = 0d;
        for (var i = 0; i < 12; i++) firstYear = SeasonalClimate.NextDroughtStress(firstYear, .55, 0);
        var secondYear = firstYear;
        for (var i = 0; i < 12; i++) secondYear = SeasonalClimate.NextDroughtStress(secondYear, .55, 0);
        Assert.InRange(secondYear, .55, 1);
        Assert.True(secondYear > firstYear);
        var wet = SeasonalClimate.NextDroughtStress(secondYear, 1.3, 0);
        Assert.InRange(wet, firstYear, secondYear);
        Assert.True(SeasonalClimate.NextDroughtStress(secondYear, 1.3, .3) < wet);
        for (var i = 0; i < 24; i++) wet = SeasonalClimate.NextDroughtStress(wet, 1.3, 0);
        Assert.Equal(0, wet);
    }

    [Fact]
    public void ClimateCellHasRepeatableMultiYearEpisodesAcrossBorders()
    {
        var region = new RegionDefinition("A", "A", 500, 300, .5, 1, 1, 1, 1, 1, 10, 10);
        var neighbor = region with { Id = "B", Latitude = 10.1 };
        var month = new DateOnly(2000, 1, 1);
        var seed = Enumerable.Range(1, 1000).First(s =>
            SeasonalClimate.RainDeficit(s, 2000, month.AddMonths(11), region, 1) > 0);
        var run = 0;
        for (var i = 0; i < 42; i++)
        {
            var deficit = SeasonalClimate.RainDeficit(seed, 2000, month.AddMonths(i), region, 1);
            Assert.Equal(deficit, SeasonalClimate.RainDeficit(seed, 2000, month.AddMonths(i), neighbor, 1));
            if (deficit > 0) run++;
            else if (run > 0) break;
        }
        Assert.True(run >= 30);
    }

    [Fact]
    public void WorldSuppliesFijiBySeaAndPreservesClimateAndStockTargets()
    {
        var scenario = ScenarioLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "scenarios", "00-world.json"));
        var profiles = scenario.FoodMarket!.Regions.ToDictionary(r => r.RegionId);
        Assert.Null(profiles["CZ-10"].Island);
        Assert.Equal(2, profiles["FJ-C"].Island!.PeakMonth);
        Assert.Equal(9, profiles["PH-ABR"].Island!.PeakMonth);
        Assert.Contains(scenario.FoodMarket.Links, link => link.ToRegionId.StartsWith("FJ-", StringComparison.Ordinal)
            && link.Shipping != null);
        var engine = new WorldEngine(scenario);
        var state = engine.Create();
        while (state.Date < scenario.Start.AddMonths(1)) state = engine.Advance(state, true);
        var stock = state.Regions.Single(r => r.Id == "FJ-C").Accounts!.Food!;
        Assert.True(stock.IslandReserveMonths > 0);
        Assert.Equal(stock, JsonSerializer.Deserialize<FoodAccounts>(JsonSerializer.Serialize(stock)));
        var dry = state.Regions.Single(r => r.Id == "ET-AF").Community!;
        Assert.True(dry.Rainfall < .9);
        Assert.True(dry.DroughtStress > 0);
        Assert.Equal(dry, JsonSerializer.Deserialize<Community>(JsonSerializer.Serialize(dry)));
        var returning = dry with { Water = .4, DryMonths = 1, DroughtStress = .6 };
        Assert.True(RandomEventCalendar.ProlongedDrought(returning));
        Assert.False(RandomEventCalendar.ProlongedDrought(returning with { Water = .8 }));
        var legacy = JsonSerializer.Serialize(dry with { DroughtStress = 0 });
        Assert.DoesNotContain("DroughtStress", legacy);
        Assert.Equal(0, JsonSerializer.Deserialize<Community>(legacy)!.DroughtStress);
    }
}
