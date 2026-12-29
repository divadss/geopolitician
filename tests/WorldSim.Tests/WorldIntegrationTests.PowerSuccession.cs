using System.Collections.Immutable;
using System.Text.Json;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Theory]
    [InlineData("BLZ", "MEX", 80, .219)]
    [InlineData("ZAF", "MOZ", 180, 5.8)]
    [InlineData("BWA", "ZAF", 180, .96)]
    public void WorldImportsStartWithTheFirmReservationOnlyOnce(string buyer, string seller, int months, double annual)
    {
        var grid = February.Value.Power!;
        var order = Assert.Single(grid.Countries[buyer].Contracts!, c => c.Carrier == 4 && c.Supplier == seller);
        Assert.Equal(months, order.Months);
        Assert.Equal(annual / 12, order.Minimum, 10);
        Assert.Equal("grid", order.Mode);
        Assert.DoesNotContain(grid.Countries[seller].Contracts!, c => c.Carrier == 4 && c.Supplier == buyer && c.Minimum > 0);
    }

    [Theory]
    [InlineData("MEX", "BLZ", 25)]
    [InlineData("COD", "COG", 50)]
    public void CommercialImportCapacityLimitsBothEndsOfTheSameLine(string seller, string buyer, double megawatts)
    {
        var grid = February.Value.Power!;
        var lines = grid.Countries[buyer].Lines!;
        var line = Assert.Single(lines, l => l.A == seller && l.B == buyer && l.Carrier == 4);
        Assert.Equal(megawatts * 8760 / 1e6 / 12, line.Capacity, 10);
        Assert.Equal(line, Assert.Single(grid.Countries[seller].Lines!, l => l.A == seller && l.B == buyer && l.Carrier == 4));
        Assert.InRange(line.Used, 0, line.Capacity + 1e-10);
        Assert.Equal(line.Used, grid.Countries[buyer].Imports + grid.Countries[buyer].Exports, 9);
    }

    [Theory]
    [InlineData("COD", "RWA", .11)]
    [InlineData("COD", "BDI", .06)]
    [InlineData("TKM", "AFG", .013)]
    public void IsolatedIntertiesCanSupplyTheirOwnGridWithoutProvidingThroughTransit(string seller, string buyer, double annual)
    {
        var power = February.Value.Power!;
        var account = power.Countries[buyer];
        var line = Assert.Single(account.Lines!, l => l.A == seller && l.B == buyer && l.Carrier == 4);
        Assert.Equal(annual / 12, line.Capacity, 10);
        Assert.InRange(line.Used, 0, line.Capacity + 1e-10);
        Assert.Equal(line, Assert.Single(power.Countries[seller].Lines!, l => l.A == seller && l.B == buyer && l.Carrier == 4));
        foreach (var flow in account.Purchases.Where(p => p.Carrier == 4))
        {
            Assert.Equal(seller, flow.Supplier);
            Assert.Empty(flow.Via ?? []);
        }
        Assert.Equal(line.Used, account.Imports + account.Exports, 9);
    }

    [Fact]
    public void IsolatedPowerTradeRequiresSupplyAndStopsDuringHostilities()
    {
        var world = new WorldEngine(Scenario).Create();
        var market = new PowerMarket(Scenario);
        var flows = Scenario.EnergyLinks.Select(l => l.MonthlyUnits).ToArray();
        PowerSystem Settle(bool embargo)
        {
            var disputes = new[] { ("COD", "RWA"), ("COD", "BDI"), ("TKM", "AFG") }
                .Select(p => new DisputeState(p.Item2, "Supply", p.Item1, p.Item2, "", "", -80, -80,
                    world.Date, embargo ? null : world.Date, null, "", [], ActiveWarId: p.Item2));
            // Isolate the source from a competing trunk-line buyer in
            // both cases. Unused power is needed before any bid can clear.
            var outage = new DisputeState("South", "Supply", "COD", "ZMB", "", "", -80, -80,
                world.Date, null, null, "", [], ActiveWarId: "South");
            var state = world with { Security = world.Security! with { Disputes = [outage, .. disputes] } };
            return market.Close(state, world.Date, flows, null, ImmutableArray.CreateBuilder<WorldEvent>());
        }

        var interrupted = Settle(true);
        var trading = Settle(false);
        foreach (var code in new[] { "RWA", "BDI", "AFG" })
        {
            var account = trading.Countries[code];
            Assert.Equal(0, interrupted.Countries[code].Imports);
            Assert.All(account.Purchases.Where(p => p.Carrier == 4), p => Assert.Empty(p.Via ?? []));
            Assert.True(account.Imports > 0, code);
            Assert.True(account.Unserved < interrupted.Countries[code].Unserved, code);
        }
    }

    [Fact]
    public void PowerSuccessionPreservesBothEndsOfAnExpandedLineAndTheOutstandingContracts()
    {
        var world = February.Value;
        var source = world.Power!;
        var prev = source.Countries["PSX"];
        var seller = source.Countries["ISR"];
        var line = prev.Lines!.Single(l => l.Carrier == 4 && l.A == "ISR");
        var expanded = line with { Added = .1, Capacity = line.Capacity + .1, ConstructionMonths = 4, CongestedMonths = 2 };
        var sale = new EnergyContract(4, "PSX", "grid", 19, .02, 1.1);
        var purchase = sale with { Supplier = "ISR", Minimum = .12 };
        var power = source with { Countries = source.Countries.ToDictionary() };
        power.Countries["PSX"] = prev with { Lines = [expanded], Contracts = [purchase] };
        power.Countries["ISR"] = seller with
        {
            Lines = seller.Lines!.Select(l => l == line ? expanded : l).ToArray(),
            Contracts = [sale]
        };
        var grid = new Independence("TMP", "Test", "tmp", "PSX", ["PS-GZZ"], world.Date);
        var split = PowerMarket.Partition(power, Scenario, grid, ["PS-GZZ"], .25);
        var a = split.Countries["PSX"];
        var b = split.Countries["TMP"];
        var s = split.Countries["ISR"];
        var paths = s.Lines!.Where(l => l.B is "PSX" or "TMP").ToArray();
        Assert.Equal(2, paths.Length);
        Assert.Equal(expanded.Capacity, paths.Sum(l => l.Capacity), 9);
        Assert.Equal(expanded.Added, paths.Sum(l => l.Added), 9);
        Assert.Equal(expanded.Used, paths.Sum(l => l.Used), 9);
        Assert.All(paths, l =>
        {
            Assert.True(l.Capacity > 0);
            Assert.Equal(4, l.ConstructionMonths);
            Assert.Equal(2, l.CongestedMonths);
            Assert.Equal(l, Assert.Single(split.Countries[l.B].Lines!));
        });
        Assert.Equal(.12, a.Contracts!.Single().Minimum + b.Contracts!.Single().Minimum, 10);
        Assert.Equal(.02, s.Contracts!.Sum(c => c.Minimum), 10);
        Assert.All(s.Contracts!, c => Assert.Equal(19, c.Months));
        Assert.Equal(.12, power.Countries["PSX"].Contracts!.Single().Minimum);
        Assert.Equal(line, source.Countries["PSX"].Lines!.Single());

        var after = world with
        {
            Constitution = new([], [grid], []),
            Regions = [.. world.Regions.Where(r => r.Id != "PS-GZZ"), world.Regions.Single(r => r.Id == "PS-GZZ")],
            Countries = world.Countries.Add(world.Countries.Single(c => c.Id == "PSX") with { Id = "TMP", Development = null }),
            Power = JsonSerializer.Deserialize<PowerSystem>(JsonSerializer.Serialize(split))
        };
        var map = Scenario.At(after);
        // Transmission rights do not create an exportable surplus. Give the
        // seller spare capacity independently of the weather in this month.
        var origins = map.EnergyOrigins.ToDictionary();
        origins["ISR"] = origins["ISR"] with { Demand = origins["ISR"].Demand * .45 };
        map = map with { EnergyOrigins = origins };
        var market = new PowerMarket(map, new PowerMarket(map));
        var on = world.Date;
        var next = market.Close(after, on, map.EnergyLinks.Select(l => l.MonthlyUnits).ToArray(),
            new MaritimeTrade(map, after, on, new Dictionary<string, Shipyard>(), _ => 1),
            ImmutableArray.CreateBuilder<WorldEvent>());
        var surviving = next.Countries["ISR"].Lines!.Where(l => l.B is "PSX" or "TMP").ToArray();
        Assert.Equal(2, surviving.Length);
        Assert.Equal(expanded.Capacity, surviving.Sum(l => l.Capacity), 9);
        Assert.Contains(next.Countries["TMP"].Purchases, p => p is { Carrier: 4, Supplier: "ISR", Volume: > 0 });
        Assert.Contains(next.Countries["TMP"].Contracts!, c => c is { Carrier: 4, Supplier: "ISR", Months: 18 });
    }

    [Fact]
    public void PowerSuccessionKeepsRealLandLinksAndDoesNotBridgeIslandsOrRemoteBorders()
    {
        var world = February.Value;
        var power = world.Power!;
        var spain = power.Countries["ESP"];
        HashSet<string> coast = ["ES-B", "ES-GI", "ES-L", "ES-T"];
        var capacity = PowerMarket.TransferCapacity(Scenario, spain, coast);
        Assert.True(capacity > 0);
        var state = new Independence("CAT", "Catalonia", "cat", "ESP", [.. coast], world.Date)
        {
            Terms = new(.5, null, true) { GridCapacity = capacity }
        };
        var revised = PowerMarket.Partition(power, Scenario, state, coast, .15);
        var grid = revised.Countries["CAT"];
        Assert.Contains(grid.Lines!, l => l is { A: "ESP", B: "CAT", Carrier: 4 } && l.Capacity == capacity);
        Assert.Contains(grid.Lines!, l => l is { A: "FRA", B: "CAT", Carrier: 4 });
        Assert.Contains(grid.Lines!, l => l is { A: "CAT", B: "FRA", Carrier: 1 });
        Assert.DoesNotContain(grid.Lines!, l => l.A == "PRT" || l.B == "PRT");
        Assert.Equal(spain.LngImportCapacity, grid.LngImportCapacity + revised.Countries["ESP"].LngImportCapacity, 10);
        var island = state with { Id = "TMP", Regions = ["ES-PM"] };
        Assert.Equal(0, PowerMarket.TransferCapacity(Scenario, spain, ["ES-PM"]));
        var detached = PowerMarket.Partition(power, Scenario, island, ["ES-PM"], .05);
        Assert.Empty(detached.Countries["TMP"].Lines!);
        Assert.Equal(spain.Lines!, detached.Countries["ESP"].Lines!);
    }

    [Fact]
    public void PowerSuccessionRebuildsTheTerritorialIndexWhenBranchesReuseTheSameStateCode()
    {
        var engine = new WorldEngine(Scenario);
        var world = February.Value;
        WorldState Fork(string region)
        {
            var state = new Independence("TMP", "Test", "tmp", "ESP", [region], world.Date);
            return world with
            {
                Constitution = new([], [state], []),
                Regions = [.. world.Regions.Where(r => r.Id != region), world.Regions.Single(r => r.Id == region)],
                Countries = world.Countries.Add(world.Countries.Single(c => c.Id == "ESP") with { Id = "TMP" })
            };
        }
        var a = Fork("ES-GI");
        var b = Fork("ES-PM");
        Assert.True(engine.CanRestore(a));
        Assert.True(engine.CanRestore(b));
        Assert.False(engine.CanRestore(a with { Regions = b.Regions }));
        Assert.True(engine.CanRestore(world));
    }
}
