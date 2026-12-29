using WorldSim.Core;
using WorldSim.Server;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void FreightLayerKeepsRegionalFoodSeparateFromBothKindsOfSeaBooking()
    {
        var network = new CivilTransportDefinition([
            new("p", "West", "port", "a", 0, 0, new(0, 0, 100)),
            new("q", "East", "port", "b", 0, 0, new(0, 0, 100))
        ], [new("food", "p", "q")], null);
        var book = new FoodMarketState(2, [
            new("a", "b", 100, 91), new("b", "c", 100, 93, new("q", "p")),
            new("a", "d", 100, 0), new("b", "a", 100, 4), new("c", "a", 10, 5),
            new("a", "c", 100, 20), new("c", "d", 20, 1)
        ]);
        var atlas = new RegionalFoodAtlas(network, book, new() { ["a"] = "A", ["b"] = "B", ["c"] = "A", ["d"] = "D" });
        var stores = new Dictionary<string, FreightStores> { ["D"] = new(null, null) };
        stores["D"].Include("d", new(10, 0, 0, 0, 8, 0, 1, null), 31);
        var global = atlas.Select(null, 36, stores);
        Assert.Equal(0d, Assert.Single(global.Deliveries, row => row.To == "d").DestinationDays);
        Assert.Null(Assert.Single(atlas.Select("D", 10, stores).Deliveries).DestinationDays);
        Assert.Equal(4, global.Count);
        Assert.Equal(30, global.Units);
        Assert.Equal(25, global.Domestic);
        Assert.Null(global.Imports);
        Assert.Null(global.Exports);
        var local = atlas.Select("A", 3);
        Assert.Equal(4, local.Count);
        Assert.Equal(30, local.Units);
        Assert.Equal(4, local.Imports);
        Assert.Equal(1, local.Exports);
        Assert.Equal(25, local.Domestic);
        Assert.Equal(new double[] { 20, 4, 1 }, local.Deliveries.Select(d => d.Units));
        Assert.Equal(4, atlas.Select("B", 64).Exports);
        var other = Assert.Single(atlas.Select("D", 64).Deliveries);
        Assert.Equal("A", other.Seller);
        Assert.Equal("D", other.Buyer);
        Assert.Equal(20, other.Capacity);
    }

    [Theory]
    [InlineData("CZE")]
    [InlineData("JPN")]
    public void FreightLayerReconcilesNationalWarehousesAndLeavesTheGlobalViewSmall(string country)
    {
        var world = February.Value;
        var freight = FreightAtlas.View(Scenario, world, null)!;
        Assert.Null(freight.Movements);
        Assert.Null(freight.FoodDays);
        var local = FreightAtlas.View(Scenario, world, country)!;
        var cover = Assert.Single(local.Reserves, c => c.Country == country);
        var days = DateTime.DaysInMonth(local.Month.Year, local.Month.Month);
        var regions = Scenario.Countries.Single(c => c.Id == country).Regions.Select(r => r.Id).ToHashSet();
        var diet = world.Regions.Where(r => regions.Contains(r.Id) && r.Accounts?.Food?.Demand > 0)
            .ToDictionary(r => r.Id, r => r.Accounts!.Food!);
        Assert.NotEmpty(diet);
        Assert.Equal(diet.Count, local.FoodDays!.Count);
        foreach (var (id, foodAccount) in diet)
            Assert.Equal(days * foodAccount.ClosingStock / foodAccount.Demand, local.FoodDays[id], 8);
        Assert.Same(local, FreightAtlas.View(Scenario, world, diet.Keys.First()));
        var expected = new[] { cover.Oil, cover.Gas, cover.Coal, cover.Products };
        var fuels = world.Power!.Countries[country].Fuels;
        var movements = local.Movements!;
        Assert.Equal(5, movements.Count);
        foreach (var m in movements.Values)
            Assert.Equal(m.Opening + m.Production + m.Arrived + m.AidReceived,
                m.Sent + m.AidSent + m.Used + m.Loss + m.Closing, 7);
        var kinds = new[] { "oil", "lng", "coal", "products" };
        for (var k = 0; k < kinds.Length; k++)
        {
            var fuel = movements[kinds[k]];
            Assert.Equal(fuels[k].InTransit, fuel.InTransit);
            Assert.Equal(fuels[k].TargetStock, fuel.Target);
            Assert.Equal(fuels[k].Released, fuel.Released);
            if (fuel.Demand > 0) Assert.Equal(expected[k]!.Value, days * fuel.Closing / fuel.Demand, 8);
        }
        var food = movements["food"];
        Assert.Null(food.Target);
        Assert.Equal(cover.Food!.Value, days * food.Closing / food.Demand, 8);
        var pending = (world.CivilTransport!.Maritime!.Afloat ?? [])
            .Where(b => b.Order.Traffic == "food" && b.Order.Buyer == country);
        Assert.Equal(pending.Where(b => !b.Order.Relief).Sum(b => b.Quantity), food.InTransit, 8);
        Assert.Equal(pending.Where(b => b.Order.Relief).Sum(b => b.Quantity), food.AidInTransit, 8);
    }

    [Fact]
    public void FreightLayerKeepsRegionalTransfersAndPendingDonationsOutOfConsumption()
    {
        var stores = new FreightStores(null, null);
        Assert.Null(stores.Movements());
        stores.Include("B1", new(10, 5, 6, 2, 8, 41, 1, null, AidReceived: 2, StorageLoss: 2), 29);
        stores.Include("B2", new(20, 12, 2, 6, 20, 28, 1, null, AidSent: 1), 29);
        stores.Include("B3", new(0, 0, 0, 0, 0, 0, 1, null), 29);
        Assert.Equal(2, stores.FoodDays!.Count);
        Assert.Equal(29 * 4.1, stores.FoodDays["B1"], 8);
        var shipment = new CargoBatch(new("food", "A", "B", "B1"), new(2000, 1, 1),
            "port-a", "port-b", [], 7, 42, 30, 12, 0, false);
        stores.OnWater(shipment);
        stores.OnWater(shipment with { Order = shipment.Order with { Relief = true }, Quantity = 5 });
        var food = Assert.Single(stores.Movements()!).Value;
        Assert.Equal(81, food.Opening);
        Assert.Equal(8, food.Arrived);
        Assert.Equal(8, food.Sent);
        Assert.Equal(7, food.InTransit);
        Assert.Equal(5, food.AidInTransit);
        Assert.Equal(2, food.AidReceived);
        Assert.Equal(1, food.AidSent);
        Assert.Equal(28, food.Used);
        Assert.Equal(69, stores.Cover("B", 30).Food);
    }

    [Fact]
    public void FreightLayerKeepsDiversionProgressSeparateFromTheWholeJourney()
    {
        var world = February.Value;
        var current = world.CivilTransport!.Maritime!;
        var source = current.Ports.First(p => p.CountryId == "CHN");
        var target = current.Ports.First(p => p.CountryId == "DEU");
        var cargo = new CargoBatch(new("oil", "CHN", "DEU"), current.Month,
            source.TerminalId, target.TerminalId, ["Malacca", "Cape of Good Hope"], 2, 10, 41, 25, 0, true, 1)
        { Turn = new(80, 5, 1, 10) };
        FreightLane Lane(CargoBatch second)
        {
            var month = current with { Afloat = [cargo, second], Shipments = [] };
            var state = world with { CivilTransport = world.CivilTransport with { Maritime = month } };
            return Assert.Single(FreightAtlas.View(Scenario, state, "DEU")!.Lanes);
        }
        var same = Lane(cargo with { Sailed = 19, ValueUsd = 30 });
        Assert.Equal(40, same.Afloat);
        Assert.Equal(20.5 / 41, same.Progress, 8);
        Assert.Equal(.35, same.Turn!.Progress, 8);
        Assert.Equal(1, same.Turn.Passed);
        Assert.Null(Lane(cargo with { Turn = null }).Turn);
        Assert.Null(Lane(cargo with { Turn = new(82, 6, 1, 11) }).Turn);
    }

    [Theory]
    [InlineData("DEU")]
    [InlineData("CHN")]
    public void FreightLayerKeepsSmallTransitAndExportsInADenseImportMarket(string country)
    {
        var world = February.Value;
        var current = world.CivilTransport!.Maritime!;
        var home = current.Ports.First(p => p.CountryId == country);
        var away = current.Ports.Where(p => p.CountryId != country).Take(80).ToArray();
        Assert.Equal(80, away.Length);
        const string passage = "Suez";
        var lanes = away.Select(p => new SeaFreight("food", p.TerminalId, home.TerminalId,
            10, 1, [passage], 12, 0, false, 0)).ToList();
        lanes.Add(lanes[0] with { Buyer = "AUT", ValueUsd = 2 });
        lanes.Add(lanes[0] with { From = home.TerminalId, To = away[0].TerminalId, ValueUsd = 1 });
        var data = current with { Afloat = [], Shipments = [.. lanes] };
        world = world with { CivilTransport = world.CivilTransport with { Maritime = data } };

        Assert.Null(Assert.Single(FreightAtlas.View(Scenario, world, null)!.Totals).Directions);
        var view = FreightAtlas.View(Scenario, world, country)!;
        Assert.Equal(64, view.Lanes.Length);
        Assert.Contains(view.Lanes, x => x.Buyer == "AUT");
        Assert.Contains(view.Lanes, x => x.Seller == country);
        foreach (var total in new[] { Assert.Single(view.Totals), Assert.Single(view.Through[passage]) })
        {
            Assert.Equal(82, total.Count);
            Assert.Equal(803, total.Sent);
            var parts = total.Directions!;
            Assert.Equal(800, parts["imports"].Arrived);
            Assert.Equal(1, parts["exports"].Arrived);
            Assert.Equal(2, parts["transit"].Arrived);
            Assert.Equal(total.Count, parts.Values.Sum(p => p.Count));
        }
    }

    [Theory]
    [InlineData("CHN")]
    [InlineData("USA")]
    public void FreightLayerKeepsAnIdlePortWithAQueueOrConstructionWithoutInventingCapacity(string country)
    {
        var world = February.Value;
        var transport = world.CivilTransport!;
        var month = transport.Maritime!;
        var port = month.Ports.Where(p => p.CountryId == country).MaxBy(p => p.Capacity)!;
        var site = Scenario.CivilTransport!.Terminals.Single(t => t.Id == port.TerminalId);
        var index = world.Regions.Index().Single(t => t.Item.Id == site.RegionId).Index;
        var region = world.Regions[index];
        var network = region.Transport ?? new RegionalTransport(0, 0, 0, 0, 0, null);
        var idle = port with { Handled = 0, Waiting = 0, CongestedMonths = 0 };
        FreightView Observe(PortReport p, RegionalTransport works, string? selected = null)
        {
            var empty = month with { Ports = [p], Afloat = [], Shipments = [] };
            var state = world with
            {
                Regions = world.Regions.SetItem(index, region with { Transport = works }),
                CivilTransport = transport with { Maritime = empty }
            };
            var view = FreightAtlas.View(Scenario, state, selected)!;
            Assert.Empty(view.Lanes);
            return view;
        }

        network = network with { Project = null, PortImprovement = 0 };
        Assert.Empty(Observe(idle, network).Ports);
        var closed = idle with { Capacity = 0, Waiting = 2 };
        var blocked = Assert.Single(Observe(closed, network, country).Ports);
        Assert.True(blocked.Closed);
        Assert.Equal(20, blocked.WaitingUsd);
        Assert.Empty(Observe(closed, network, "CZE").Ports);

        var expanding = network with { Project = new("cargoPort", month.Month, 30, 50, 20) };
        var work = Assert.Single(Observe(idle, expanding).Ports);
        Assert.Equal(.4, work.ExpansionPaid);
        Assert.Equal(0, work.ExtraCapacity);
        var complete = network with { PortImprovement = 12 };
        var finished = Assert.Single(Observe(idle, complete).Ports);
        Assert.Null(finished.ExpansionPaid);
        Assert.Equal(.12, finished.ExtraCapacity);
        Assert.False(finished.Closed);
    }
}
