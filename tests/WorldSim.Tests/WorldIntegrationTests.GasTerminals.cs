using System.Text.Json;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Theory]
    [InlineData(true, 48, 900)]
    [InlineData(false, 30, 240)]
    public void GasTerminalNeedsInvestmentAndStaysWithThePort(bool exporter, int duration, double unitCost)
    {
        var world = February.Value.Power!;
        var source = world.Countries["CAN"];
        var site = source.Regions[0].Region;
        var project = new GasTerminalProject(site, exporter, 1, 0);
        var book = source with { Terminal = project, LngCapacity = 0, LngImportCapacity = 0, LngExportCapacity = 0 };
        var total = 0d;
        void Build(double share, double inputs = 1)
        {
            var work = new PowerConstruction();
            var invoice = work.ScheduleTerminal("CAN", book.Terminal!, inputs);
            var power = world with { Countries = new() { ["CAN"] = book with { InvestmentUsd = invoice } } };
            var regions = source.Regions.Sum(r => r.Demand);
            work.Settle(power, grid => share * invoice * grid.Demand / regions / PowerConstruction.InvestmentLimit);
            book = power.Countries["CAN"];
            total += book.InvestmentUsd;
        }

        Build(1, 0);
        Build(0);
        Assert.Equal(0, book.Terminal!.FundedMonths);
        Assert.Equal(0, total);
        Build(.5);
        Assert.Equal(.5, book.Terminal!.FundedMonths, 8);
        var json = JsonSerializer.Serialize(book);
        book = JsonSerializer.Deserialize<PowerAccount>(json)!;
        Assert.Equal(.5, book.Terminal!.FundedMonths, 8);
        Assert.Equal(project.Region, book.Terminal.Region);
        Assert.Equal(book.Terminal, PowerMarket.Partition(book, [site], true, .1).Terminal);
        Assert.Null(PowerMarket.Partition(book, [site], false, .9).Terminal);
        for (var i = 1; i < duration; i++) Build(1);
        Assert.Equal(0, book.LngCapacity);
        Build(1);
        Assert.Null(book.Terminal);
        Assert.Equal(unitCost, total, 7);
        Assert.Equal(1, book.LngCapacity);
        Assert.Equal(exporter ? 1 : 0, book.LngExportCapacity);
        Assert.Equal(exporter ? 0 : 1, book.LngImportCapacity);
        var child = PowerMarket.Partition(book, [site], true, .1);
        var parent = PowerMarket.Partition(book, [site], false, .9);
        Assert.Equal(1, child.LngCapacity);
        Assert.Equal(0, parent.LngCapacity);
        Assert.Equal(book.LngImportCapacity, child.LngImportCapacity);
        Assert.Equal(book.LngExportCapacity, child.LngExportCapacity);
        Assert.Null(parent.TerminalSites);
    }

    [Fact]
    public void TerminalOrdersRequireRealGasDemandOrARecoverableSurplus()
    {
        foreach (var id in new[] { "CAN", "NOR" })
        {
            var origin = February.Value.Power!.Countries[id];
            var fuels = (FuelBook[])origin.Fuels.Clone();
            var book = origin with
            {
                Fuels = fuels,
                LngExportCapacity = 0,
                LngImportCapacity = 0,
                LngSent = 0,
                AtSea = 0,
                Concentration = .55
            };
            double Order() => PowerMarket.TerminalOrder(book, 1, 25000, false);
            var line = fuels[1] = fuels[1] with
            {
                Production = 20,
                Demand = 5,
                Used = 5,
                Capacity = 20,
                Deposit = 2400,
                Exports = 0
            };
            Assert.True(Order() > 0);
            Assert.Equal(0, PowerMarket.TerminalOrder(book, .2, 25000, false));
            Assert.Equal(0, PowerMarket.TerminalOrder(book, 1, 25000, true));
            fuels[1] = line with { Exports = 15 };
            Assert.Equal(0, Order());
            fuels[1] = line with { Deposit = 0 };
            Assert.Equal(0, Order());
            fuels[1] = line with { Production = 0, Deposit = 0, Capacity = 0, Used = 2 };
            Assert.True(Order() < 0);
            Assert.Equal(0, PowerMarket.TerminalOrder(book with { LngImportCapacity = 5 }, 1, 25000, false));
        }
    }

    [Fact]
    public void TerminalCommissioningDatesStayInsideHistoricalExperiments()
    {
        var date = new DateOnly(2020, 1, 1);
        var world = new WorldEngine(Scenario).Create();
        PowerSystem Settle(Scenario scenario, WorldState start)
        {
            var market = new PowerMarket(scenario);
            return market.Close(start, date, scenario.EnergyLinks.Select(l => l.MonthlyUnits).ToArray(),
                null, System.Collections.Immutable.ImmutableArray.CreateBuilder<WorldEvent>());
        }
        var active = Settle(Scenario, world);
        var observed = Settle(WorldTestData.Reference, world);
        foreach (var id in new[] { "POL", "PRT" })
        {
            Assert.True(observed.Countries[id].LngImportCapacity > 0);
            Assert.Equal(0, active.Countries[id].LngImportCapacity);
        }
        foreach (var id in new[] { "RUS", "NOR" })
        {
            Assert.True(observed.Countries[id].LngExportCapacity > 0);
            Assert.Equal(0, active.Countries[id].LngExportCapacity);
        }
        Assert.True(active.Countries["JPN"].LngImportCapacity > 0);
        var opening = NetworkClose(world, Scenario.Start);
        Assert.Equal(active.Countries["JPN"].LngImportCapacity, opening.Countries["JPN"].LngImportCapacity);
        var carried = Settle(Scenario, world with { Power = observed });
        Assert.Equal(observed.Countries["POL"].LngImportCapacity, carried.Countries["POL"].LngImportCapacity);
        Assert.Equal(observed.Countries["RUS"].LngExportCapacity, carried.Countries["RUS"].LngExportCapacity);
    }

    [Fact]
    public void TerminalOrderNeedsAnOpenPortAndARealTradingPartner()
    {
        var world = February.Value;
        var power = world.Power!;
        var month = Scenario.Start.AddYears(1);
        var books = new Dictionary<string, PowerAccount>(power.Countries);
        foreach (var id in books.Keys)
        {
            var book = books[id];
            books[id] = book with { LngExportCapacity = 0 };
        }
        foreach (var id in new[] { "POL", "PRT", "CZE" })
        {
            var book = books[id];
            var fuels = (FuelBook[])book.Fuels.Clone();
            fuels[1] = fuels[1] with { Production = 0, Demand = 4, Used = 1 };
            books[id] = book with { Fuels = fuels, LngImportCapacity = 0, TerminalPressure = -11 };
        }
        var start = world with { Power = power with { Countries = books } };
        var closed = NetworkClose(start, month);
        Assert.Null(closed.Countries["POL"].Terminal);
        Assert.Null(closed.Countries["PRT"].Terminal);
        var source = books["CAN"];
        var gas = (FuelBook[])source.Fuels.Clone();
        gas[1] = gas[1] with { Capacity = 60, Deposit = 7200, Demand = 10, Exports = 12 };
        books["CAN"] = source with { Fuels = gas, LngExportCapacity = 15 };
        var yards = MaritimeAccounts.Yards(Scenario, start);
        var ports = Scenario.CivilTransport!.Terminals.ToDictionary(t => t.Id);
        var links = Scenario.EnergyLinks.Select(l => l.MonthlyUnits).ToArray();
        PowerSystem BlockPorts(WorldState state)
        {
            var shipping = new MaritimeTrade(Scenario, state, month, yards,
                id => ports[id].RegionId.StartsWith("PT-", StringComparison.Ordinal) ? 0 : 1);
            return new PowerMarket(Scenario).Close(state, month, links, shipping,
                System.Collections.Immutable.ImmutableArray.CreateBuilder<WorldEvent>());
        }
        var blocked = BlockPorts(start);
        Assert.Null(blocked.Countries["PRT"].Terminal);
        Assert.NotNull(blocked.Countries["POL"].Terminal);
        var pending = new PowerConstruction();
        var funded = NetworkClose(start, month, pending);
        Assert.Null(funded.Countries["CZE"].Terminal);
        pending.Settle(funded, _ => 0);
        foreach (var id in new[] { "POL", "PRT" })
        {
            var order = funded.Countries[id].Terminal;
            Assert.NotNull(order);
            Assert.False(order.Export);
            Assert.Equal(0, order.FundedMonths);
            Assert.Contains(Scenario.CivilTransport!.Terminals, p =>
                p.RegionId == order.Region && p.Mode == "port" && !p.SmallLanding && !p.Caspian);
        }
        var suspended = BlockPorts(start with { Power = funded });
        Assert.Equal(funded.Countries["PRT"].Terminal, suspended.Countries["PRT"].Terminal);
        Assert.True(suspended.Countries["POL"].Terminal?.FundedMonths > 0);
        var next = NetworkClose(start with { Power = funded }, month.AddMonths(1));
        foreach (var id in new[] { "POL", "PRT" })
            Assert.True(next.Countries[id].Terminal?.FundedMonths > 0);
    }
}
