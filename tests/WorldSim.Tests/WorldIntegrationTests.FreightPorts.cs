using WorldSim.Core;
using WorldSim.Server;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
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
