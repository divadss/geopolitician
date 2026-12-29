using System.Collections.Immutable;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void CataloguePortsCarryInlandAndForeignTrafficThroughTheSameTerminals()
    {
        var civil = Scenario.CivilTransport!;
        var ports = civil.Terminals.Where(t => t.Mode == "port").ToDictionary(t => t.Id);
        Assert.DoesNotContain(ports.Keys, id => id.StartsWith("estimated-", StringComparison.Ordinal));
        Assert.DoesNotContain(ports.Values, t => t.RegionId is "ES-M" or "AD-08" or "DE-BY");
        Assert.Equal(5, ports.Values.Count(p => p.Caspian));
        Assert.True(ports.ContainsKey(civil.TransitPorts!["CZE"]));
        var owners = Scenario.Countries.SelectMany(c => c.Regions.Select(r => (r.Id, c.Id))).ToDictionary();
        var food = Scenario.FoodMarket!.Links.Where(l => l.Shipping != null).ToArray();
        Assert.All(food, l =>
        {
            Assert.True(ports.ContainsKey(l.Shipping!.FromPort!));
            Assert.True(ports.ContainsKey(l.Shipping.ToPort!));
            Assert.NotEqual(l.Shipping.FromPort, l.Shipping.ToPort);
        });
        Assert.Contains(food, l => l.Shipping!.TransferKm > 0 &&
            owners[l.ToRegionId] != owners[ports[l.Shipping.ToPort!].RegionId]);
        var world = February.Value;
        var flows = world.FoodMarket!.Flows.Where(f => f is { Delivered: > 0, Shipping.TransferKm: > 0 });
        Assert.Contains(flows.GroupBy(f => f.Shipping!.ToPort!), g => g.Select(f => f.ToRegionId).Distinct().Count() > 1);
        Assert.All(world.CivilTransport!.Terminals.Where(t => ports.ContainsKey(t.TerminalId)),
            t => Assert.True(t.Handled.Food <= t.Available.Food + 1e-6));
        var ferry = Scenario.Tourism!.Links.Single(l => l.FromRegionId == "NZ-CAN" && l.ToRegionId == "NZ-AUK");
        Assert.Equal("NZ-MBH", ferry.DepartureRegionId);
        Assert.Equal("NZ-WGN", ferry.GatewayRegionId);
        Assert.True(ferry.Access is { Mode: "road", Km: > 0 } && ferry.Transfer is { Mode: "road", Km: > 0 });
    }

    [Fact]
    public void GridBothDirectionsAndHistoricalContractsFollowTheSamePhysicalClose()
    {
        var world = February.Value;
        var market = new PowerMarket(Scenario);
        var flows = Scenario.EnergyLinks.Select(l => l.MonthlyUnits).ToArray();
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var power = world.Power!;
        var price = power.Countries["CZE"].Contracts!.Single(c => c.Carrier == 4 && c.Supplier == "SVK").Price;
        for (var month = 0; month < 3; month++)
        {
            if (month > 0)
            {
                var on = Scenario.Start.AddMonths(month);
                var ships = new MaritimeTrade(Scenario, world, on, new Dictionary<string, Shipyard>(), _ => 1);
                power = market.Close(world, on, flows, ships, events);
                world = world with { Power = power };
            }
            var account = power.Countries["CZE"];
            var contract = account.Contracts!.Single(c => c.Carrier == 4 && c.Supplier == "SVK");
            Assert.Equal(24 - month, contract.Months);
            Assert.Equal(price, contract.Price);
            Assert.Contains(account.Purchases, p => p.Carrier == 4 && p.Supplier == "SVK" && p.ContractMonths == contract.Months);
            foreach (var b in power.Countries.Values)
            {
                Assert.All(b.Regions, g => Assert.InRange(Math.Abs(g.NetIn), 0, g.Capacity + 1e-8));
                Assert.Equal(0, b.Regions.Sum(g => g.NetIn), 7);
                // Rounding each side separately can split equal balances at a decimal midpoint.
                var supply = b.Generation + b.Imports + b.Storage.Sum(s => s.Discharge);
                var use = b.Used + b.Lost + b.Spill + b.Exports + b.Storage.Sum(s => s.Charge);
                Assert.InRange(Math.Abs(supply - use), 0, 1e-10);
            }
        }
    }

    [Theory]
    [InlineData("CZE")]
    [InlineData("KOR")]
    public void PowerProjectsPayOnlyForDeliverableWorkAndResumeAfterPartsArrive(string id)
    {
        var original = February.Value.Power!.Countries[id];
        var plant = original.Plants[0] with { Building = 2, Progress = 15 };
        var grid = original.Regions[0] with { Demand = 1 };
        PowerAccount Close(GeneratorFleet fleet, double coverage, double paid)
        {
            var construction = new PowerConstruction();
            var invoice = construction.SchedulePlant(id, 0, 30, fleet.Progress, 100, coverage);
            var account = original with { Plants = [fleet], Regions = [grid], Demand = 1, InvestmentUsd = invoice };
            var system = new PowerSystem(Scenario.Start, new() { [id] = account }, []);
            construction.Settle(system, _ => paid / PowerConstruction.InvestmentLimit);
            return system.Countries[id];
        }

        Assert.Equal(1, Close(plant with { Progress = 0 }, 0, 100).Plants[0].Progress);
        Assert.Equal(28, Close(plant with { Progress = 27 }, 0, 100).Plants[0].Progress);
        Assert.Equal(16, Close(plant, .9, 100).Plants[0].Progress);
        var normal = Close(plant, 1, 100);
        Assert.Equal(16, normal.Plants[0].Progress);
        Assert.Equal(100, normal.InvestmentUsd, 7);
        var delayed = Close(plant, .35, 100);
        Assert.InRange(delayed.Plants[0].Progress, 15 + 1e-8, 16 - 1e-8);
        Assert.Equal(plant.Capacity, delayed.Plants[0].Capacity);
        Assert.Equal(100 * (delayed.Plants[0].Progress - 15), delayed.InvestmentUsd, 7);
        var partial = Close(plant, .35, delayed.InvestmentUsd / 2);
        Assert.Equal((15 + delayed.Plants[0].Progress) / 2, partial.Plants[0].Progress, 7);
        Assert.Equal(delayed.InvestmentUsd / 2, partial.InvestmentUsd, 7);
        var restored = Close(partial.Plants[0], 1, 100);
        Assert.Equal(partial.Plants[0].Progress + 1, restored.Plants[0].Progress, 7);
        var final = Close(plant with { Progress = 29.8 }, 1, 100);
        Assert.Equal(20, final.InvestmentUsd, 7);
        Assert.Equal(plant.Capacity + 2, final.Plants[0].Capacity, 7);
        Assert.Equal(0, final.Plants[0].Building + final.Plants[0].Progress);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(.5)]
    [InlineData(1)]
    public void PowerProjectsRequireRealizedInvestmentAndLinePartnersMatch(double share)
    {
        var account = February.Value.Power!.Countries["CZE"];
        var plant = account.Plants[0] with { Building = 2, Progress = 29 };
        var grid = account.Regions[0] with { Demand = 1 };
        var line = new EnergyLine(4, "A", "B", 2, 0, ConstructionMonths: 1);
        PowerAccount Book(string id) => account with
        {
            Plants = [plant],
            Regions = [grid with { Region = id }],
            Lines = [line],
            Demand = 1,
            InvestmentUsd = 35
        };
        var power = new PowerSystem(Scenario.Start, new() { ["A"] = Book("A"), ["B"] = Book("B") }, []);
        var work = new PowerConstruction();
        Assert.Equal(24, work.SchedulePlant("A", 0, 30, plant.Progress, 24, 1));
        work.Grids.Add(("A", 0, 1));
        work.Lines.Add(("A", "B", 4, 10, .4));
        work.Settle(power, g => g.Region == "A" ? 100 * share : 100);
        var a = power.Countries["A"];
        var b = power.Countries["B"];
        Assert.Equal(35 * share, a.InvestmentUsd, 7);
        Assert.Equal(25 + 10 * share, b.InvestmentUsd, 7);
        Assert.Equal(share == 1 ? 0 : 29 + share, a.Plants[0].Progress, 7);
        Assert.Equal(plant.Capacity + (share == 1 ? 2 : 0), a.Plants[0].Capacity, 7);
        Assert.Equal(grid.Capacity + share, a.Regions[0].Capacity, 7);
        Assert.Equal(1 - share, a.Lines![0].ConstructionMonths, 7);
        Assert.Equal(share == 1 ? 2.4 : 2, a.Lines[0].Capacity, 7);
        Assert.Equal(a.Lines[0], b.Lines![0]);
    }

    [Fact]
    public void FreightConnectionsKeepMarketOrderAndCheckOnlyTheDirectionTheyBind()
    {
        var outgoing = new EnergyLink("KR-41", "JP-13", 8);
        var incoming = new EnergyLink("JP-13", "KR-41", 9);
        var scenario = Scenario with { EnergyLinks = [incoming, incoming, outgoing], FoodMarket = null, Tourism = null };
        var definition = new CivilTransportDefinition([
            new("from", "Departure", "port", "KR-41", 0, 0, new(0, 10, 0)),
            new("to", "Arrival", "port", "JP-13", 0, 0, new(0, 2, 0))
        ], [new("energy", "from", "to")], null);
        var month = new CivilTransportNetwork(scenario, definition).Open(Scenario.Start, false);
        Assert.Equal(new double[] { 5, 6, 2 }, month.Settle(TerminalTraffic.Energy, [5, 6, 8]));
        var ambiguous = scenario with { EnergyLinks = [incoming, outgoing, outgoing] };
        Assert.Throws<InvalidOperationException>(() => new CivilTransportNetwork(ambiguous, definition));
        var missing = scenario with { EnergyLinks = [incoming] };
        var unbound = new CivilTransportNetwork(missing, definition).Open(Scenario.Start, false);
        Assert.Equal(5, Assert.Single(unbound.Settle(TerminalTraffic.Energy, [5])));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(.5)]
    [InlineData(1)]
    public void OverseasFoodUsesGatewayHandlingLimits(double fraction)
    {
        var routes = Scenario.FoodMarket!.Links;
        var i = routes.Index().Single(t => t.Item.FromRegionId == "KR-41" && t.Item.ToRegionId == "JP-13").Index;
        var crossing = Assert.IsType<FoodCrossing>(routes[i].Shipping);
        var civil = Scenario.CivilTransport!;
        var def = civil with
        {
            Terminals = [.. civil.Terminals.Select(t =>
            t.Id == crossing.FromPort || t.Id == crossing.ToPort
                ? t with { MonthlyCapacity = t.MonthlyCapacity with { Food = 10 * fraction } } : t)]
        };
        var terminals = new CivilTransportNetwork(Scenario, def).Open(Scenario.Start, false);
        var requests = new double[routes.Length];
        requests[i] = 10;
        var domestic = routes.Index().Single(t => t.Item.FromRegionId == "CZ-20" && t.Item.ToRegionId == "CZ-10").Index;
        requests[domestic] = 1;
        var actual = terminals.Settle(TerminalTraffic.Food, requests);
        Assert.Equal(10 * fraction, actual[i], 7);
        Assert.Equal(1, actual[domestic]);
        Assert.Equal(10 * fraction, terminals.Finish().Terminals.Single(t => t.TerminalId == crossing.ToPort).Handled.Food, 7);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void CounterfactualReusesOpeningMaritimeSpaceWithoutRecordingTwice(bool closed, bool restricted)
    {
        var routes = Scenario.FoodMarket!.Links;
        var i = routes.Index().Single(t => t.Item.FromRegionId == "KR-41" && t.Item.ToRegionId == "JP-13").Index;
        var crossing = routes[i].Shipping!;
        var terminals = new CivilTransportNetwork(Scenario, Scenario.CivilTransport!).Open(Scenario.Start, false);
        terminals.StartShipping(Scenario, February.Value, Scenario.Start, new Dictionary<string, Shipyard>());
        if (closed) terminals.Shipping!.Primary(crossing.FromPort!, crossing.ToPort!, "food", 1e9, 10);
        var requests = new double[routes.Length];
        requests[i] = restricted ? .01 : .02;
        var actual = terminals.Settle(TerminalTraffic.Food, requests);
        var recorded = terminals.Finish();
        var alternative = new double[routes.Length];
        alternative[i] = .02;
        var baseline = terminals.Settle(TerminalTraffic.Food, alternative, record: false);
        Assert.Equal(closed ? 0 : .02, baseline[i], 7);
        Assert.Equal(!closed && restricted ? .01 : 0, baseline[i] - actual[i], 7);
        Assert.Equal(recorded.Maritime!.Shipments.Length, terminals.Finish().Maritime!.Shipments.Length);
    }

    [Theory]
    [InlineData("FJ-N", "FJ-W")]
    [InlineData("NZ-CAN", "NZ-AUK")]
    [InlineData("KM-A", "KM-G")]
    public void DomesticCrossingsDependOnFerrySeatsAndBookFares(string from, string to)
    {
        var world = February.Value;
        var tourism = Scenario.Tourism!;
        var link = tourism.Links.Single(l => l.FromRegionId == from && l.ToRegionId == to);
        Assert.Equal("sea", link.Mode);
        var departure = Scenario.CivilTransport!.Terminals.Single(t =>
            t.Mode == "port" && t.RegionId == (link.DepartureRegionId ?? from));
        Assert.StartsWith("port-", departure.Id);
        var regions = world.Regions.Index().ToDictionary(x => x.Item.Id, x => x.Index);
        var market = new TourismMarket(Scenario, tourism, regions);
        var resources = Enumerable.Repeat(1e9, regions.Count).ToArray();
        foreach (var open in new[] { true, false })
        {
            var civil = Scenario.CivilTransport!;
            if (!open) civil = civil with
            {
                Terminals = [.. civil.Terminals.Select(t =>
                t.Id == departure.Id ? t with { MonthlyCapacity = t.MonthlyCapacity with { Passengers = 0 } } : t)]
            };
            var terminals = new CivilTransportNetwork(Scenario, civil).Open(world.Date, false);
            var settled = market.Close(world, world.Date, resources, resources, false, terminals);
            var flow = settled.State.Flows.Single(t => t.FromRegionId == from && t.ToRegionId == to);
            Assert.Equal(open, flow.FareRevenueUsd > 0);
            Assert.Equal(open, flow.SpendingUsd > 0);
            Assert.Equal(open, terminals.Finish().Terminals.Single(t => t.TerminalId == departure.Id)
                .Handled.Passengers > 0);
        }
    }
}
