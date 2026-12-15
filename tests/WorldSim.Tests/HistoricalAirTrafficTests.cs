using WorldSim.Data;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed class HistoricalAirTrafficTests
{
    [Fact]
    public void HeathrowVisitsUseTheHistoricalTerminalsInBothDirectionsAtTheJanuaryClose()
    {
        var scenario = ScenarioLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "scenarios", "00-world.json"));
        var engine = new WorldEngine(scenario);
        var world = engine.Create();
        while (world.Date < scenario.Start.AddMonths(1)) world = engine.Advance(world, true);

        const string london = "GB-LONDON";
        var airports = scenario.CivilTransport!.Terminals.Where(t => t.Mode == "airport").ToDictionary(t => t.RegionId);
        Assert.Equal("airport-london-heathrow", airports[london].Id);
        Assert.Equal(6_300_000, airports[london].MonthlyCapacity.Passengers);
        var transport = world.CivilTransport!;
        var destinations = new[]
        {
            ("CZ-10", "airport-prague-ruzyne", 516_667, 25_000, 92.20),
            ("PL-MZ", "airport-waw", 400_926, 24_000, 129.81),
            ("DE-HE", "airport-frankfurt", 4_533_629, 95_000, 57.77),
            ("JP-12", "airport-nrt", 2_579_218, 59_000, 847.45),
            ("SG-04", "airport-singapore-changi", 3_666_667, 53_000, 961.53)
        };
        foreach (var (region, id, passengers, seats, fare) in destinations)
        {
            var terminal = airports[region];
            Assert.Equal(id, terminal.Id);
            Assert.Equal(passengers, terminal.MonthlyCapacity.Passengers);
            Assert.Equal(0, terminal.MonthlyCapacity.Energy + terminal.MonthlyCapacity.Food);
            foreach (var (from, to) in new[] { (london, region), (region, london) })
            {
                var route = Assert.Single(scenario.Tourism!.Links, l => l.FromRegionId == from && l.ToRegionId == to);
                Assert.Equal("air", route.Mode);
                Assert.Equal(seats, route.MonthlyCapacity);
                Assert.Equal(fare, route.FareUsd, 2);
                Assert.Equal(region is "JP-12" or "SG-04", route.AnnualDayDemand == 0);
                if (region == "CZ-10")
                    Assert.Equal(from == london ? 48_717 : 33_011, route.AnnualDayDemand + route.AnnualOvernightDemand);
                Assert.Equal(to switch { london => 4, "CZ-10" => 3, "PL-MZ" or "DE-HE" => 2, _ => 9 }, route.NightsPerStay);

                var flow = Assert.Single(world.Tourism!.Flows, f => f.FromRegionId == from && f.ToRegionId == to);
                Assert.True(flow.CrossBorder && flow.OvernightTrips > 0, $"{from} to {to}");
                Assert.Equal(flow.OvernightTrips * route.NightsPerStay, flow.BedNights);
                var trips = flow.OvernightTrips + flow.DayTrips;
                Assert.InRange(trips, 1, seats);
                Assert.Equal(trips * fare / 1_000_000, flow.FareRevenueUsd, 9);
                var movement = Assert.Single(transport.Movements, m => m.Traffic == "passengers" &&
                    m.FromTerminalId == airports[from].Id && m.ToTerminalId == airports[to].Id);
                // The same flight also carries visitors whose journey starts or ends outside the airport region.
                var booked = world.Tourism.Flows.Where(f => f.Mode == "air" &&
                    (f.DepartureRegionId ?? f.FromRegionId) == from && (f.GatewayRegionId ?? f.ToRegionId) == to);
                Assert.Contains(flow, booked);
                Assert.Equal(booked.Sum(f => f.OvernightTrips + f.DayTrips), movement.Delivered);
            }
        }
        foreach (var region in destinations.Select(d => d.Item1).Append(london))
        {
            var id = airports[region].Id;
            var handled = Assert.Single(transport.Terminals, t => t.TerminalId == id);
            Assert.InRange(handled.Handled.Passengers, 1, handled.Available.Passengers);
            Assert.Equal(transport.Movements.Where(m => m.Traffic == "passengers" &&
                (m.FromTerminalId == id || m.ToTerminalId == id)).Sum(m => m.Delivered), handled.Handled.Passengers);
        }
    }

    [Fact]
    public void VisitorsUseCatalogAirportsAndContinueToTheirActualDestination()
    {
        var root = Path.Combine(AppContext.BaseDirectory, "data");
        var scenario = ScenarioLoader.Load(Path.Combine(root, "scenarios", "00-world.json"));
        var sites = HistoricalInfrastructure.Load(Path.Combine(root, "catalogs", "transport-2000.json")).Sites
            .Where(s => s.Kind == "airport").ToDictionary(s => s.Id);
        var airports = scenario.CivilTransport!.Terminals.Where(t => t.Mode == "airport").ToDictionary(t => t.RegionId);
        Assert.All(airports.Values, t =>
        {
            var site = sites[t.Id];
            Assert.Equal(site.Latitude, t.Latitude, 3);
            Assert.Equal(site.Longitude, t.Longitude, 3);
        });
        Assert.Equal(["CZ-10", "CZ-64"], airports.Keys.Where(id => id.StartsWith("CZ-", StringComparison.Ordinal)).Order());
        var engine = new WorldEngine(scenario);
        var world = engine.Create();
        while (world.Date < scenario.Start.AddMonths(1)) world = engine.Advance(world, true);
        var flights = world.Tourism!.Flows.Where(f => f.Mode == "air").ToArray();
        var manifests = world.CivilTransport!.Movements.Where(m => m.Traffic == "passengers")
            .ToDictionary(m => (m.FromTerminalId, m.ToTerminalId));
        foreach (var group in flights.GroupBy(f => (airports[f.DepartureRegionId ?? f.FromRegionId].Id,
                     airports[f.GatewayRegionId ?? f.ToRegionId].Id)))
            Assert.Equal(group.Sum(f => f.OvernightTrips + f.DayTrips), manifests[group.Key].Delivered);
        Assert.Contains(flights, f => f.Access is { Mode: "road", Km: > 0 } && f.OvernightTrips > 0);
        Assert.Contains(flights, f => f.Transfer is { Mode: "rail", Km: > 0 } && f.OvernightTrips > 0);
        var arrivals = flights.Where(f => f.ToRegionId == "CZ-63" && f.OvernightTrips > 0).ToArray();
        Assert.NotEmpty(arrivals);
        Assert.All(arrivals, f =>
        {
            Assert.True(f.GatewayRegionId is "CZ-10" or "CZ-64");
            Assert.True(f.Transfer is { Mode: "road" or "rail", Km: > 0 });
        });
        var stays = world.Tourism.Flows.Where(f => f.ToRegionId == "CZ-63").Sum(f => f.BedNights);
        Assert.Equal(stays, world.Regions.Single(r => r.Id == "CZ-63").Accounts!.Tourism!.BedNights);
    }

    [Fact]
    public void RegionalDestinationsUseReportedBedsStayLengthsAndApplicableSeasonality()
    {
        var root = Path.Combine(AppContext.BaseDirectory, "data");
        var scenario = ScenarioLoader.Load(Path.Combine(root, "scenarios", "00-world.json"));
        var tourism = scenario.Tourism!;
        var destinations = tourism.Destinations.ToDictionary(item => item.RegionId);
        Assert.Equal(191_811, destinations["GB-LONDON"].Beds);
        Assert.Equal(68_379, destinations["CZ-10"].Beds);
        Assert.Equal(30_479, destinations["PL-MZ"].Beds);
        Assert.Equal(214_613, destinations["DE-HE"].Beds);
        Assert.Equal(4_154, destinations["PT-20"].Beds);
        Assert.Equal(25_744, destinations["PT-30"].Beds);
        Assert.Equal(4_705_114d / 29_215_345, destinations["BE-BRU"].SeasonWeights[6], 12);
        Assert.Equal(57_781_800d / 280_124_560, destinations["FR-79"].SeasonWeights[6], 12);
        Assert.Equal(2_246_755d / 48_793_823, destinations["PL-MZ"].SeasonWeights[0], 12);
        Assert.Equal(10_845_252d / 281_756_468, destinations["GB-LONDON"].SeasonWeights[0], 12);
        Assert.Equal(0.0636180265, destinations["CZ-10"].SeasonWeights[0], 10);
        Assert.NotEqual(destinations["GB-LONDON"].SeasonWeights[0], destinations["FLK"].SeasonWeights[0]);
        Assert.NotEqual(destinations["FR-79"].SeasonWeights[6], destinations["FR-RE"].SeasonWeights[6]);
        Assert.NotEqual(destinations["NL-NH"].SeasonWeights[0], destinations["NL-BQ1"].SeasonWeights[0]);
        var regionOwners = scenario.Countries.SelectMany(c => c.Regions.Select(r => (r.Id, Owner: c.Id)))
            .ToDictionary(item => item.Id, item => item.Owner);
        using var catalog = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "catalogs", "visitor-accommodation-2000.json")));
        var regions = catalog.RootElement.EnumerateObject().ToDictionary(p => p.Name, p => p.Value);
        Assert.Equal(89, regions.Count);
        Assert.Equal(87, regions.Values.Count(item => item.TryGetProperty("foreignNights", out _)));
        foreach (var (id, item) in regions)
            Assert.Equal(item.GetProperty("beds").GetInt32(), destinations[id].Beds);
        foreach (var link in tourism.Links)
        {
            var domestic = regionOwners[link.FromRegionId] == regionOwners[link.ToRegionId];
            if (regions.TryGetValue(link.ToRegionId, out var item) &&
                item.TryGetProperty(domestic ? "domesticNights" : "foreignNights", out var nights))
                Assert.Equal(nights.GetInt32(), link.NightsPerStay);
        }
    }
}
