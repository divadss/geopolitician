using System.Text.Json;
using WorldSim.Core;
using WorldSim.Data;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed class RegionalTransportTests
{
    private static Scenario Load() => ScenarioLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "scenarios", "00-world.json"));

    [Fact]
    public void MonthlyTransportUsesTheSameFuelAndConstructionBooks()
    {
        var scenario = Load();
        var engine = new WorldEngine(scenario);
        var world = engine.Create();
        var owner = scenario.Countries.SelectMany(c => c.Regions.Select(r => (r.Id, Country: c))).ToDictionary();
        var opening = world.Regions.ToDictionary(r => r.Id, r => r.Transport!);
        Assert.All(opening.Values, n =>
        {
            Assert.Null(n.Activity);
            Assert.InRange(n.MotorwayAccess, 0, 100);
            Assert.InRange(n.MotorwayQuality, 0, 100);
            Assert.InRange(n.RailAccess, 0, 100);
            Assert.InRange(n.RailQuality, 0, 100);
            Assert.InRange(n.CarsPerThousand, 0, 800);
        });
        Assert.Equal("Danube", opening["SK-BL"].River);
        Assert.Equal("Rhine", opening["CH-BS"].River);
        Assert.Equal("Elbe", opening["CZ-42"].River);
        Assert.Null(opening["CZ-10"].River);
        Assert.Equal("Yangtze", opening["CN-SH"].River);
        Assert.Equal("Mississippi", opening["US-LA"].River);
        for (var month = 1; month <= 2; month++)
        {
            var rates = world.Currencies.ToDictionary(c => c.Id, c => c.UnitsPerDollar);
            while (world.Date < scenario.Start.AddMonths(month)) world = engine.Advance(world, true);
            foreach (var group in world.Regions.GroupBy(r => owner[r.Id].Id))
            {
                var litres = group.Sum(r => r.Transport!.Activity!.FuelLitres);
                var used = world.Power!.Countries[group.Key].Fuels[3].Used;
                Assert.InRange(litres * TransportMonth.TwhPerLitre, 0, used + 1e-8);
            }
            Assert.All(world.Regions, r =>
            {
                var a = r.Transport!.Activity!;
                Assert.Equal(world.Date.AddMonths(-1), a.Month);
                Assert.InRange(a.Navigability, 0, 1);
                Assert.Equal(opening[r.Id].RailAccess, r.Transport.RailAccess);
                if (r.Transport.River is null) Assert.Equal(0, a.RiverTonneKm);
            });
            var billing = world.Regions.Sum(r => r.Accounts!.Expenditure.PublicInvestment / rates[owner[r.Id].CurrencyId]);
            var projects = world.PublicProjects!.Value.Sum(p => p.LastSpendMillionsUsd);
            var transport = world.Regions.Sum(r => r.Transport!.Project?.LastSpendMillionsUsd ?? 0);
            Assert.Equal(billing, projects + transport, 6);
            if (month == 2)
            {
                Assert.True(transport > 0);
                var durations = world.Regions.Select(r => r.Transport!.Project)
                    .Where(p => p?.Kind == "motorwayAccess").Select(p => p!.ConstructionMonths).Distinct().ToArray();
                Assert.True(durations.Length > 1);
                Assert.All(durations, duration => Assert.InRange(duration, 42, 54));
            }
        }
        var elbe = world.Regions.Single(r => r.Id == "CZ-42").Transport!.Activity!;
        Assert.True(elbe.RiverTonneKm > 0);
        Assert.Equal(.28 * .55 * elbe.Navigability, elbe.RiverSaving, 8);
        var road = world.Regions.First(r => r.Transport!.Project != null).Transport!;
        Assert.Equal(road, JsonSerializer.Deserialize<RegionalTransport>(JsonSerializer.Serialize(road)));
    }

    [Fact]
    public void WaterConditionsAndModalShiftChangeCostsAndFuel()
    {
        Assert.Equal((1d, null), TransportMonth.Navigation(7, 50, 0, 1, .5));
        Assert.Equal("ice", TransportMonth.Navigation(1, 50, -3, 1, .2).Reason);
        Assert.Null(TransportMonth.Navigation(7, 50, -3, 1, .2).Reason);
        Assert.Equal("flood", TransportMonth.Navigation(5, 50, 1, 1.35, .6).Reason);
        Assert.Equal("drought", TransportMonth.Navigation(8, 50, 1, .6, .5).Reason);
        var network = new RegionalTransport(40, 60, 75, 65, 200, "Danube");
        var dry = TransportMonth.Traffic(network, 250, 300, 0);
        var wet = TransportMonth.Traffic(network, 250, 300, .28);
        Assert.Equal(300, wet.RoadTonneKm + wet.RailTonneKm + wet.RiverTonneKm, 8);
        Assert.True(wet.FuelLitres < dry.FuelLitres);
        Assert.True(wet.FuelLitres < TransportMonth.Traffic(network, 250, 600, .28).FuelLitres);
        Assert.True(TransportBaseline.Cars("CZE", 4500, network) < TransportBaseline.Cars("CZE", 9000, network));
        Assert.True(TransportBaseline.Cars("CZE", 4500, network with { RailAccess = 0 }) >
            TransportBaseline.Cars("CZE", 4500, network));
    }

    [Fact]
    public void ProjectPausesAndOnlyImprovesTheScoreAfterTheLastPayment()
    {
        var scenario = Load();
        var opening = new WorldEngine(scenario).Create();
        var date = scenario.Start;
        var network = new RegionalTransport(30, 60, 40, 55, 180, null,
            Project: new("railQuality", date, 30, 30));
        for (var i = 0; i < 31; i++)
        {
            var world = opening with { Regions = [opening.Regions[0] with { Transport = network }] };
            var order = TransportConstruction.Plan(world, [0], [0], date, i == 0 ? 0 : 5, false, scenario.EventSeed);
            if (i == 0)
            {
                Assert.Null(order);
                continue;
            }
            Assert.NotNull(order);
            var payment = order.Limit / world.Currencies[0].UnitsPerDollar;
            Assert.Equal(1, payment, 8);
            network = order.Settle(network, payment, date.AddMonths(i));
            Assert.Equal(i == 30 ? 64 : 55, network.RailQuality);
            Assert.Equal(i == 30, network.Project!.CompletedOn.HasValue);
            Assert.Equal(40, network.RailAccess);
        }
    }
}
