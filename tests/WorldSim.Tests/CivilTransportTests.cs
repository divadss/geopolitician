using System.Text.Json;
using Microsoft.Data.Sqlite;
using WorldSim.Application;
using WorldSim.Core;
using WorldSim.Data;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed class CivilTransportTests : IDisposable
{
    private static readonly DateOnly Settlement = new(2001, 1, 1);
    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("worldsim-terminal-");

    [Fact]
    public void TwoEnergyRoutesShareTheRestrictedPortsCapacity()
    {
        using var store = Store();
        var runner = new WorldRunner(Scenario(), store, TimeProvider.System);
        var (observed, baseline) = Assert.Single(runner.CompareTerminals());
        Assert.Equal(Settlement, observed.Date);
        Assert.Equal(38, Terminal(observed, "north-coast-port").Available.Energy);
        Assert.Equal(38, Terminal(observed, "north-coast-port").Handled.Energy, 10);
        Assert.Equal(76, Terminal(baseline, "north-coast-port").Handled.Energy, 10);
        Assert.Equal(30, observed.EnergyFlows[0], 10);
        Assert.Equal(8, observed.EnergyFlows[1], 10);
        Assert.Equal(60, baseline.EnergyFlows[0], 10);
        Assert.Equal(16, baseline.EnergyFlows[1], 10);
        Assert.All(observed.CivilTransport!.Movements.Where(movement => movement.Traffic == "energy"),
            movement => Assert.NotNull(movement.CauseId));
        Assert.Equal(new DateOnly(2000, 1, 1), runner.Current.World.Date);
    }

    [Fact]
    public void SpareCapacityIsReofferedWhenOneDestinationFills()
    {
        var scenario = Scenario();
        var transport = scenario.CivilTransport!;
        var configured = transport with
        {
            Terminals = [.. transport.Terminals.Select(terminal => terminal.Id switch
            {
                "north-coast-port" => terminal with { MonthlyCapacity = terminal.MonthlyCapacity with { Energy = 25 } },
                "valley-port" => terminal with { MonthlyCapacity = terminal.MonthlyCapacity with { Energy = 10 } },
                _ => terminal
            })],
            Disruption = null
        };
        var result = Advance(scenario with { CivilTransport = configured }, new DateOnly(2000, 2, 1));
        Assert.Equal(10, result.EnergyFlows[0], 10);
        Assert.Equal(15, result.EnergyFlows[1], 10);
        Assert.Equal(25, Terminal(result, "north-coast-port").Handled.Energy, 10);
    }

    [Fact]
    public void UndeliveredStaplesStayInTheOriginStock()
    {
        var scenario = Scenario();
        var transport = scenario.CivilTransport! with
        {
            Disruption = new TerminalDisruption("highlands-port", new DateOnly(2000, 8, 1), 0.5)
        };
        var settled = Advance(scenario with { CivilTransport = transport }, new DateOnly(2000, 9, 1), harvestShock: false);
        var highlands = settled.Regions.Single(region => region.Id == "ARV-02");
        var lydia = settled.Regions.Single(region => region.Id == "LYD-02");
        var vesper = settled.Regions.Single(region => region.Id == "VES-02");
        Assert.Equal(1, Terminal(settled, "highlands-port").Handled.Food, 10);
        Assert.Equal(0.625, lydia.Accounts!.Food!.Imports, 10);
        Assert.Equal(0.375, vesper.Accounts!.Food!.Imports, 10);
        Assert.Equal(12, highlands.FoodStock, 10);
        Assert.Equal(highlands.NominalOutput, highlands.OutputExpenditure, 8);
        Assert.Equal(lydia.NominalOutput, lydia.OutputExpenditure, 8);
    }

    [Fact]
    public void AirportThroughputChangesVisitorsAndTheirMatchingSpending()
    {
        var scenario = Scenario();
        var transport = scenario.CivilTransport! with
        {
            Disruption = new TerminalDisruption("north-coast-airport", new DateOnly(2000, 7, 1), 0.9)
        };
        var settled = Advance(scenario with { CivilTransport = transport }, new DateOnly(2000, 8, 1), passengerRestriction: false);
        var flight = settled.Tourism!.Flows.Single(flow => flow.Mode == "air");
        Assert.Equal(80, flight.OvernightTrips);
        Assert.Equal(80, Terminal(settled, "north-coast-airport").Handled.Passengers);
        Assert.Equal(80, Terminal(settled, "capital-airport").Handled.Passengers);
        var origin = settled.Regions.Single(region => region.Id == "ARV-01");
        var destination = settled.Regions.Single(region => region.Id == "LYD-02");
        Assert.Equal(origin.NominalOutput, origin.OutputExpenditure, 8);
        Assert.Equal(destination.NominalOutput, destination.OutputExpenditure, 8);
    }

    [Fact]
    public void RestoredRunPreservesMovementsAndLinksThemToTheTerminalEvent()
    {
        using (var store = Store())
        {
            var runner = new WorldRunner(Scenario(), store, TimeProvider.System);
            while (runner.Current.World.Date < Settlement)
            {
                runner.Execute(new(Guid.NewGuid(), "month", null));
            }
        }
        using var reopened = Store();
        var restored = new WorldRunner(Scenario(), reopened, TimeProvider.System);
        var world = restored.Current.World;
        Assert.Equal(Settlement, world.Date);
        var movement = world.CivilTransport!.Movements.Single(route => route.ToTerminalId == "valley-port");
        Assert.Equal(30, movement.Delivered, 10);
        var routeEvent = restored.Event(movement.CauseId!)!;
        Assert.Equal("LYD-01", routeEvent.RegionId);
        Assert.Equal("ARV-01", restored.Event(routeEvent.CauseId!)!.RegionId);
        restored.Execute(new(Guid.NewGuid(), "month", null));
        Assert.Equal(76, Terminal(restored.Current.World, "north-coast-port").Available.Energy);
    }

    [Fact]
    public void ImportRejectsBindingAnAirRouteToAPort()
    {
        var scenario = Scenario();
        var transport = scenario.CivilTransport!;
        var invalid = new TerminalConnection("passengers", "north-coast-port", "capital-airport");
        var path = Path.Combine(_directory.FullName, "invalid.json");
        using (var stream = File.Create(path))
        {
            JsonSerializer.Serialize(stream, scenario with
            {
                CivilTransport = transport with
                { Connections = transport.Connections.SetItem(4, invalid) }
            }, ScenarioLoader.JsonOptions);
        }
        Assert.Throws<InvalidDataException>(() => ScenarioLoader.Load(path));
    }

    private SqliteRunStore Store() => new(Path.Combine(_directory.FullName, "terminals.db"));

    private static Scenario Scenario()
    {
        var data = Path.Combine(AppContext.BaseDirectory, "data");
        var scenario = ScenarioLoader.Load(Path.Combine(data, "fixtures", "laboratory.json"));
        using var stream = File.OpenRead(Path.Combine(data, "fixtures", "demo-civil-transport.json"));
        var transport = JsonSerializer.Deserialize<CivilTransportDefinition>(stream, ScenarioLoader.JsonOptions)
            ?? throw new InvalidDataException("The civil transport test fixture is empty.");
        return scenario with { CivilTransport = transport };
    }

    private static WorldState Advance(Scenario scenario, DateOnly end, bool harvestShock = true, bool passengerRestriction = true)
    {
        var engine = new WorldEngine(scenario);
        var state = engine.Create();
        while (state.Date < end) state = engine.Advance(state, true, harvestShock, passengerRestriction);
        return state;
    }

    private static TerminalActivity Terminal(WorldState world, string terminalId) =>
        world.CivilTransport!.Terminals.Single(item => item.TerminalId == terminalId);

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        foreach (var file in _directory.EnumerateFiles()) file.Delete();
        _directory.Delete();
    }
}
