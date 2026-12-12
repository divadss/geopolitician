using System.Collections.Immutable;
using System.Text.Json;
using WorldSim.Core;
using WorldSim.Data;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed class EnergySystemTests
{
    private static Scenario Load() => ScenarioLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "scenarios", "00-world.json"));

    [Fact]
    public void MonthlyClosureConservesCarriersStorageAndShipmentsThroughReload()
    {
        var scenario = Load();
        Assert.Equal(198, scenario.EnergyOrigins.Count);
        Assert.Equal(52.752, scenario.EnergyOrigins["CZE"].Generation[0], 3);
        var engine = new WorldEngine(scenario);
        var world = engine.Create();
        Assert.Null(world.Power);
        while (world.Date < scenario.Start.AddMonths(1)) world = engine.Advance(world, true);
        var first = Assert.IsType<PowerSystem>(world.Power);
        Check(first, null);
        Assert.Contains(first.Countries.Values, b => b.AtSea > 0);
        Assert.Contains(first.Countries.Values, b => b.Purchases.Any(f => f.Mode == "pipeline"));
        Assert.Contains(first.Countries.Values, b => b.Purchases.Any(f => f.Mode == "grid"));
        Assert.Contains(first.Countries.Values, b => b.ReliefShare > 0);
        Assert.Contains(first.Countries.Values, b => b.Quota > 0);
        var parent = first.Countries["ESP"];
        var part = new HashSet<string> { parent.Regions[0].Region };
        var child = PowerMarket.Partition(parent, part, true, .14);
        var remaining = PowerMarket.Partition(parent, part, false, .86);
        Assert.Single(child.Regions);
        Assert.Empty(child.History);
        Assert.Equal(parent.Fuels.Sum(f => f.Closing), child.Fuels.Sum(f => f.Closing) + remaining.Fuels.Sum(f => f.Closing), 7);
        Assert.Equal(parent.AtSea, child.AtSea + remaining.AtSea, 7);
        var saved = JsonSerializer.Serialize(first);
        world = world with { Power = JsonSerializer.Deserialize<PowerSystem>(saved) };
        while (world.Date < scenario.Start.AddMonths(2)) world = engine.Advance(world, true);
        var next = Assert.IsType<PowerSystem>(world.Power);
        Check(next, first);
        Assert.Equal(saved, JsonSerializer.Serialize(first));
        Assert.Contains(next.Countries.Values, b => b.Purchases.Any(f => f.ContractMonths == 23));
        Assert.Equal(next.Prices[0], world.Commodities!.Markets[0].Price);
    }

    private static void Check(PowerSystem power, PowerSystem? prior)
    {
        var books = power.Countries.Values;
        Assert.Equal(198, books.Count);
        for (var k = 0; k < 4; k++)
        {
            var carried = k == 1 ? prior?.Countries.Values.Sum(b => b.AtSea) ?? 0 : 0;
            Assert.Equal(books.Sum(b => b.Fuels[k].Exports) + carried,
                books.Sum(b => b.Fuels[k].Imports + (k == 1 ? b.AtSea : 0)), 6);
        }
        Assert.Equal(books.Sum(b => b.Imports), books.Sum(b => b.Exports), 6);
        foreach (var (id, b) in power.Countries)
        {
            var old = prior?.Countries[id];
            foreach (var (k, f) in b.Fuels.Index())
            {
                Assert.Equal(f.Opening + f.Production + f.Imports - f.Exports, f.Used + f.Closing, 7);
                Assert.InRange(f.Used, 0, f.Demand);
                if (old is null) continue;
                Assert.Equal(old.Fuels[k].Closing, f.Opening);
                if (k < 3) Assert.Equal(old.Fuels[k].Deposit + f.Discovery, f.Deposit + f.Production, 6);
            }
            Assert.Equal(b.Generation + b.Imports + b.Storage.Sum(s => s.Discharge),
                b.Used + b.Lost + b.Spill + b.Exports + b.Storage.Sum(s => s.Charge), 7);
            Assert.Equal(b.Generation, b.Plants.Sum(p => p.Output), 7);
            Assert.Equal(b.Generation, b.Regions.Sum(r => r.Generation), 7);
            Assert.Equal(0, b.Regions.Sum(r => r.NetIn), 7);
            foreach (var s in b.Storage)
            {
                Assert.Equal(s.Opening + s.Charge * s.Efficiency - s.Discharge, s.Closing, 8);
                Assert.InRange(s.Closing, 0, s.Capacity);
            }
            foreach (var flow in b.Purchases)
            {
                Assert.NotEqual(id, flow.Supplier);
                Assert.InRange(flow.Volume, 0, flow.Capacity + 1e-10);
            }
            Assert.InRange(b.AtSea, 0, b.LngCapacity + 1e-10);
            Assert.InRange(b.LngSent, 0, b.LngCapacity + 1e-10);
            Assert.Equal(b.Used + b.Unserved, b.Demand, 7);
            Assert.Equal(b.AtSea, b.Purchases.Where(f => f.Mode == "LNG").Sum(f => f.Volume), 7);
            var p = b.History[^1];
            Assert.Equal(p.Price, 1 + p.Fuel + p.Weather + p.Currency + p.Grid + p.Regulation, 8);
            Assert.InRange(b.Poverty, 0, 1);
            Assert.InRange(b.Unserved, 0, b.Demand + 1e-10);
        }
    }

    [Fact]
    public void PhysicalMarketStaysBoundedOverFiftyYearsAtFixedIncomesAndPopulation()
    {
        var scenario = Load();
        var world = new WorldEngine(scenario).Create();
        var market = new PowerMarket(scenario);
        var flows = scenario.EnergyLinks.Select(l => l.MonthlyUnits).ToArray();
        var yards = MaritimeAccounts.Yards(scenario, world);
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var discovery = false;
        var annualGeneration = 0d;
        for (var i = 1; i <= 600; i++)
        {
            var month = scenario.Start.AddMonths(i - 1);
            var ships = new MaritimeTrade(scenario, world, month, yards, _ => 1);
            var power = market.Close(world, month, flows, ships, events);
            if (i <= 12) annualGeneration += power.Countries.Values.Sum(b => b.Generation);
            if (i == 12) Assert.InRange(annualGeneration / scenario.EnergyOrigins.Values.Sum(b => b.Generation.Sum()), .95, 1.05);
            discovery |= power.Countries.Values.Any(b => b.Fuels.Any(f => f.Discovery > 0));
            if (i is 1 or 60 or 120 or 300 or 600)
            {
                Check(power, world.Power);
                var books = power.Countries.Values;
                var ratio = books.Sum(b => b.Used) / books.Sum(b => b.Demand);
                Assert.InRange(ratio, .9, 1);
                Assert.All(power.Prices, x => Assert.InRange(x, .45, 3.5));
                Assert.All(books, b => Assert.InRange(b.History.Length, 1, 60));
            }
            world = world with { Power = power };
        }
        Assert.True(discovery);
        Assert.Contains(events, e => e.Type == "EnergyAccident");
        Assert.Contains(world.Power!.Countries.Values, b => b.Plants[6].Capacity > 0);
    }
}
