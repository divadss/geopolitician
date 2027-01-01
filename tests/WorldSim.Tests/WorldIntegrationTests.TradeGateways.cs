using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void RegionalTradeUsesTheShortDistanceAcrossTheDateLine()
    {
        var customer = WorldEngine.MarketLocation.At(179, 70);
        var overLine = WorldEngine.MarketLocation.At(-179, 70);
        var south = WorldEngine.MarketLocation.At(179, 69);
        var opposite = WorldEngine.MarketLocation.At(-1, -70);
        Assert.Equal(0, customer.SquaredDistance(customer));
        Assert.True(customer.SquaredDistance(overLine) < customer.SquaredDistance(south));
        Assert.Equal(4, customer.SquaredDistance(opposite), 10);
    }

    [Fact]
    public void RegionalTradeSharesBottlenecksAcrossBuyersAndSuppliers()
    {
        var received = new double[3];
        var sent = new double[3];
        WorldEngine.RegionalTransfers([100, -60, -40], [.5, 1, 1], received, sent);
        Assert.Equal<double>([0d, 30, 20], received);
        Assert.Equal<double>([50d, 0, 0], sent);
        WorldEngine.RegionalTransfers([-100, 60, 40], [.5, 1, 1], received, sent);
        Assert.Equal<double>([50d, 0, 0], received);
        Assert.Equal<double>([0d, 30, 20], sent);
        WorldEngine.RegionalTransfers([100, -60, -40], [1, 0, .5], received, sent);
        Assert.Equal<double>([0d, 0, 20], received);
        Assert.Equal<double>([20d, 0, 0], sent);
    }

    [Fact]
    public void RegionalTradeKeepsTheSameReceiptsAndSourcesInReverseDistrictOrder()
    {
        var world = February.Value;
        var engine = new WorldEngine(Scenario);
        var map = world.Regions.Select((r, i) => (r.Id, i)).ToDictionary(x => x.Id, x => x.i);
        var groups = Scenario.Countries.Select(c => c.Regions.Select(r => map[r.Id]).ToArray()).ToArray();
        WorldEngine.CrossBorder[] Close(int[][] regions, IReadOnlyDictionary<string, long>? presence = null)
        {
            var books = world.Countries.Select(_ => new WorldEngine.CrossBorder()).ToArray();
            engine.OtherCommerce(world, books, (_, _, _) => { }, regions, null, presence);
            return books;
        }
        var a = Close(groups);
        var b = Close(groups.Select(ids => ids.Reverse().ToArray()).ToArray());
        var tested = 0;
        foreach (var (i, book) in a.Index())
        {
            var local = book.Merchandise!.Regions;
            var reversed = b[i].Merchandise!.Regions.ToDictionary(r => r.Region);
            Assert.Equal(local.Sum(t => t.Delivered), local.Sum(t => t.Distributed), 7);
            foreach (var r in local)
            {
                var t = reversed[r.Region];
                Assert.InRange(Math.Abs(r.Delivered - t.Delivered), 0, 1e-8);
                Assert.InRange(Math.Abs(r.Distributed - t.Distributed), 0, 1e-8);
                Assert.InRange(Math.Abs(r.Price - t.Price), 0, 1e-8);
                if (r.Delivered <= 1e-8) continue;
                Assert.Equal(r.From, t.From);
                Assert.Contains(local, x => x.Region == r.From && x.Distributed > 0);
                tested++;
            }
        }
        Assert.True(tested > 100);

        // A departure changes local demand even while the opening atlas stays fixed.
        var moved = DisplacementLedger.PresenceChanges(world.Security, world.Migration);
        var empty = new List<string>();
        var countries = world.Countries.ToArray();
        foreach (var code in new[] { "CZE", "DEU" })
        {
            var index = Array.FindIndex(countries, c => c.Id == code);
            var locations = a[index].Merchandise!.Regions;
            var recipient = locations.MaxBy(r => r.Delivered)!;
            Assert.True(recipient.Delivered > 0);
            var source = locations.MaxBy(r => r.Distributed)!;
            var population = Scenario.Countries[index].Regions.Single(r => r.Id == recipient.Region).Population;
            moved[source.Region] = moved.GetValueOrDefault(source.Region) + population + moved.GetValueOrDefault(recipient.Region);
            moved[recipient.Region] = -population;
            empty.Add(recipient.Region);
        }
        var updated = Close(groups, moved).SelectMany(b => b.Merchandise!.Regions).ToDictionary(r => r.Region);
        foreach (var id in empty) Assert.Equal(0, updated[id].Delivered);
    }

    [Fact]
    public void MerchandiseRoadsRespectClosuresByEitherNeighbourAndKeepServices()
    {
        var world = February.Value;
        var engine = new WorldEngine(Scenario);
        var closed = world with
        {
            Countries = [.. world.Countries.Select(c => c.Id switch
            {
                "AUT" => Shut(c, "CZE"),
                "POL" => Shut(c, "DEU"),
                _ => c
            })]
        };
        var free = Run(world);
        var blocked = Run(closed);
        foreach (var (a, b) in new[] { ("AUT", "CZE"), ("POL", "DEU") })
        {
            var prior = Orders(free, a, b);
            var now = Orders(blocked, a, b);
            Assert.True(prior.Sum(Physical) > 0);
            Assert.Equal(0, now.Sum(Physical), 8);
            Assert.True(now.Sum(x => x.Goods.Skip(MerchandiseData.Goods).Sum()) > 0);
        }

        static double Physical(TradeInvoice order) => order.Goods.Take(MerchandiseData.Goods).Sum();

        static TradeInvoice[] Orders(Dictionary<string, WorldEngine.CrossBorder> reports, string a, string b) =>
            [.. reports[a].Merchandise!.Invoices.Where(x => x.Seller == b && x.Mode is "land" or "river"),
             .. reports[b].Merchandise!.Invoices.Where(x => x.Seller == a && x.Mode is "land" or "river")];

        Dictionary<string, WorldEngine.CrossBorder> Run(WorldState state)
        {
            var books = state.Countries.Select(_ => new WorldEngine.CrossBorder()).ToArray();
            engine.OtherCommerce(state, books, (_, _, _) => { }, null, null);
            return state.Countries.Index().ToDictionary(x => x.Item.Id, x => books[x.Index]);
        }
    }

    [Theory]
    [InlineData("BTN")]
    [InlineData("NPL")]
    public void MerchandisePortHostCanCloseAccessToAllDependentCorridors(string id)
    {
        var world = February.Value;
        var inland = new InlandTrade(Scenario);
        var host = world.Countries.Single(c => c.Id == "IND");
        var closed = world with { Countries = world.Countries.Replace(host, Shut(host, id)) };
        Assert.True(inland.Gateway(world, id)!.Value.Availability > 0);
        Assert.Equal(0, inland.Gateway(closed, id)!.Value.Availability);
    }

    private static CountryState Shut(CountryState c, string partner) => c with
    {
        Society = c.Society! with
        {
            Civic = c.Society.Civic! with { Relations = [new(partner, true, 1, 1, 0, 0, true, 0, 0, 1)] }
        }
    };

    [Fact]
    public void MerchandisePortClosuresDoNotStopBookedTrainsOrLocalDeliveries()
    {
        var world = February.Value;
        var engine = new WorldEngine(Scenario);
        var inland = new InlandTrade(Scenario);
        var closed = world with
        {
            CivilTransport = world.CivilTransport! with
            {
                Terminals = [.. world.CivilTransport.Terminals.Select(t => t with { Available = t.Available with { Food = 0 } })]
            },
            Countries = [.. world.Countries.Select(c => c.Id is "CZE" or "AUT" or "NPL" ? c with
            {
                Development = c.Development! with { Rural = c.Development.Rural! with { TransitAvailability = 0 } }
            } : c)]
        };
        var books = world.Countries.Select(_ => new WorldEngine.CrossBorder()).ToArray();
        engine.OtherCommerce(closed, books, (_, _, _) => { }, null, null);
        var shipments = new Dictionary<string, double>();
        var transitFees = new Dictionary<string, double>();
        var services = 0d;
        var shared = 0;
        foreach (var (index, book) in books.Index())
            foreach (var order in book.Merchandise?.Invoices ?? [])
            {
                var cargo = order.Goods.Take(MerchandiseData.Goods).Sum();
                var freight = order.Freight;
                if (order.Additional is { } extra)
                {
                    Assert.Equal("rail", order.Mode);
                    Assert.True(extra.Mode is "sea" or "mixed");
                    Assert.True(extra.Amount > 0 && extra.Amount < cargo);
                    Assert.True(extra.Freight > 0 && extra.Freight < freight);
                    Assert.True(extra.Days > 0);
                    Check(extra.Via, extra.Amount, extra.Freight);
                    cargo -= extra.Amount;
                    freight -= extra.Freight;
                    shared++;
                }
                Check(order.Via, cargo, freight);

                void Check(string? via, double value, double cost)
                {
                    if (via == null || via == order.Seller || via == world.Countries[index].Id ||
                        !world.Countries.Any(c => c.Id == via)) return;
                    shipments[via] = shipments.GetValueOrDefault(via) + value;
                    transitFees[via] = transitFees.GetValueOrDefault(via) + .26 * cost;
                    services += order.Goods.Skip(MerchandiseData.Goods).Sum();
                }
            }
        Assert.True(services > 0);
        Assert.True(shared > 0);
        foreach (var (index, country) in world.Countries.Index())
        {
            Assert.Equal(shipments.GetValueOrDefault(country.Id), books[index].TransitCargo, tolerance: 1e-8);
            Assert.Equal(transitFees.GetValueOrDefault(country.Id), books[index].TransitRevenue, tolerance: 1e-8);
        }
        foreach (var id in new[] { "CZE", "AUT", "NPL" })
        {
            Assert.True(inland.Gateway(world, id)!.Value.Availability > 0);
            Assert.Equal(0, inland.Gateway(closed, id)!.Value.Availability);
            var orders = books[world.Countries.IndexOf(world.Countries.Single(c => c.Id == id))].Merchandise!.Invoices;
            static double Physical(TradeInvoice order) => order.Goods.Take(MerchandiseData.Goods).Sum();
            Assert.Equal(0, orders.Where(o => o.Mode == "mixed").Sum(Physical), 8);
            Assert.DoesNotContain(orders, o => o.Additional != null);
            Assert.True(orders.Where(o => o.Mode is "land" or "river").Sum(Physical) > 0);
            if (id != "NPL") Assert.True(orders.Where(o => o.Mode == "rail").Sum(Physical) > 0);
        }
    }
}
