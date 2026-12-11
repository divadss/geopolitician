using System.Text.Json;
using WorldSim.Core;
using WorldSim.Data;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed class PublicInvestmentTests
{
    [Fact]
    public void World2000GovernmentsBuildCapacityAndSettleConstructionInTheirBudgets()
    {
        var scenario = Load("scenarios", "00-world.json");
        var engine = new WorldEngine(scenario);
        var state = engine.Create();
        var completions = new HashSet<string>(StringComparer.Ordinal);
        while (state.Date < new DateOnly(2002, 10, 1))
        {
            state = Advance(engine, state, state.Date.AddMonths(1));
            foreach (var item in state.Events.Where(item => item.Type == "public_construction_completed"))
                Assert.True(completions.Add(item.Id));
        }

        var projects = state.PublicProjects ?? [];
        foreach (var definition in scenario.PublicInvestment!.Projects)
        {
            var project = Assert.Single(projects, item => item.ProjectId == definition.Id);
            Assert.NotNull(project.CompletedOn);
            Assert.Equal(definition.CostMillionsUsd, project.SpentMillionsUsd, 6);
            Assert.True(project.CompletedOn >= project.StartedOn.AddMonths(definition.ConstructionMonths - 1));
        }
        Assert.Equal(3, completions.Count);
        Assert.Equal(11900, state.Regions.Single(item => item.Id == "CZ-10").PublicServices!.Education!.Capacity.PhysicalUnits);
        var hospital = state.Regions.Single(item => item.Id == "SK-BL").PublicServices!.Healthcare!;
        Assert.Equal(23224, hospital.Capacity.PhysicalUnits);
        Assert.Equal(15500, hospital.Capacity.FundedUnits);
        var bratislavaSchools = state.Regions.Single(item => item.Id == "SK-BL").PublicServices!.Education!;
        Assert.Equal(5852, bratislavaSchools.Capacity.PhysicalUnits);
        Assert.Equal(5560, bratislavaSchools.Admitted);
        Assert.Equal(22, state.CivilTransport!.Terminals.Single(item => item.TerminalId == "kushiro-energy-terminal").Available.Energy);
    }

    [Fact]
    public void CabinetProgrammeChangesConstructionFundingAndCaretakersDelayNewProjects()
    {
        var scenario = Load("scenarios", "00-world.json");
        var engine = new WorldEngine(scenario);
        var before = Advance(engine, engine.Create(), new DateOnly(2000, 10, 31));
        var index = scenario.Countries.IndexOf(scenario.Countries.Single(item => item.Id == "CZE"));
        var office = before.Countries[index];
        var parties = scenario.Countries[index].Assembly!.Parties.Where(item => !item.Value.Unaffiliated).ToArray();
        var lessMarket = parties.MinBy(item => PartyPlatform.ForFamily(item.Value.Family).EconomicFreedom).Key;
        var moreMarket = parties.MaxBy(item => PartyPlatform.ForFamily(item.Value.Family).EconomicFreedom).Key;
        var first = WithCabinet(lessMarket);
        var second = WithCabinet(moreMarket);
        Assert.True(first.Countries[index].Budget!.PublicInvestment > second.Countries[index].Budget!.PublicInvestment);
        Assert.Equal(0, WithCabinet(lessMarket, caretaker: true).Countries[index].Budget!.PublicInvestment);

        WorldState WithCabinet(string party, bool caretaker = false) => engine.Advance(before with
        {
            Countries = before.Countries.SetItem(index, office with
            {
                Budget = office.Budget! with { Revenue = (office.Budget!.Pensions?.Payments ?? 0) + 300 },
                Assembly = office.Assembly! with { Cabinet = [party], Caretaker = caretaker },
            })
        }, false);
    }

    [Fact]
    public void ANewTerminalHandlesTrafficOnlyAfterTheConstructionIsPaidAndSaved()
    {
        var scenario = Load("fixtures", "laboratory.json");
        var transport = JsonSerializer.Deserialize<CivilTransportDefinition>(
            File.ReadAllText(Data("fixtures", "demo-civil-transport.json")), ScenarioLoader.JsonOptions)!;
        const string target = "valley-port";
        var configured = scenario with
        {
            CivilTransport = transport with
            {
                Terminals = [.. transport.Terminals.Select(item => item.Id == target
                    ? item with { MonthlyCapacity = new(0, 0, 0) } : item)]
            },
            PublicInvestment = new(0.10, 10, [new("valley-cargo", "Valley cargo terminal", target, PublicCapacityKind.Energy, 40, 0.1, 2)]),
        };
        var path = Path.GetTempFileName();
        try
        {
            File.WriteAllText(path, JsonSerializer.Serialize(configured, ScenarioLoader.JsonOptions));
            var engine = new WorldEngine(ScenarioLoader.Load(path));
            var march = Advance(engine, engine.Create(), new DateOnly(2000, 3, 1));
            Assert.Equal(0, march.CivilTransport!.Terminals.Single(item => item.TerminalId == target).Handled.Energy);
            var inProgress = Assert.Single(march.PublicProjects ?? []);
            Assert.Null(inProgress.CompletedOn);
            Assert.Equal(0.05, inProgress.SpentMillionsUsd, 8);

            var saved = JsonSerializer.Deserialize<WorldState>(JsonSerializer.Serialize(march, ScenarioLoader.JsonOptions), ScenarioLoader.JsonOptions)!;
            var april = Advance(engine, saved, new DateOnly(2000, 4, 1));
            Assert.Equal(april.Date, Assert.Single(april.PublicProjects ?? []).CompletedOn);
            var may = Advance(engine, april, new DateOnly(2000, 5, 1));
            var terminal = may.CivilTransport!.Terminals.Single(item => item.TerminalId == target);
            Assert.Equal(40, terminal.Available.Energy);
            Assert.Equal(40, terminal.Handled.Energy);
        }
        finally { File.Delete(path); }
    }

    private static Scenario Load(string directory, string file) => ScenarioLoader.Load(Data(directory, file));
    private static string Data(string directory, string file) => Path.Combine(AppContext.BaseDirectory, "data", directory, file);

    private static WorldState Advance(WorldEngine engine, WorldState state, DateOnly end)
    {
        while (state.Date < end) state = engine.Advance(state, false);
        return state;
    }
}
