using System.Collections.Immutable;
using System.Text.Json;
using WorldSim.Core;
using WorldSim.Server;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Theory]
    [InlineData("CZE", "DEU")]
    [InlineData("AUT", "ITA")]
    public void FreightLayerKeepsAnInlandPartnersDirectBorderOrdersOffTheSea(string exporter, string importer)
    {
        var world = February.Value with { CivilTransport = null };
        var local = new MaritimeTrade(Scenario, world, world.Date, new Dictionary<string, Shipyard>(), _ => 1);
        Assert.Equal((10d, 0d), local.Industry(exporter, importer, 10, neighbors: true));
        Assert.Empty(local.Finish().Shipments);
        var overseas = new MaritimeTrade(Scenario, world, world.Date, new Dictionary<string, Shipyard>(), _ => 1);
        overseas.Industry(exporter, "JPN", 10);
        Assert.Contains(overseas.Finish().Shipments, s => s.Seller == exporter && s.ValueUsd > 0);
    }

    [Fact]
    public void DelayedFuelAtAClosedPassageDoesNotReserveSpaceOrCreateAnImport()
    {
        var world = February.Value with { CivilTransport = null };
        var closed = new Dictionary<string, double> { ["Hormuz"] = 1 };
        var blocked = new MaritimeTrade(Scenario, world, world.Date, new Dictionary<string, Shipyard>(), _ => 1, closed);
        Assert.Equal(0, blocked.Fuel("KWT", "IND", "oil", 5, 1, "KWT", "IND"));
        Assert.Empty(blocked.Finish().Shipments);
        blocked.HoldFuel("KWT", "IND", "oil", 3, "KWT", "IND");
        var sea = blocked.Finish();
        Assert.Empty(sea.Afloat!.Value);
        Assert.All(sea.Passages, p => Assert.Equal(0, p.Used));
        Assert.All(sea.Ports, p => Assert.Equal(0, p.Handled + p.Waiting));
        var held = Assert.Single(sea.Shipments);
        Assert.Equal(3, held.HeldUsd);
        Assert.Contains("Hormuz", held.Via);
        Assert.Equal(0, held.ValueUsd + held.Slots + held.FeesUsd);
    }

    [Fact]
    public void DelayedOrdersStayWithTheirBuyerAndDischargeOnceAfterReopening()
    {
        var world = February.Value with { CivilTransport = null };
        var closed = new Dictionary<string, double> { ["Suez"] = 1, ["Panama"] = 1, ["Malacca"] = 1 };
        var first = new MaritimeTrade(Scenario, world, world.Date, new Dictionary<string, Shipyard>(), _ => 1, closed);
        var order = first.Industry("ITA", "CHN", 1);
        Assert.Equal(1, order.Delivered, 8);
        var port = first.Finish();
        var ship = Assert.Single(port.Afloat!.Value);
        Assert.Equal(.8, ship.Quantity, 8);
        Assert.Equal(.2, first.Transit("industry", "CHN").Landed(1), 8);
        Assert.True(ship.Rerouted);
        Assert.True(ship.Days > 29);
        Assert.Equal(0, Assert.Single(port.Shipments).ArrivedUsd);
        Assert.Equal(.08, port.Ports.Sum(p => p.Handled), 8);

        MaritimeTrade Continue(MaritimeMonth last, double capacity)
        {
            var saved = JsonSerializer.Deserialize<MaritimeMonth>(JsonSerializer.Serialize(last));
            var state = world with { CivilTransport = new([], [], saved) };
            return new(Scenario, state, last.Month.AddMonths(1), new Dictionary<string, Shipyard>(), _ => capacity);
        }
        var blocked = Continue(port, 0).Finish();
        Assert.True(Assert.Single(blocked.Afloat!.Value).WaitDays > 0);
        Assert.Equal(.08, blocked.Ports.Sum(p => p.Waiting), 8);
        Assert.Equal(0, blocked.Ports.Sum(p => p.Handled));
        var release = Continue(blocked, 1);
        var cleared = release.Finish();
        Assert.Empty(cleared.Afloat!.Value);
        Assert.Equal(.8, release.Transit("industry", "CHN").Landed(0), 8);
        Assert.Equal(.8, cleared.Shipments.Sum(s => s.ArrivedUsd ?? 0), 8);
        Assert.True(Assert.Single(cleared.Shipments).Rerouted);
        Assert.Equal(0, cleared.Shipments.Sum(s => s.DivertedUsd));
        Assert.Equal(0, cleared.Shipments.Sum(s => s.ValueUsd + s.FeesUsd + s.InsuranceUsd));
        Assert.Equal(.08, cleared.Ports.Sum(p => p.Handled), 8);
        Assert.Empty(Continue(cleared, 1).Finish().Shipments);
    }

    [Theory]
    [InlineData("KOR", "JPN", "KR-41", "JP-13", 126.6, 37.4, 139.8, 35.6, 139.7, 35.45)]
    [InlineData("JPN", "KOR", "JP-13", "KR-41", 139.8, 35.6, 126.6, 37.4, 126.8, 37.0)]
    public void DelayedCargoNeedsTimeForTheCoastalLegToAnAlternativeBerth(string seller, string buyer,
        string origin, string destination, double x, double y, double a, double b, double c, double d)
    {
        var world = February.Value;
        var scenario = Scenario with
        {
            CivilTransport = new([
                new("from", "Departure", "port", origin, x, y, new(0, 1, 0)),
                new("to", "Arrival", "port", destination, a, b, new(0, 1, 0)),
                new("other", "Alternative", "port", destination, c, d, new(0, 1, 0))
            ], [], null)
        };
        var days = DateTime.DaysInMonth(world.Date.Year, world.Date.Month);
        var leg = FreightCourse.Days(new(a, b), new(c, d), 2, null, "industry");
        Assert.True(leg > 2);
        var prior = world.Date.AddMonths(-1);
        var ship = new CargoBatch(new("industry", seller, buyer), prior, "from", "to", [], 1, 1, days, 2, 0, false);
        MaritimeMonth Continue(CargoBatch load, bool closed)
        {
            var last = new MaritimeMonth(prior, [], [], []) { Afloat = [load] };
            var state = world with { CivilTransport = new([], [], last) };
            return new MaritimeTrade(scenario, state, world.Date, new Dictionary<string, Shipyard>(),
                id => closed && id == "to" ? 0 : 1).Finish();
        }

        // Two days left cover handling, but not the trip to the next port.
        var late = Continue(ship, true);
        Assert.Empty(late.Shipments);
        Assert.Equal(2, Assert.Single(late.Afloat!.Value).WaitDays);
        Assert.Equal(.1, late.Ports.Sum(p => p.Waiting), 8);

        var earlier = ship with { Sailed = 5 };
        var diverted = Continue(earlier, true);
        Assert.Empty(diverted.Afloat!.Value);
        var arrival = Assert.Single(diverted.Shipments);
        Assert.Equal("other", arrival.To);
        Assert.Equal(days + leg, arrival.Days, 8);
        Assert.True(arrival.Rerouted);
        Assert.Equal(1, arrival.DivertedUsd, 8);
        Assert.Equal(1, arrival.ArrivedUsd);
        Assert.Equal(0, arrival.ValueUsd + arrival.FeesUsd + arrival.InsuranceUsd + arrival.Slots);
        var reopened = Assert.Single(Continue(earlier, false).Shipments);
        Assert.Equal("to", reopened.To);
        Assert.False(reopened.Rerouted);
        Assert.Equal(days, reopened.Days);
        Assert.Equal(0, reopened.DivertedUsd);
    }

    [Theory]
    [InlineData("KWT", "IND", "Hormuz", null)]
    [InlineData("IND", "JPN", "Malacca", "Sunda")]
    public void DelayedCargoChangesCourseOnlyIfTheClosedPassageIsStillAhead(string seller, string buyer, string passage, string? detour)
    {
        var world = February.Value;
        var prior = world.CivilTransport!.Maritime!;
        var source = prior.Ports.Where(p => p.CountryId == seller).MaxBy(p => p.Capacity)!;
        var target = prior.Ports.Where(p => p.CountryId == buyer).MaxBy(p => p.Capacity)!;
        var batch = new CargoBatch(new("industry", seller, buyer), prior.Month, source.TerminalId,
            target.TerminalId, [passage], 1, 1, 66, 1, 0, false);
        var closed = new Dictionary<string, double> { [passage] = 1 };
        MaritimeTrade Continue(MaritimeMonth last, bool restricted = true)
        {
            var state = world with { CivilTransport = new([], [], last) };
            return new(Scenario, state, last.Month.AddMonths(1), new Dictionary<string, Shipyard>(), _ => 1,
                restricted ? closed : new Dictionary<string, double>());
        }
        MaritimeMonth Start(CargoBatch load) => prior with { Shipments = [], Afloat = [load] };
        var first = Continue(Start(batch));
        var report = first.Finish();
        Assert.Equal(0, report.Shipments.Sum(s => s.ValueUsd));
        if (detour == null)
        {
            var stopped = Assert.Single(report.Afloat!.Value);
            Assert.Equal(batch.Sailed, stopped.Sailed);
            Assert.Equal(29, stopped.WaitDays);
            Assert.Equal(0, first.Transit("industry", buyer).Landed(0));
            var moving = Continue(report, false).Finish();
            var resumed = Assert.Single(moving.Afloat!.Value);
            Assert.True(resumed.Sailed > stopped.Sailed);
            Assert.Equal(0, resumed.WaitDays);
            var expected = Continue(moving, false).Finish();
            Assert.Equal(1, Assert.Single(Continue(expected, false).Finish().Shipments).ArrivedUsd);
        }
        else
        {
            var change = Assert.Single(report.Shipments, s => s.DivertedUsd > 0);
            Assert.True(change.Rerouted);
            Assert.Equal(1, change.DivertedUsd);
            // The discharge retains its route history without another booking.
            var receiptAtDestination = Assert.Single(report.Shipments, s => s.ArrivedUsd > 0);
            Assert.True(receiptAtDestination.Rerouted);
            Assert.Null(receiptAtDestination.RebookedFrom);
            Assert.Equal(0, receiptAtDestination.DivertedUsd + receiptAtDestination.FeesUsd);
            Assert.Equal(1, receiptAtDestination.ArrivedUsd);
            Assert.Equal(0, change.RebookedFrom);
            Assert.Contains(detour, change.Via);
            Assert.DoesNotContain(passage, change.Via);
            Assert.Equal(1, first.Transit("industry", buyer).Landed(0) + report.Afloat!.Value.Sum(b => b.Quantity), 8);
        }
        var past = Continue(Start(batch with { Sailed = 64 })).Finish();
        Assert.Empty(past.Afloat!.Value);
        var receipt = Assert.Single(past.Shipments);
        Assert.False(receipt.Rerouted);
        Assert.Equal(1, receipt.ArrivedUsd);
        Assert.Equal(0, receipt.ValueUsd);
    }

    [Fact]
    public void DelayedDonationsShareBerthsWithoutEnteringCommercialImports()
    {
        var world = February.Value with { CivilTransport = null };
        var closed = new Dictionary<string, double> { ["Suez"] = 1, ["Panama"] = 1, ["Malacca"] = 1 };
        var source = new MaritimeTrade(Scenario, world, world.Date, new Dictionary<string, Shipyard>(), _ => 1, closed);
        source.Industry("ITA", "CHN", 1);
        var lane = Assert.Single(source.Finish().Shipments);
        var region = Scenario.Countries.Single(c => c.Id == "CHN").Regions[0].Id;
        var food = new CargoOrder("food", "ITA", "CHN", region);
        var aid = food with { Relief = true };
        var first = new MaritimeTrade(Scenario, world, world.Date, new Dictionary<string, Shipyard>(), _ => 1, closed);
        Assert.Equal(2, first.Primary(lane.From, lane.To, "food", 2, .2, food), 8);
        Assert.Equal(3, first.Primary(lane.From, lane.To, "food", 3, .2, aid), 8);
        Assert.Equal(0, first.Transit("food", region).Landed(2), 8);
        Assert.Equal(0, first.Transit("relief", region).Landed(3), 8);
        Assert.Equal(5, first.PendingFood(lane.To), 8);
        Assert.Empty(first.ReliefArrivals);

        MaritimeTrade Continue(MaritimeTrade last, double capacity)
        {
            var report = last.Finish();
            var state = world with { CivilTransport = new([], [], report) };
            return new(Scenario, state, report.Month.AddMonths(1), new Dictionary<string, Shipyard>(), _ => 1,
                foodCapacity: new Dictionary<string, double> { [lane.To] = capacity });
        }
        var partial = Continue(first, 3);
        Assert.Equal(2, partial.Transit("food", region).Landed(0), 8);
        Assert.Equal(1, Assert.Single(partial.ReliefArrivals).Quantity, 8);
        Assert.Equal(3, partial.PriorFood(lane.To), 8);
        var final = Continue(partial, 3);
        Assert.Equal(0, final.Transit("food", region).Landed(0), 8);
        Assert.Equal(2, Assert.Single(final.ReliefArrivals).Quantity, 8);
        Assert.Empty(final.Finish().Afloat!.Value);
        Assert.Empty(Continue(final, 3).ReliefArrivals);
    }

    [Fact]
    public void OneOverseasGrantKeepsEachRegionsShareThroughSaveAndPartialUnloading()
    {
        var world = February.Value with { CivilTransport = null };
        var closed = new Dictionary<string, double> { ["Suez"] = 1, ["Panama"] = 1, ["Malacca"] = 1 };
        var source = new MaritimeTrade(Scenario, world, world.Date, new Dictionary<string, Shipyard>(), _ => 1, closed);
        source.Industry("ITA", "CHN", 1);
        var lane = Assert.Single(source.Finish().Shipments);
        var regions = Scenario.Countries.Single(c => c.Id == "CHN").Regions;
        var food = new CargoOrder("food", "ITA", "CHN", regions[0].Id, Relief: true);
        var grants = new FreightManifest.ReliefDelivery(regions[0].Id, [(regions[1].Id, .25), (regions[2].Id, .75)]);
        var first = new MaritimeTrade(Scenario, world, world.Date, new Dictionary<string, Shipyard>(), _ => 1, closed);
        Assert.Equal(4, first.Primary(lane.From, lane.To, "food", 4, .2, food, grants), 8);
        Assert.Equal(4, grants.Pending, 8);
        Assert.Equal(0, first.Transit("relief", regions[0].Id).Closing);
        Assert.Equal(1, first.Transit("relief", regions[1].Id).Closing, 8);
        Assert.Equal(3, first.Transit("relief", regions[2].Id).Closing, 8);
        var report = first.Finish();
        Assert.Equal(.8, Assert.Single(report.Shipments).ValueUsd, 8);
        var saved = JsonSerializer.Deserialize<MaritimeMonth>(JsonSerializer.Serialize(report));
        MaritimeTrade Continue(MaritimeMonth? previous) => new(Scenario,
            world with { CivilTransport = new([], [], previous) }, previous!.Month.AddMonths(1),
            new Dictionary<string, Shipyard>(), _ => 1, foodCapacity: new Dictionary<string, double> { [lane.To] = 2 });
        var partial = Continue(saved);
        Assert.Equal(2, partial.ReliefArrivals.Sum(t => t.Quantity), 8);
        var final = Continue(partial.Finish());
        var received = partial.ReliefArrivals.Concat(final.ReliefArrivals).ToArray();
        Assert.Equal(1, received.Where(t => t.Order.Region == regions[1].Id).Sum(t => t.Quantity), 8);
        Assert.Equal(3, received.Where(t => t.Order.Region == regions[2].Id).Sum(t => t.Quantity), 8);
        Assert.Equal(.8, received.Sum(t => t.Value), 8);
        var engine = new WorldEngine(Scenario);
        var owners = Scenario.Countries.Index().SelectMany(row => row.Item.Regions.Select(_ => row.Index)).ToArray();
        var affected = regions.Skip(1).Take(2).Select(r => world.Regions.Index().Single(t => t.Item.Id == r.Id).Index).ToArray();
        var aid = new FoodAidAllocation[owners.Length];
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var next = world.Date.AddMonths(1);
        engine.ReceiveMaritimeAid(world, next, owners, partial.ReliefArrivals, aid, events);
        Assert.Equal("ITA", Assert.Single(events).PartnerCountryId);
        engine.ReceiveMaritimeAid(world, next.AddMonths(1), owners, final.ReliefArrivals, aid, events);
        Assert.Equal(2, events.Count);
        Assert.Equal(1, aid[affected[0]].Received, 8);
        Assert.Equal(3, aid[affected[1]].Received, 8);
        Assert.Equal(-.8, aid.Sum(a => a.TransitChangeUsd), 8);
        Assert.Equal(0, aid.Sum(a => a.ReceivedValueUsd + a.TransitChangeUsd), 8);

        // A single call announcing a grant for multiple regions must not
        // suggest that the entire shipment landed in just one of them.
        events.Clear();
        engine.ReceiveMaritimeAid(world, next, owners, [.. received], new FoodAidAllocation[owners.Length], events);
        Assert.Null(Assert.Single(events).RegionId);
        events.Clear();
        owners[affected[0]] = world.Countries.Index().Single(t => t.Item.Id == "KOR").Index;
        engine.ReceiveMaritimeAid(world, next, owners, [.. received], new FoodAidAllocation[owners.Length], events);
        Assert.Equal(["CHN", "KOR"], events.Select(e => e.CountryId).Order());
        Assert.Empty(final.Finish().Afloat!.Value);
        Assert.Empty(Continue(final.Finish()).ReliefArrivals);
    }

    [Theory]
    [InlineData("FRA")]
    [InlineData("KOR")]
    public void InputStressLimitsReplacementProductionWithoutChangingTheOpeningInventory(string id)
    {
        var world = February.Value;
        var force = world.Security!.Defense.Single(d => d.CountryId == id) with { ApprovedMonthlyBudget = 5000 };
        var old = WarProduction.Start(force, Scenario.Security!, world.Date);
        WarReadiness Factory(double pressure) => WarProduction.Produce(force, Scenario.Security!, world.Date,
            old, default, .7, 0, 0, 0, inputPressure: pressure);
        var supplied = Factory(0);
        var blocked = Factory(.8);
        Assert.True(blocked.Production.Spares < supplied.Production.Spares);
        Assert.True(blocked.Production.Shells < supplied.Production.Shells);
        Assert.Equal(supplied.Production, Factory(0).Production);
    }

    [Fact]
    public void SustainedInputDisruptionReachesOutputEmploymentAndTaxReceiptsOverSuccessiveCloses()
    {
        var control = February.Value;
        var stressed = control;
        string[] buyers = ["CZE", "KOR"];
        foreach (var id in buyers)
        {
            // Same factories, contracts, finances and incoming ships. The
            // affected economy has exhausted its warehouses over four months.
            var country = stressed.Countries.Single(c => c.Id == id);
            var prior = country.Development!;
            var stocks = prior.Stocks!;
            Assert.True(stocks.DemandUsd > 0);
            var remaining = .05 * stocks.DemandUsd;
            var limited = prior with
            {
                InputCoverage = .05,
                InputReserve = 0,
                Stocks = stocks with
                {
                    OpeningUsd = 0,
                    ArrivedUsd = remaining,
                    UsedUsd = remaining,
                    ClosingUsd = 0,
                    StrategicUsd = 0,
                    ReleasedUsd = 0,
                    Days = 0,
                    Pressure = .8,
                    Reliability = .2,
                    ShortMonths = 4
                }
            };
            stressed = stressed with { Countries = stressed.Countries.Replace(country, country with { Development = limited }) };
        }
        var normal = new WorldEngine(Scenario);
        var shock = new WorldEngine(Scenario);
        for (var month = 1; month <= 3; month++)
        {
            var end = control.Date.AddMonths(1);
            while (control.Date < end) control = normal.Advance(control, true);
            while (stressed.Date < end) stressed = shock.Advance(stressed, true);
            foreach (var id in buyers)
            {
                var a = control.Countries.Single(c => c.Id == id).EconomyReport!;
                var b = stressed.Countries.Single(c => c.Id == id).EconomyReport!;
                if (month == 1)
                {
                    Assert.True(b.History[^1].IndustrialOutput < a.History[^1].IndustrialOutput);
                    Assert.True(b.Links!.Producers.Sum(p => p.Backlog) > a.Links!.Producers.Sum(p => p.Backlog));
                    Assert.True(b.Links.Producers.Sum(p => p.LeadMonths) > a.Links.Producers.Sum(p => p.LeadMonths));
                }
                if (month == 2) Assert.True(b.Treasury.Receipts.Total < a.Treasury.Receipts.Total);
                if (month == 3) Assert.True(b.History[^1].EmployedPeople < .999 * a.History[^1].EmployedPeople);
            }
        }
        WorldHealth.Validate(stressed);
    }

    [Fact]
    public void CongestionCanFundPortWorksButOnlyCompletedWorksRaiseCapacity()
    {
        var state = February.Value;
        var port = state.CivilTransport!.Maritime!.Ports.MaxBy(p => p.Capacity)!;
        var region = Scenario.CivilTransport!.Terminals.Single(t => t.Id == port.TerminalId).RegionId;
        var index = state.Regions.Index().Single(t => t.Item.Id == region).Index;
        var local = state.Regions[index];
        var network = local.Transport! with { Project = null };
        var world = state with { Regions = state.Regions.SetItem(index, local with { Transport = network }) };
        var pressure = new Dictionary<string, double> { [region] = 1 };
        TransportConstruction? Plan(double funds, bool mandate) => TransportConstruction.Plan(world, [index],
            new int[world.Regions.Length], world.Date, funds, mandate, Scenario.EventSeed, portCongestion: pressure);
        Assert.Null(Plan(0, true));
        Assert.Null(Plan(10, false));
        var work = Assert.IsType<TransportConstruction>(Plan(10, true));
        Assert.Equal("cargoPort", work.Project.Kind);
        var paid = work.Project.CostMillionsUsd * .5;
        var partial = work.Settle(network, paid, world.Date.AddMonths(1));
        Assert.Equal(network.PortImprovement, partial.PortImprovement);
        var final = (work with { Project = partial.Project! }).Settle(partial, paid, world.Date.AddMonths(32));
        Assert.Equal(network.PortImprovement + 12, final.PortImprovement);
        double Capacity(RegionalTransport n)
        {
            var current = world with { Regions = world.Regions.SetItem(index, local with { Transport = n }) };
            var trade = new MaritimeTrade(Scenario, current, current.Date, new Dictionary<string, Shipyard>(), _ => 1);
            return trade.Finish().Ports.Single(p => p.TerminalId == port.TerminalId).Capacity;
        }
        Assert.Equal(Capacity(network), Capacity(partial));
        Assert.Equal(1.12 * Capacity(network), Capacity(final), 6);
    }

    [Fact]
    public void FreightLayerCountsTheNonMaritimeShareOfNeighbourOrdersJustOnce()
    {
        var world = February.Value;
        var report = FreightAtlas.View(Scenario, world, null)!;
        Assert.True(report.Direct.Count > report.Direct.Deliveries.Length);
        Assert.True(report.Direct.ValueUsd > report.Direct.Deliveries.Sum(p => p.ValueUsd));
        var both = 0;
        foreach (var delivery in report.Direct.Deliveries)
        {
            var buyer = world.Countries.Single(c => c.Id == delivery.Buyer);
            var paid = buyer.EconomyReport!.Suppliers.Where(s => s.Supplier == delivery.Seller)
                .Sum(s => s.DeliveredUsd + s.ExportDiscountUsd);
            var month = world.CivilTransport!.Maritime!;
            var owners = month.Ports.ToDictionary(p => p.TerminalId, p => p.CountryId);
            var maritime = month.Shipments.Where(s => s.Traffic == "industry" &&
                (s.Seller ?? owners[s.From]) == delivery.Seller &&
                (s.Buyer ?? owners[s.To]) == delivery.Buyer).Sum(s => s.ValueUsd);
            Assert.Equal(paid, delivery.ValueUsd + maritime, 7);
            if (maritime > 0) both++;
            var local = FreightAtlas.View(Scenario, world, buyer.Id)!;
            Assert.Same(local, FreightAtlas.View(Scenario, world, buyer.Id));
            Assert.Contains(delivery, local.Direct.Deliveries);
        }
        Assert.True(both > 0);
    }

    [Fact]
    public void OverlandTransitIsOnePartOfTheInvoiceVisibleToAllThreeParties()
    {
        var world = February.Value;
        var engine = new WorldEngine(Scenario);
        while (world.Date.Month == 2) world = engine.Advance(world, true);
        var deliveries = world.Countries.SelectMany(c => c.EconomyReport!.Suppliers
            .Where(s => s.InlandTransit != null).Select(s => (Buyer: c.Id, Contract: s))).ToArray();
        Assert.NotEmpty(deliveries);
        var sea = world.CivilTransport!.Maritime!.Shipments.Where(s => s.Traffic == "industry")
            .ToLookup(s => (s.Seller, s.Buyer));
        foreach (var group in deliveries.GroupBy(d => (d.Contract.Supplier, d.Buyer)))
        {
            var (seller, buyer) = group.Key;
            var land = group.Sum(d => d.Contract.InlandTransit!.ValueUsd);
            var paid = world.Countries.Single(c => c.Id == buyer).EconomyReport!.Suppliers
                .Where(s => s.Supplier == seller).Sum(s => s.DeliveredUsd + s.ExportDiscountUsd);
            Assert.True(land > 0 && land + sea[(seller, buyer)].Sum(s => s.ValueUsd) <= paid + 1e-8);
        }
        var largest = deliveries.GroupBy(d => (d.Contract.Supplier, d.Buyer, d.Contract.InlandTransit!.Via))
            .OrderByDescending(g => g.Sum(d => d.Contract.InlandTransit!.ValueUsd)).First();
        var (origin, destination, via) = largest.Key;
        var value = largest.Sum(d => d.Contract.InlandTransit!.ValueUsd);
        foreach (var id in new[] { origin, destination, via })
        {
            var view = FreightAtlas.View(Scenario, world, id)!.Direct;
            var entry = Assert.Single(view.Deliveries, b => b.Seller == origin && b.Buyer == destination && b.Via == via);
            Assert.Equal(value, entry.ValueUsd, 7);
            Assert.Equal(largest.First().Contract.InlandTransit!.Journey, entry.Journey);
            Assert.False(entry.Journey!.Regions.IsDefaultOrEmpty);
            var local = view.Local!;
            Assert.Equal(view.ValueUsd, local.Imports + local.Exports + local.Transit, 7);
            Assert.True((id == via ? local.Transit : id == origin ? local.Exports : local.Imports) >= value);
        }
    }

    [Fact]
    public void FreightLayerKeepsAllTotalsAndLimitsOnlyTheVisibleLanes()
    {
        var world = February.Value;
        var maritime = world.CivilTransport!.Maritime!;
        var report = Assert.IsType<FreightView>(FreightAtlas.View(Scenario, world, null));
        Assert.Same(report, FreightAtlas.View(Scenario, world, null));
        Assert.Null(report.Inputs);
        Assert.True(report.Lanes.Length < maritime.Shipments.Length);
        Assert.Equal(maritime.Shipments.Sum(s => s.ValueUsd), report.Totals.Sum(t => t.Sent), 5);
        Assert.Equal(maritime.Shipments.Sum(s => s.ArrivedUsd ?? s.ValueUsd), report.Totals.Sum(t => t.Arrived), 5);
        Assert.Equal(maritime.Afloat!.Value.Sum(b => b.ValueUsd), report.Totals.Sum(t => t.Afloat), 5);
        Assert.All(report.Lanes.GroupBy(l => l.Traffic), g => Assert.InRange(g.Count(), 1, 36));
        Assert.NotEmpty(report.Through);
        foreach (var (passage, cargo) in report.Through)
        {
            var bookings = maritime.Shipments.Where(s => s.Via.Contains(passage)).ToArray();
            Assert.Equal(bookings.Sum(s => s.ValueUsd), cargo.Sum(t => t.Sent), 5);
            Assert.Equal(bookings.Sum(s => s.ArrivedUsd ?? s.ValueUsd), cargo.Sum(t => t.Arrived), 5);
            Assert.Equal(maritime.Afloat.Value.Where(b => b.Via.Contains(passage)).Sum(b => b.ValueUsd),
                cargo.Sum(t => t.Afloat), 5);
            Assert.All(cargo, t => Assert.Contains(report.Lanes, l => l.Traffic == t.Traffic && l.Via.Contains(passage)));
        }
        Assert.All(report.Lanes, x =>
        {
            Assert.InRange(x.Progress, 0, 1 + 1e-10);
            Assert.Contains(report.Ports, p => p.Id == x.From);
            Assert.Contains(report.Ports, p => p.Id == x.To);
        });
        Assert.All(report.Reserves.Where(r => r.Industry != null), r =>
            Assert.Equal(world.Countries.Single(c => c.Id == r.Country).Development!.Stocks!.Days, r.Industry));
        Assert.Null(FreightAtlas.View(Scenario, world with { CivilTransport = null }, null));
    }

    [Theory]
    [InlineData("CZE")]
    [InlineData("AUT")]
    public void FreightLayerIncludesInlandConsignmentsWithoutCountingOneRouteTwice(string buyer)
    {
        var world = February.Value;
        var current = world.CivilTransport!.Maritime!;
        var first = current.Ports[0];
        var second = current.Ports.First(p => p.CountryId != first.CountryId);
        var region = Scenario.Countries.Single(c => c.Id == buyer).Regions[0].Id;
        var lane = new SeaFreight("industry", first.TerminalId, second.TerminalId, 50, 5, [], 12, 0, false, 1)
        { Buyer = buyer, ArrivedUsd = 30 };
        var ship = new CargoBatch(new("industry", first.CountryId, buyer), current.Month, first.TerminalId,
            second.TerminalId, [], 20, 20, 12, 12, 3, false);
        var local = current with { Shipments = [lane], Afloat = [ship] };
        world = world with { CivilTransport = world.CivilTransport with { Maritime = local } };
        foreach (var territory in new[] { first.CountryId, second.CountryId, buyer, region })
        {
            var detail = FreightAtlas.View(Scenario, world, territory)!;
            var flow = Assert.Single(detail.Lanes);
            Assert.Equal(buyer, flow.Buyer);
            Assert.Equal(20, flow.Waiting);
            Assert.Equal(3, flow.WaitDays);
            Assert.Equal(1, flow.Progress);
            Assert.Equal(12, flow.SailingDays);
            Assert.Equal(30, flow.Arrived);
            Assert.Equal(50, flow.Sent);
            Assert.Equal(1, flow.Held);
            var total = Assert.Single(detail.Totals);
            Assert.Equal(1, total.Count);
            var (direction, breakdown) = Assert.Single(total.Directions!);
            Assert.Equal(territory == first.CountryId ? "exports" :
                territory == second.CountryId ? "transit" : "imports", direction);
            Assert.Equal(total with { Directions = null }, breakdown);
        }
        Assert.Equal(buyer, FreightAtlas.View(Scenario, world, region)!.Country);
        Assert.Empty(FreightAtlas.View(Scenario, world, "no-such-country")!.Lanes);
        var newer = ship with { ValueUsd = 10, Quantity = 10, Sailed = 3, WaitDays = 0 };
        world = world with { CivilTransport = world.CivilTransport with { Maritime = local with { Afloat = [ship, newer] } } };
        var mixed = Assert.Single(FreightAtlas.View(Scenario, world, buyer)!.Lanes);
        Assert.Equal(9, mixed.SailingDays);
        Assert.Equal(.75, mixed.Progress);
        Assert.Equal(20, mixed.Waiting);
    }

    [Fact]
    public void FreightLayerFoodContractsReconcileWithActualShipmentsInTheOpeningWorld()
    {
        var first = February.Value;
        var global = FreightAtlas.View(Scenario, first, null)!.FoodLand!;
        Assert.True(global.Count > 36);
        Assert.Equal(36, global.Deliveries.Length);
        Assert.InRange(global.Domestic, 0, global.Units);
        var food = first.FoodMarket!;
        var maritime = first.CivilTransport!.Maritime!;
        var shipped = maritime.Shipments.Where(t => t.Traffic == "food").Sum(t => t.ValueUsd);
        var aboard = food.Flows.Sum(f => f.Delivered) - global.Units;
        Assert.Equal(aboard * Scenario.FoodMarket!.ReferencePriceUsd, shipped, 6);
        var local = FreightAtlas.View(Scenario, first, "CZ-10")!.FoodLand!;
        Assert.True(local.Domestic > 0);
        Assert.True(local.Exports > 0);
        Assert.Equal(local.Domestic + local.Imports!.Value + local.Exports!.Value, local.Units, 8);
        Assert.Contains(local.Deliveries, lane => lane.To == "CZ-10");
        Assert.All(local.Deliveries, lane =>
        {
            Assert.True(lane.Buyer == "CZE" || lane.Seller == "CZE");
            Assert.InRange(lane.Units, 0, lane.Capacity + 1e-8);
        });
    }

    [Fact]
    public void RealWorldFreightBalancesBetweenAdjacentMonths()
    {
        var first = February.Value;
        var engine = new WorldEngine(Scenario);
        var next = first;
        while (next.Date.Month == first.Date.Month) next = engine.Advance(next, true);
        var opening = first.CivilTransport!.Maritime!;
        var closing = next.CivilTransport!.Maritime!;
        Assert.Contains(opening.Afloat!.Value, x => x.Order.Traffic == "industry");
        // January invoices include parts that have not yet reached the buyer. Allow the
        // first inbound pipeline to clear before expecting spare parts at the workshop.
        Assert.Contains(first.Countries, c => c.EconomyReport?.Merchandise?.Products.Any(p => p.Transit > 0) == true);
        Assert.Contains(next.Countries, c => c.Development?.Stocks?.AdaptingUsd > 0);
        var shipments = closing.Afloat!.Value.ToLookup(b => (b.Order.Traffic, b.Order.Buyer));
        foreach (var (id, book) in next.Power!.Countries)
        {
            var priorBook = first.Power!.Countries[id];
            for (var k = 0; k < 4; k++)
            {
                var sent = book.Purchases.Where(p => p.Carrier == k).Sum(p => p.Volume);
                var inbound = shipments[(PowerMarket.CargoType(k), id)].Sum(b => b.Quantity);
                Assert.Equal(inbound, book.Fuels[k].InTransit, 7);
                Assert.Equal(priorBook.Fuels[k].InTransit + sent, book.Fuels[k].Imports + inbound, 7);
            }
        }
        var previous = first.Countries.ToDictionary(c => c.Id, c => c.Development?.Stocks);
        foreach (var country in next.Countries)
        {
            if (country.Development?.Stocks is not { } stock) continue;
            var priorStock = previous[country.Id];
            Assert.Equal(shipments[("industry", country.Id)].Sum(b => b.ValueUsd), stock.InTransitUsd, 7);
            Assert.Equal((priorStock?.InTransitUsd ?? 0) + stock.DispatchedUsd, stock.ArrivedUsd + stock.InTransitUsd, 7);
            Assert.Equal(priorStock?.AdaptingUsd ?? 0, stock.AdaptedUsd, 7);
            Assert.InRange(stock.AdaptingUsd, 0, country.EconomyReport?.External.Other?.Inputs ?? 0);
            Assert.Equal(priorStock?.ClosingUsd ?? 0, stock.OpeningUsd, 7);
            Assert.Equal(stock.OpeningUsd + stock.ArrivedUsd + stock.AdaptedUsd, stock.UsedUsd + stock.ClosingUsd, 7);
        }
        var following = next;
        while (following.Date.Month == next.Date.Month) following = engine.Advance(following, true);
        var workshops = following.Countries.ToDictionary(c => c.Id, c => c.Development?.Stocks?.AdaptedUsd ?? 0);
        foreach (var country in next.Countries)
            Assert.Equal(country.Development?.Stocks?.AdaptingUsd ?? 0, workshops[country.Id], 7);

        foreach (var group in closing.Shipments.GroupBy(x => x.Traffic))
        {
            double Carry(MaritimeMonth m) => m.Afloat!.Value.Where(b => b.Order.Traffic == group.Key).Sum(b => b.ValueUsd);
            Assert.Equal(Carry(opening) + group.Sum(s => s.ValueUsd),
                Carry(closing) + group.Sum(s => s.ArrivedUsd ?? s.ValueUsd), 6);
        }
        Assert.All(closing.Ports, p => Assert.InRange(p.Handled, 0, p.Capacity + 1e-8));
        Assert.All(next.CivilTransport.Terminals, t => Assert.InRange(t.Handled.Food, 0, t.Available.Food + 1e-8));
        var incoming = next.FoodMarket!.Flows.ToLookup(f => f.ToRegionId);
        var prior = opening.Afloat.Value.Where(b => b.Order.Traffic == "food" && !b.Order.Relief).ToLookup(b => b.Order.Region);
        var outstanding = closing.Afloat!.Value.Where(b => b.Order.Traffic == "food" && !b.Order.Relief).ToLookup(b => b.Order.Region);
        foreach (var region in next.Regions)
        {
            if (region.Accounts?.Food is not { } account) continue;
            Assert.Equal(outstanding[region.Id].Sum(b => b.Quantity), account.InTransit, 7);
            Assert.Equal(prior[region.Id].Sum(b => b.Quantity) + incoming[region.Id].Sum(f => f.Delivered),
                account.Imports + outstanding[region.Id].Sum(b => b.Quantity), 7);
        }
    }
}
