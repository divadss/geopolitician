using WorldSim.Core;
using WorldSim.Server;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Theory]
    [InlineData(0, "oilLine")]
    [InlineData(1, "gasLine")]
    public void FreightLayerKeepsPipelinePurchasesSeparateFromShipping(int carrier, string key)
    {
        var world = February.Value;
        var report = FreightAtlas.View(Scenario, world, null)!.Pipelines[key];
        var trades = world.Power!.Countries.Values.SelectMany(c => c.Purchases)
            .Where(p => p.Carrier == carrier && p.Mode == "pipeline").ToArray();
        Assert.True(report.Volume > 0);
        Assert.Equal(trades.Sum(flow => flow.Volume), report.Volume, 6);
        Assert.Equal(trades.Sum(flow => flow.InvoiceUsd), report.ValueUsd, 6);
        Assert.InRange(report.Deliveries.Length, 1, 36);
        Assert.Null(report.Local);
        Assert.All(report.Deliveries, lane =>
        {
            var sales = world.Power.Countries[lane.Buyer].Purchases.Where(p => p.Carrier == carrier &&
                p.Mode == "pipeline" && p.Supplier == lane.Seller && (p.Via ?? []).SequenceEqual(lane.Via));
            Assert.Equal(sales.Sum(p => p.Volume), lane.Volume, 6);
            Assert.Equal(sales.Sum(p => p.InvoiceUsd), lane.ValueUsd, 6);
        });
    }

    [Fact]
    public void FreightLayerCountsEachTransitPurchaseOnceAndShowsTheMostLoadedSectionInFlowOrder()
    {
        var power = February.Value.Power!;
        var book = power.Countries.Values.First();
        var first = new EnergyLine(1, "B", "A", 40, 20);
        var second = new EnergyLine(1, "C", "B", 20, 19);
        var supply = new PowerFlow("A", 1, "pipeline", 2, 5, 6, 1, "B", 24, ["B"], 14);
        var sample = power with
        {
            Countries = new()
            {
                ["A"] = book with { Purchases = [], Lines = [first] },
                ["B"] = book with { Purchases = [supply with { Via = [], Transit = null }], Lines = [first, second] },
                ["C"] = book with { Purchases = [supply, supply, supply with { Mode = "LNG" }], Lines = [second] }
            }
        };
        var atlas = new PipelineAtlas(sample, sample.Month);
        var global = atlas.Select(null, 36)["gasLine"];
        Assert.Equal(2, global.Count);
        Assert.Equal(6, global.Volume);
        Assert.Equal(42, global.ValueUsd);
        Assert.Equal(1, global.Busy);
        var transit = atlas.Select("B", 36)["gasLine"];
        Assert.Equal(new PipelineVolumes(2, 0, 4), transit.Local);
        Assert.Equal(new PipelineVolumes(0, 6, 0), atlas.Select("A", 36)["gasLine"].Local);
        Assert.Equal(new PipelineVolumes(4, 0, 0), atlas.Select("C", 36)["gasLine"].Local);
        var route = transit.Deliveries[0];
        Assert.Equal(4, route.Volume);
        Assert.Equal(new PipelineSegment("B", "C", 19, 20), route.Peak);
        Assert.Equal(1, Assert.Single(route.BusySections));
        Assert.Empty(transit.Deliveries[1].BusySections);
        Assert.Empty(new PipelineAtlas(sample, sample.Month.AddMonths(1)).Select(null, 36));
    }
}
