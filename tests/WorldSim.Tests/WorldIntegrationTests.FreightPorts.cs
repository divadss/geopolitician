using WorldSim.Core;
using WorldSim.Server;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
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
