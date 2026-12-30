using WorldSim.Data;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed class FoodImportTests
{
    [Fact]
    public void SingaporeAndSouthKoreaUseSharedFoodPortsAndNoInventedOverlandBorder()
    {
        var scenario = ScenarioLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "scenarios", "00-world.json"));
        var market = scenario.FoodMarket!;
        var owners = scenario.Countries.SelectMany(c => c.Regions.Select(r => (r.Id, Country: c.Id)))
            .ToDictionary(r => r.Id, r => r.Country);
        var terminals = scenario.CivilTransport!.Terminals.ToDictionary(t => t.Id);
        var portRoutes = scenario.CivilTransport.Connections.Where(c => c.Traffic == "food")
            .Select(c => (terminals[c.FromTerminalId].RegionId, terminals[c.ToTerminalId].RegionId)).ToHashSet();
        var koreanTrade = market.Links.Where(l => (owners[l.FromRegionId] == "KOR") != (owners[l.ToRegionId] == "KOR")).ToArray();
        Assert.All(koreanTrade, link => Assert.True(link.Shipping is { FromPort: not null, ToPort: not null } ||
            portRoutes.Contains((link.FromRegionId, link.ToRegionId))));
        Assert.Contains(koreanTrade, link => owners[link.FromRegionId] == "PRK" && portRoutes.Contains((link.FromRegionId, link.ToRegionId)));
        Assert.Contains(koreanTrade, link => owners[link.FromRegionId] == "CHN" && link.Shipping != null);

        Check("SGP", 5, 1503.270, .90);
        Check("KOR", 17, 14875.919, .49);

        // Empty stocks make both importers compete for the same suppliers.
        var engine = new WorldEngine(scenario);
        var state = engine.Create();
        state = state with
        {
            Regions = [.. state.Regions.Select(r => owners[r.Id] is "SGP" or "KOR" ? r with { FoodStock = 0 } : r)]
        };
        while (state.Date < scenario.Start.AddMonths(1)) state = engine.Advance(state, true);
        var deliveries = state.FoodMarket!.Flows.Where(f => f.Delivered > 0).ToArray();
        foreach (var id in new[] { "KOR", "SGP" })
        {
            Assert.Contains(deliveries, f => owners[f.FromRegionId] == "USA" && owners[f.ToRegionId] == id);
            Assert.Contains(deliveries, f => owners[f.FromRegionId] == "CHN" && owners[f.ToRegionId] == id);
        }
        Assert.All(state.CivilTransport!.Terminals, t => Assert.True(t.Handled.Food <= t.Available.Food + 1e-8));

        void Check(string id, int count, double annual, double share)
        {
            var buyers = market.Regions.Where(r => owners[r.RegionId] == id).ToArray();
            Assert.Equal(count, buyers.Length);
            Assert.Equal(annual, buyers.Sum(b => b.MonthlyDemand) * 12, 6);
            Assert.Equal(annual * (1 - share), buyers.Sum(b => b.AnnualHarvest), 6);
            var incoming = market.Links.Where(l => owners[l.FromRegionId] != id && owners[l.ToRegionId] == id).ToLookup(l => l.ToRegionId);
            foreach (var buyer in buyers)
            {
                var links = incoming[buyer.RegionId];
                Assert.True(links.Sum(l => l.MonthlyCapacity) >= buyer.MonthlyDemand * share - 1e-8);
                Assert.Contains(links, link => link.FlexibleImport && link.Shipping != null);
            }
        }
    }

    [Fact]
    public void JapanImportsThroughSharedFoodPortsAndKeepsTheTradeBalance()
    {
        var scenario = ScenarioLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "scenarios", "00-world.json"));
        var market = scenario.FoodMarket!;
        var owners = scenario.Countries.SelectMany(c => c.Regions.Select(r => (r.Id, Country: c.Id)))
            .ToDictionary(r => r.Id, r => r.Country);
        var ports = scenario.CivilTransport!.Terminals.ToDictionary(t => t.Id);
        var buyers = market.Regions.Where(r => owners[r.RegionId] == "JPN").ToArray();
        var routes = market.Links.Where(l => owners[l.ToRegionId] == "JPN" && l.Shipping != null &&
            owners[l.FromRegionId] is "USA" or "CHN" or "FRA" or "THA").ToArray();
        Assert.Equal(47, buyers.Length);
        // The benchmark represents contracted imports. Spare port capacity
        // allows domestic redistribution and replacement purchases after a bad harvest.
        Assert.Equal(1905.6333, .60 * buyers.Sum(b => b.MonthlyDemand), 4);
        Assert.All(routes, route => Assert.True(route.FlexibleImport));
        foreach (var buyer in buyers)
        {
            var links = routes.Where(l => l.ToRegionId == buyer.RegionId).ToArray();
            var deficit = Math.Max(0, buyer.MonthlyDemand - buyer.AnnualHarvest / 12);
            Assert.Equal(.60 * buyer.MonthlyDemand * 1.95 + Math.Max(0, deficit - .60 * buyer.MonthlyDemand),
                links.Sum(l => l.MonthlyCapacity), 7);
            Assert.All(links, link =>
            {
                Assert.Equal(owners[link.FromRegionId], owners[ports[link.Shipping!.FromPort!].RegionId]);
                Assert.Equal("JPN", owners[ports[link.Shipping.ToPort!].RegionId]);
            });
        }
        // Spare routes compete for the same berths. Firm orders must fit even
        // at measured ports whose capacities cannot be increased by calibration.
        var firmShare = buyers.ToDictionary(b => b.RegionId, b => .60 * b.MonthlyDemand /
            routes.Where(l => l.ToRegionId == b.RegionId).Sum(l => l.MonthlyCapacity));
        foreach (var group in routes.GroupBy(l => l.Shipping!.ToPort!))
            Assert.True(ports[group.Key].MonthlyCapacity.Food >=
                group.Sum(l => l.MonthlyCapacity * firmShare[l.ToRegionId]) - 1e-8);

        // Start Japan empty to make an urgent purchase in the first ordinary month.
        var engine = new WorldEngine(scenario);
        var state = engine.Create();
        state = state with
        {
            Regions = [.. state.Regions.Select(r => owners[r.Id] == "JPN" ? r with { FoodStock = 0 } : r)]
        };
        while (state.Date < scenario.Start.AddMonths(1)) state = engine.Advance(state, true);
        var inbound = state.FoodMarket!.Flows.Where(f => owners[f.ToRegionId] == "JPN" &&
            owners[f.FromRegionId] != "JPN" && f.Delivered > 0).ToArray();
        Assert.Contains(inbound, f => owners[f.FromRegionId] == "USA" && f.ToRegionId != "JP-13");
        Assert.True(inbound.Select(f => f.ToRegionId).Distinct().Count() > 1);
        var food = state.Regions.Where(r => owners[r.Id] == "JPN").Select(r => r.Accounts!.Food!).ToArray();
        var outbound = state.FoodMarket.Flows.Where(f => owners[f.FromRegionId] == "JPN" && owners[f.ToRegionId] != "JPN");
        var bound = state.CivilTransport!.Maritime!.Afloat!.Value
            .Where(b => b.Order.Traffic == "food" && !b.Order.Relief && b.Order.Buyer == "JPN").ToArray();
        Assert.NotEmpty(bound);
        Assert.Equal(inbound.Sum(f => f.Delivered) - outbound.Sum(f => f.Delivered),
            food.Sum(f => f.Imports - f.Exports) + bound.Sum(b => b.Quantity), 7);
        var orders = state.FoodMarket.Flows.ToLookup(f => f.ToRegionId);
        foreach (var region in state.Regions.Where(r => owners[r.Id] == "JPN"))
            Assert.Equal(orders[region.Id].Sum(f => f.Delivered),
                region.Accounts!.Food!.Imports + bound.Where(b => b.Order.Region == region.Id).Sum(b => b.Quantity), 7);
        Assert.All(state.CivilTransport!.Terminals, terminal =>
            Assert.True(terminal.Handled.Food <= terminal.Available.Food + 1e-8));
    }
}
