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
        Assert.Equal("Vltava", opening["CZ-10"].River);
        Assert.Contains("Vltava", opening["CZ-20"].River);
        Assert.Contains("Elbe", opening["CZ-20"].River);
        Assert.Equal("Yangtze", opening["CN-SH"].River);
        Assert.Equal("Mississippi", opening["US-LA"].River);
        AssertOpeningReferences(scenario, opening);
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
                if (r.Transport.RailAccess == 0) Assert.Equal(0, a.RailTonneKm);
            });
            var prague = world.Regions.Single(r => r.Id == "CZ-10").Transport!;
            Assert.True(prague.Activity!.CarKm > 0);
            Assert.True(prague.Activity.RailTonneKm > 0);
            Assert.True(prague.Activity.FuelLitres > 0);
            var billing = world.Regions.Sum(r => r.Accounts!.Expenditure.PublicInvestment / rates[owner[r.Id].CurrencyId]);
            var projects = world.PublicProjects!.Value.Sum(p => p.LastSpendMillionsUsd);
            var transport = world.Regions.Sum(r => r.Transport!.Project?.LastSpendMillionsUsd ?? 0);
            // Fleet and equipment renewal is public fixed investment too.
            // It must never be credited to a named construction contract.
            var equipment = world.Regions.Sum(r => r.Accounts!.CapitalRenewal / rates[owner[r.Id].CurrencyId]);
            Assert.True(equipment > 0);
            Assert.Equal(billing, projects + transport + equipment, 6);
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
        Assert.Equal(.55 * elbe.RiverTonneKm / (elbe.RiverTonneKm + elbe.RoadTonneKm + elbe.RailTonneKm), elbe.RiverSaving, 8);
        var road = world.Regions.First(r => r.Transport!.Project != null).Transport!;
        Assert.Equal(road, JsonSerializer.Deserialize<RegionalTransport>(JsonSerializer.Serialize(road)));
    }

    private static void AssertOpeningReferences(Scenario scenario, Dictionary<string, RegionalTransport> opening)
    {
        var groups = scenario.History!.LandTransport!;
        Assert.Equal(810, groups.SelectMany(g => g.Regions).Distinct().Count());
        var regions = scenario.Countries.SelectMany(c => c.Regions).ToDictionary(r => r.Id);
        foreach (var row in groups)
        {
            var cars = row.Regions.Sum(id => regions[id].Population * opening[id].CarsPerThousand / 1000);
            if (row.Cars is { } count) Assert.Equal(count, cars, 6);
            if (row.CarsPerThousand is { } rate)
                Assert.Equal(rate, cars * 1000 / row.Regions.Sum(id => regions[id].Population), 7);
        }
        Assert.Equal(451, opening["CZ-10"].CarsPerThousand);
        Assert.Equal(352, opening["SK-BL"].CarsPerThousand);
        Assert.Equal(334, opening["GB-LONDON"].CarsPerThousand);
        Assert.Equal(1_486_400_000d / regions["PL-MZ"].Population, opening["PL-MZ"].CarsPerThousand, 7);
        Assert.Equal(100 * (1 - Math.Exp(-40 * 10 / regions["CZ-10"].AreaKm2)), opening["CZ-10"].MotorwayAccess, 7);
        Assert.Equal(100 * (1 - Math.Exp(-10 * 184 / regions["CZ-10"].AreaKm2)), opening["CZ-10"].RailAccess, 7);
        Assert.Equal(0, opening["CZ-52"].MotorwayAccess);
        Assert.Equal(0, opening["PL-MZ"].MotorwayQuality);
        Assert.Equal(0, opening["GR-K"].RailAccess);
        Assert.Equal(0, opening["GR-K"].RailQuality);
        Assert.True(opening["SK-BL"].RailAccess > 0);
        Assert.True(opening["CZ-64"].MotorwayAccess > 0);
        Assert.NotEqual(opening["CZ-31"].CarsPerThousand, opening["CZ-32"].CarsPerThousand);
        Assert.Null(groups.Single(row => row.Geo == "ITC2").CarsPerThousand);
        var states = groups.Where(g => g.AnnualCarKm != null).ToArray();
        Assert.Equal(51, states.Length);
        Assert.Equal(132_432_044, states.Sum(g => g.Cars!.Value));
        Assert.Equal(1_569_270, states.Sum(g => g.AnnualCarKm!.Value) / 1_609_344, 6);
        Assert.Equal(197_070, states.Single(g => g.Geo == "US-DC").Cars);
        Assert.Null(states.Single(g => g.Geo == "US-AK").MotorwayKm);
        var puertoRico = groups.Single(g => g.Geo == "PRI");
        Assert.Equal(2_048_388, puertoRico.Cars);
        Assert.Null(puertoRico.AnnualCarKm);
        Assert.Null(puertoRico.MotorwayKm);
        var profiles = regions.Keys.Zip(TransportMonth.Opening(scenario)).ToDictionary();
        var litres = 0d;
        foreach (var state in states)
        {
            var profile = profiles[state.Geo];
            var traffic = TransportMonth.Traffic(profile.Network, state.AnnualCarKm!.Value, 0, 0, profile.CarLitresPerKm);
            litres += traffic.FuelLitres;
            Assert.InRange(profile.VisitorMileage, 0, profile.Mileage);
        }
        Assert.Equal(73_160_453, litres / 3785.412, 6);
        var california = profiles["US-CA"];
        var annualTrips = scenario.Tourism!.Links.Where(l => l.Mode == "road" &&
            (l.FromRegionId == "US-CA" || l.ToRegionId == "US-CA")).Sum(l => l.AnnualDayDemand + l.AnnualOvernightDemand);
        var caCars = states.Single(row => row.Geo == "US-CA").Cars!.Value;
        Assert.True(annualTrips > 0);
        Assert.Equal(annualTrips * 85 / 2.2 / caCars / 12, california.VisitorMileage, 7);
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
