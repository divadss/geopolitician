using WorldSim.Core;
using WorldSim.Data;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed class ElectionCalendarTests
{
    [Fact]
    public void DocumentedElectionsOccurOnTheirPollingDates()
    {
        var engine = new WorldEngine(Scenario());
        var state = engine.Create();
        Assert.Equal(new DateOnly(2002, 6, 15), Country(state, "CZE").NextElection);
        Assert.Equal(new DateOnly(2002, 9, 22), Country(state, "DEU").NextElection);
        Assert.Equal(new DateOnly(2001, 9, 10), Country(state, "NOR").NextElection);

        List<WorldEvent> elections = [];
        while (state.Date < new DateOnly(2002, 9, 22))
        {
            state = engine.Advance(state, true);
            elections.AddRange(state.Events.Where(item => item.Type == "general_election"));
        }
        Assert.Equal(new[]
        {
            ("NOR", new DateOnly(2001, 9, 10)), ("CZE", new DateOnly(2002, 6, 15)), ("DEU", new DateOnly(2002, 9, 22)),
        }, elections.Select(item => (item.CountryId, item.Date)));
        Assert.Equal(new DateOnly(2005, 9, 12), Country(state, "NOR").NextElection);
    }

    [Fact]
    public void AmendmentChangesTheScheduleWhenItTakesEffect()
    {
        var effective = new DateOnly(2000, 2, 15);
        var scenario = Scenario();
        scenario = scenario with
        {
            Countries = [.. scenario.Countries.Select(country => country.Id == "NOR"
                ? country with { ElectionLaw = country.ElectionLaw! with { Amendments = [new(effective, 3)] } }
                : country)],
        };
        var engine = new WorldEngine(scenario);
        var state = AdvanceTo(engine, engine.Create(), effective.AddDays(-1));
        Assert.Equal(4, Country(state, "NOR").ElectionCycle!.TermYears);

        state = engine.Advance(state, true);
        var norway = Country(state, "NOR");
        Assert.Equal(3, norway.ElectionCycle!.TermYears);
        Assert.Equal(new DateOnly(2000, 9, 11), norway.NextElection);
        Assert.Contains(state.Events, item => item.Type == "election_law_changed" && item.Date == effective);

        state = AdvanceTo(engine, state, norway.NextElection);
        Assert.Equal(new DateOnly(2003, 9, 8), Country(state, "NOR").NextElection);
        Assert.Contains(state.Events, item => item.Type == "general_election" && item.CountryId == "NOR");
    }

    [Fact]
    public void ExistingSnapshotsGainARealScheduleWithoutChangingGovernmentHistory()
    {
        var engine = new WorldEngine(Scenario());
        var state = engine.Create();
        var legacy = state with
        {
            Date = new(2002, 1, 1),
            Countries = [.. state.Countries.Select(country => country with
            {
                NextElection = new(2004, 1, 1), ElectionCycle = null, GovernmentSupport = 41,
            })],
        };

        var restored = engine.RestoreElections(legacy);
        Assert.Equal(new DateOnly(2005, 9, 12), Country(restored, "NOR").NextElection);
        Assert.Equal(new DateOnly(2002, 6, 15), Country(restored, "CZE").NextElection);
        Assert.All(restored.Countries, country =>
        {
            Assert.Equal(41, country.GovernmentSupport);
            Assert.Equal(1, country.GovernmentTerm);
        });
        Assert.Equal(legacy.Revision, restored.Revision);
        Assert.Empty(restored.Events);
    }

    private static CountryState Country(WorldState state, string id) => state.Countries.Single(country => country.Id == id);

    private static Scenario Scenario() =>
        ScenarioLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "scenarios", "00-world.json"));

    private static WorldState AdvanceTo(WorldEngine engine, WorldState state, DateOnly date)
    {
        while (state.Date < date) state = engine.Advance(state, true);
        return state;
    }
}
