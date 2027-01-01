using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(.2)]
    public void MineralContractsShareReducedOrdersRegardlessOfTheOrderOfSuppliers(double order)
    {
        var world = February.Value;
        var ids = world.Countries.Index().ToDictionary(p => p.Item.Id, p => p.Index);
        var buyer = ids["CZE"];
        var seller = ids["DEU"];
        var partner = ids["POL"];
        var production = new double[ids.Count];
        var demand = new double[ids.Count];
        production[seller] = production[partner] = 4;
        demand[buyer] = 1;
        var until = world.Date.AddMonths(3);
        var empty = new RuralGoods(0, 0, 0, 0, 0, 0, 0, 1, []);
        RuralGoods[] Close(bool reverse)
        {
            MineralDelivery a = new("DEU", .6, until, 0, 0, "land");
            MineralDelivery b = new("POL", .9, until, 0, 0, "land");
            var old = empty with { Closing = 2.35 - order, Deliveries = reverse ? [b, a] : [a, b] };
            var states = world.Countries.Select(c => c with
            {
                EconomyReport = null,
                Primary = c.Primary! with { Nitrogen = c.Id == "CZE" ? old : empty }
            });
            var market = new MaterialMarket.PrimaryTrade(world with { Countries = [.. states] }, Scenario);
            return market.Settle("Nitrogen", production, demand, r => r.Nitrogen);
        }

        var forward = Close(false);
        var backward = Close(true);
        Assert.Equal(order, forward[buyer].Imports, 10);
        Assert.Equal(forward[seller].Exports, backward[seller].Exports, 10);
        Assert.Equal(forward[partner].Exports, backward[partner].Exports, 10);
        Assert.Equal(.4 * order, forward[seller].Exports, 10);
        Assert.Equal(.6 * order, forward[partner].Exports, 10);
        Assert.Equal(1.5, forward[buyer].Deliveries.Sum(d => d.Contract), 10);
        Assert.All(forward[buyer].Deliveries, d => Assert.Equal(0, d.Spot));
        Assert.Equal(forward.Sum(b => b.Imports), forward.Sum(b => b.Exports), 10);
    }

    [Fact]
    public void MineralContractsSettleTheSameWorldAccountsWhenReadBackwards()
    {
        var world = February.Value;
        var reverse = world.Countries.Select(c => c with
        {
            Progress = c.Progress! with
            {
                Minerals = [.. c.Progress.Minerals.Select(m => m.Deliveries.IsDefaultOrEmpty ? m :
                    m with { Deliveries = [.. m.Deliveries.Reverse()] })]
            }
        });
        var forward = MaterialMarket.Clear(world, Scenario);
        var backward = MaterialMarket.Clear(world with { Countries = [.. reverse] }, Scenario);
        foreach (var (i, products) in forward.Index())
            foreach (var (k, m) in products.Index())
            {
                var other = backward[i][k];
                Assert.Equal(m.Imported, other.Imported, 1e-6);
                Assert.Equal(m.Exported, other.Exported, 1e-6);
                Assert.Equal(m.Inventory, other.Inventory, 1e-6);
            }
    }
}
