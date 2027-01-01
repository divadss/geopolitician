using WorldSim.Core;
using WorldSim.Data;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed class FoodReserveTradeTests
{
    [Theory]
    [InlineData(true, 0, 4, 0, 0)]
    [InlineData(true, .4, 4, 0, .4)]
    [InlineData(true, 2, 4, 0, 1)]
    [InlineData(true, 2, 3.2, 0, .2)]
    [InlineData(true, 2, 3, 0, 0)]
    [InlineData(true, 2, 4, .9, 0)]
    [InlineData(false, 0, 4, 0, 0)]
    [InlineData(false, .4, 4, 0, .4)]
    public void DomesticSeaReliefKeepsLocalStocksAndUsesOnlyAvailablePortCapacity(
        bool namedPorts, double room, double stock, double destination, double delivered)
    {
        var fixture = ScenarioLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "fixtures", "laboratory.json"));
        var initial = new WorldEngine(fixture).Create();
        var regions = initial.Regions.Take(2).Select((r, i) => r with { FoodStock = i == 0 ? stock : destination }).ToArray();
        var a = regions[0].Id;
        var b = regions[1].Id;
        // The ordinary export offer is zero before the July harvest.
        var market = new FoodMarketDefinition(.2,
            [.. regions.Select(r => new StapleRegion(r.Id, 1, 12, 7, r.FoodStock))],
            [new(a, b, 2, namedPorts ? new("source", "sink") : null)], null);
        var civil = new CivilTransportDefinition(
            [new("source", a, "port", a, 0, 0, new(0, 0, 2)), new("sink", b, "port", b, 0, 0, new(0, 0, room))],
            [new("food", "source", "sink")], null);
        var scenario = fixture with { CivilTransport = civil, FoodMarket = market };
        var world = initial with { Regions = [.. regions] };
        var terminals = new CivilTransportNetwork(scenario, civil).Open(fixture.Start, false);
        terminals.StartShipping(scenario, initial, fixture.Start, new Dictionary<string, Shipyard>());
        var food = new FoodMarket(market, regions.Select((r, i) => (r.Id, i)).ToDictionary(), fixture.Start,
            regions.ToDictionary(r => r.Id, _ => 100L));
        FoodSettlement Close(bool record) => food.Close(world, fixture.Start, false, terminals, recordTerminals: record,
            populationChanges: new Dictionary<string, long>(), owners: [0, 0]);
        var actual = Close(true);
        var comparison = Close(false);
        var result = terminals.Finish();
        Assert.Equal(delivered, actual.Market.Flows.Single().Delivered, 8);
        Assert.Equal(actual.Market.Flows.Single(), comparison.Market.Flows.Single());
        Assert.Equal(delivered, actual.Supplies[0]!.Value.Exports, 8);
        Assert.Equal(delivered, actual.Supplies[1]!.Value.Imports, 8);
        Assert.Equal(delivered, result.Terminals[0].Handled.Food, 8);
        Assert.Equal(delivered, result.Terminals[1].Handled.Food, 8);
        Assert.Equal(delivered, result.Movements.Sum(m => m.Delivered), 8);
    }

    [Fact]
    public void RemainingSupplyIsRedistributedInRouteOrderAfterOneBuyerFillsUp()
    {
        CapacitatedLink[] routes =
        [
            new(1, 1, 0), new(0, 0, 6), new(1, 1, CapacityAllocator.QuantityTolerance),
            new(0, 1, 9), new(1, 0, 6)
        ];
        double[] offers = [6, 12], needs = [6, 9], received = [1, 2], sent = [3, 4];
        var flows = CapacityAllocator.Allocate(routes, offers, needs, received, sent);

        // The first seller offers 2.4 and 3.6. The first buyer can accept only
        // 6 of 8.4, leaving some supply for a second round.
        Assert.Equal(0, flows[0]);
        Assert.Equal(12d / 7, flows[1], 12);
        Assert.Equal(0, flows[2]);
        Assert.Equal(30d / 7, flows[3], 12);
        Assert.Equal(30d / 7, flows[4], 12);
        Assert.Equal(0, offers[0], 12);
        Assert.Equal(33d / 7, needs[1], 12);
        Assert.Equal(7, received[0], 12);
        Assert.Equal(9, sent[0], 12);
    }

    [Fact]
    public void OverlappingRestrictionsAffectOnlyMatchingRoutesAndRespectTheirEffectiveDates()
    {
        var fixture = ScenarioLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "fixtures", "laboratory.json"));
        var source = fixture.Countries[0];
        var target = fixture.Countries[1];
        var a = source.Regions[0].Id;
        var b = target.Regions[0].Id;
        var month = new DateOnly(2000, 1, 1);
        var scenario = fixture with
        {
            FoodMarket = new(1, [], [new(a, b, 62), new(b, a, 31), new(a, b, 124)], null)
        };
        var first = new EnergySanction("a", source.Id, target.Id, month, month, month.AddMonths(1),
            month.AddMonths(2), .5, "Limit", Instrument: SanctionInstrument.Staples);
        var rules = new EnergySanctions(scenario, [first, first with { Id = "b" }]);
        var state = new SecurityState([], [], Sanctions: [
            new("b", month, month.AddDays(10)), new("a", month, month, EndedOn: month.AddDays(20))]);
        double[] volumes = [62, 31, 124];
        var closed = rules.Settle(state, month, volumes, out var causes, SanctionInstrument.Staples);

        // Ten days under A, ten under both, eleven under B.
        Assert.Equal([26d, 31, 52], volumes);
        Assert.Equal([0, 2], rules.StapleRoutes(source.Id, target.Id).ToArray());
        Assert.Null(causes![1]);
        Assert.Equal(60, closed.Sanctions!.Value.Single(s => s.Id == "a").LastContractUnitsRestricted);
        Assert.Equal(48, closed.Sanctions.Value.Single(s => s.Id == "b").LastContractUnitsRestricted);
        double[] comparison = [62, 31, 124];
        Assert.Same(state, rules.Settle(state, month, comparison, out _, SanctionInstrument.Staples, excluding: "a"));
        Assert.Equal([41d, 31, 82], comparison);
    }

    [Theory]
    [InlineData(0, 1, 0, 0, false)]
    [InlineData(.75, 1, .75, 0, false)]
    [InlineData(1, 1, 1, 0, false)]
    [InlineData(1.25, 1, 1, .25, false)]
    [InlineData(2, 1, 1, .65, false)]
    [InlineData(2, 1, 0, 0, true)]
    [InlineData(2, 2.8, 1, .2, false)]
    [InlineData(2, 3, 1, 0, false)]
    public void SeaReservesUseOnlySpareHandlingAndTheGapUntilHarvest(
        double portLimit, double buyerStock, double urgent, double reserve, bool saturated)
    {
        var fixture = ScenarioLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "fixtures", "laboratory.json"));
        var initial = new WorldEngine(fixture).Create();
        var regions = initial.Regions.Take(3).Select((r, i) => r with
        {
            FoodStock = i switch { 0 => 7, 1 => 0, _ => buyerStock }
        }).ToArray();
        var world = initial with { Regions = [.. regions] };
        var index = regions.Select((r, i) => (r.Id, i)).ToDictionary();
        // January consumption plus February and March must be covered before the April harvest.
        var market = new FoodMarketDefinition(.2,
            [.. regions.Select(r => new StapleRegion(r.Id, 1, 12, 4, r.FoodStock))],
            [new(regions[0].Id, regions[1].Id, 1), new(regions[0].Id, regions[2].Id, 1)], null);
        var civil = new CivilTransportDefinition(
            [.. regions.Select((r, i) => new CivilTerminal(r.Id, r.Id, "port", r.Id, 0, 0,
                new(0, 0, i == 0 ? portLimit : 2)))],
            [.. market.Links.Select(l => new TerminalConnection("food", l.FromRegionId, l.ToRegionId))], null);
        var scenario = fixture with { CivilTransport = civil, FoodMarket = market };
        var month = scenario.Start;
        var terminals = new CivilTransportNetwork(scenario, civil).Open(month, false);
        terminals.StartShipping(scenario, initial, month, new Dictionary<string, Shipyard>());
        if (saturated) terminals.Shipping!.Primary(regions[0].Id, regions[1].Id, "industry", 1e9, 1);
        var food = new FoodMarket(market, index, month, regions.ToDictionary(r => r.Id, _ => 100L));
        FoodSettlement Close(bool record) => food.Close(world, month, false, terminals,
            recordTerminals: record, populationChanges: new Dictionary<string, long>());
        var actual = Close(true);
        var comparison = Close(false);
        var selected = food.CompareTrade(world, month, false, terminals, null, [1, 1],
            null, new Dictionary<string, long>(), [1]);
        var result = terminals.Finish();
        Assert.Equal(urgent, actual.Market.Flows[0].Delivered, 8);
        Assert.Equal(reserve, actual.Market.Flows[1].Delivered, 8);
        Assert.Equal(actual.Market.Flows.ToArray(), comparison.Market.Flows.ToArray());
        Assert.Equal(comparison.Market.Flows[1].Capacity, selected.Capacity);
        Assert.Equal(comparison.Market.Flows[1].Delivered, selected.Delivered);
        var volume = urgent + reserve;
        Assert.Equal(volume, actual.Supplies[0]!.Value.Exports, 8);
        Assert.Equal(reserve, actual.Supplies[2]!.Value.Imports, 8);
        Assert.Equal(volume, result.Terminals[0].Handled.Food, 8);
        Assert.Equal(2, result.Movements.Length);
        Assert.Equal(volume, result.Movements.Sum(m => m.Delivered), 8);
        Assert.Equal(volume * market.ReferencePriceUsd, result.Maritime!.Shipments.Where(s => s.Traffic == "food").Sum(s => s.ValueUsd), 8);
        Assert.Equal(market.ReferencePriceUsd * (1 + .6 * (1 - urgent) / 3), actual.Market.UnitPriceUsd, 8);
    }

    [Theory]
    [InlineData(false, .4)]
    [InlineData(true, .2)]
    public void ClosedPortsCannotDisplaceLandOrdersOrDivertTheRemainingRequest(bool damaged, double delivered)
    {
        var fixture = ScenarioLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "fixtures", "laboratory.json"));
        var initial = new WorldEngine(fixture).Create();
        var regions = initial.Regions.Take(5).Select((r, i) => r with { FoodStock = i == 4 ? 1 : 7 }).ToArray();
        var index = regions.Select((r, i) => (r.Id, i)).ToDictionary();
        var buyer = regions[4].Id;
        var market = new FoodMarketDefinition(.2,
            [.. regions.Select(r => new StapleRegion(r.Id, 1, 12, 4, r.FoodStock))],
            [
                new(regions[0].Id, buyer, .25),
                new(regions[1].Id, buyer, 1),
                new(regions[2].Id, buyer, 1),
                new(regions[3].Id, buyer, 1, new FoodCrossing(null, null))
            ], null);
        var civil = new CivilTransportDefinition(
            [new("closed", "Closed", "port", regions[1].Id, 0, 0, new(0, 0, 0)),
                new("open", "Open", "port", regions[2].Id, 0, 0, new(0, 0, 1)),
                new("receiving", "Receiving", "port", buyer, 0, 0, new(0, 0, 1))],
            [new("food", "closed", "receiving"), new("food", "open", "receiving")],
            new("open", fixture.Start, .8));
        var scenario = fixture with { CivilTransport = civil, FoodMarket = market };
        var terminals = new CivilTransportNetwork(scenario, civil).Open(fixture.Start, damaged);
        terminals.StartShipping(scenario, initial, fixture.Start, new Dictionary<string, Shipyard>());
        var food = new FoodMarket(market, index, fixture.Start, regions.ToDictionary(r => r.Id, _ => 100L));
        var actual = food.Close(initial with { Regions = [.. regions] }, fixture.Start, false, terminals,
            populationChanges: new Dictionary<string, long>());
        Assert.Equal(.25, actual.Market.Flows[0].Delivered, 8);
        Assert.Equal(0, actual.Market.Flows[1].Delivered);
        Assert.Equal(delivered, actual.Market.Flows[2].Delivered, 8);
        Assert.Equal(0, actual.Market.Flows[3].Delivered);
        Assert.Equal(.25 + delivered, actual.Supplies[4]!.Value.Imports, 8);
        var report = terminals.Finish();
        Assert.Equal(2, report.Movements.Length);
        Assert.Equal(2 * delivered, report.Terminals.Sum(t => t.Handled.Food), 8);
        var order = report.Movements.Single(m => m.FromTerminalId == "open");
        Assert.Equal(.4, order.Requested, 8);
        Assert.Equal(delivered, order.Delivered, 8);
        if (!damaged)
        {
            Assert.Null(order.CauseId);
            Assert.Null(order.WithoutRestriction);
            return;
        }
        Assert.Equal(.4, order.WithoutRestriction!.Value, 8);
        Assert.Equal(.04, order.ForegoneReceiptsMillionsUsd, 8);
        Assert.EndsWith("/reserve", order.CauseId);
        Assert.Single(terminals.Events, e => e.Id == order.CauseId);
    }
}
