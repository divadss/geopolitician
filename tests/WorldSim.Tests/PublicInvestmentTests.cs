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
        while (state.Date < new DateOnly(2003, 4, 1))
        {
            state = Advance(engine, state, state.Date.AddMonths(1));
            foreach (var item in state.Events.Where(item => item.Type == "public_construction_completed"))
                Assert.True(completions.Add(item.Id));
        }

        var projects = state.PublicProjects ?? [];
        var definitions = scenario.PublicInvestment!.Projects.ToDictionary(item => item.Id, StringComparer.Ordinal);
        var complete = projects.Where(item => item.CompletedOn is not null).ToArray();
        Assert.True(complete.Length > 3);
        Assert.Equal(complete.Length, completions.Count);
        foreach (var project in projects)
        {
            var definition = definitions[project.ProjectId];
            Assert.InRange(project.SpentMillionsUsd, 0, definition.CostMillionsUsd + 1e-8 * definition.CostMillionsUsd);
            if (project.CompletedOn is null) continue;
            Assert.Equal(definition.CostMillionsUsd, project.SpentMillionsUsd, 1e-8 * definition.CostMillionsUsd);
            Assert.True(project.CompletedOn >= project.StartedOn.AddMonths(definition.ConstructionMonths - 1));
        }
        var hospitals = complete.Select(item => definitions[item.ProjectId]).Where(item => item.Kind == PublicCapacityKind.Healthcare).ToArray();
        Assert.NotEmpty(hospitals);
        Assert.Contains(hospitals, item =>
            state.Regions.Single(region => region.Id == item.TargetId).PublicServices!.Healthcare!.Capacity.PhysicalUnits >
                scenario.PublicServices!.Regions.Single(region => region.RegionId == item.TargetId).Healthcare!.PhysicalUnits);
    }

    [Fact]
    public void CabinetProgrammeChangesConstructionFundingAndCaretakersDelayNewProjects()
    {
        var scenario = Load("scenarios", "00-world.json");
        const string target = "CZ-10";
        const string expansion = "prague-school-capacity";
        var investment = scenario.PublicInvestment!;
        scenario = scenario with
        {
            PublicInvestment = investment with
            {
                Projects = [investment.Projects.Single(item => item.Id == expansion)],
                Maintenance = [.. (investment.Maintenance ?? []).Where(item => item.TargetId == target)]
            }
        };
        var engine = new WorldEngine(scenario);
        var before = Advance(engine, engine.Create(), new DateOnly(2000, 10, 31));
        // Compare new authorizations without inherited commitments of either type.
        before = before with
        {
            PublicProjects = [],
            Regions = [.. before.Regions.Select(r => r with { Transport = r.Transport! with { Project = null } })]
        };
        var regionIndex = Array.FindIndex(before.Regions.ToArray(), item => item.Id == target);
        var region = before.Regions[regionIndex];
        var services = region.PublicServices!;
        var education = services.Education!;
        var index = scenario.Countries.IndexOf(scenario.Countries.Single(item => item.Id == "CZE"));
        var office = before.Countries[index];
        var parties = scenario.Countries[index].Assembly!.Parties.Where(item => !item.Value.Unaffiliated).ToArray();
        var lessMarket = parties.MinBy(item => PartyPlatform.ForFamily(item.Value.Family).EconomicFreedom).Key;
        var moreMarket = parties.MaxBy(item => PartyPlatform.ForFamily(item.Value.Family).EconomicFreedom).Key;
        var first = WithCabinet(lessMarket);
        var second = WithCabinet(moreMarket);
        Assert.True(first.Countries[index].Budget!.PublicInvestment > second.Countries[index].Budget!.PublicInvestment,
            $"Spending under the first cabinet was {first.Countries[index].Budget!.PublicInvestment}, second {second.Countries[index].Budget!.PublicInvestment}");
        Assert.Equal(0, WithCabinet(lessMarket, caretaker: true).Countries[index].Budget!.PublicInvestment);

        WorldState WithCabinet(string party, bool caretaker = false) => engine.Advance(before with
        {
            Regions = before.Regions.SetItem(regionIndex, region with
            {
                PublicServices = services with
                {
                    Education = education with { Capacity = education.Capacity with { Demand = education.Capacity.Demand + 2000 } }
                }
            }),
            Countries = before.Countries.SetItem(index, office with
            {
                Debt = 0,
                Budget = office.Budget! with { Revenue = (office.Budget!.Pensions?.Payments ?? 0) + 700 },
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
