using Microsoft.Data.Sqlite;
using WorldSim.Application;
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
            ("JPN", new DateOnly(2000, 6, 25)), ("MEX", new DateOnly(2000, 7, 2)), ("USA", new DateOnly(2000, 11, 7)),
            ("GBR", new DateOnly(2001, 6, 7)), ("NOR", new DateOnly(2001, 9, 10)), ("CZE", new DateOnly(2002, 6, 15)),
            ("SWE", new DateOnly(2002, 9, 15)), ("DEU", new DateOnly(2002, 9, 22)),
        }, elections.Select(item => (item.CountryId, item.Date)));
        Assert.Equal(new DateOnly(2005, 9, 12), Country(state, "NOR").NextElection);
        Assert.Equal(new DateOnly(2006, 5, 4), Country(state, "GBR").NextElection);
        Assert.Equal(new DateOnly(2006, 9, 17), Country(state, "SWE").NextElection);
    }

    [Theory]
    [InlineData("MEX", "Ernesto Zedillo", "2000-07-02", "2000-12-01", "2003-07-06", "2006-07-02")]
    [InlineData("USA", "Bill Clinton", "2000-11-07", "2001-01-20", "2002-11-05", "2004-11-02")]
    [InlineData("BRA", "Fernando Henrique Cardoso", "2002-10-06", "2003-01-01", "2006-10-01", "2006-10-01")]
    public void PresidentialElectionsRespectTermLimitsAndSeparatePollingFromInauguration(string id, string incumbent,
        string poll, string inauguration, string nextLegislativePoll, string nextPresidentialPoll)
    {
        var scenario = Scenario();
        var engine = new WorldEngine(scenario);
        var pollDate = DateOnly.ParseExact(poll, "yyyy-MM-dd");
        var inaugurationDate = DateOnly.ParseExact(inauguration, "yyyy-MM-dd");
        var opening = engine.Create();
        var beforePoll = opening with
        {
            Date = pollDate.AddDays(-1),
            Countries = [.. opening.Countries.Select(country => country.Id == id ? country with { GovernmentSupport = 100 } : country)],
        };

        Assert.Equal(incumbent, Country(beforePoll, id).ExecutiveCycle!.Officeholder.Name);
        var onPoll = engine.Advance(beforePoll, true);
        var elected = Country(onPoll, id);
        Assert.Equal(1, elected.GovernmentTerm);
        Assert.Equal(100, elected.GovernmentSupport);
        Assert.Equal(DateOnly.ParseExact(nextLegislativePoll, "yyyy-MM-dd"), elected.NextElection);
        Assert.Equal(DateOnly.ParseExact(nextPresidentialPoll, "yyyy-MM-dd"), elected.ExecutiveCycle!.NextElection);
        Assert.Equal(incumbent, elected.ExecutiveCycle.Officeholder.Name);
        Assert.Equal(new ExecutiveTransition(inaugurationDate, false), elected.ExecutiveCycle.PendingTransition);
        Assert.Single(onPoll.Events, item => item.CountryId == id && item.Type == "general_election");
        var election = Assert.Single(onPoll.Events, item => item.CountryId == id && item.Type == "executive_election");
        Assert.Equal(pollDate, election.Date);

        var onInauguration = engine.Advance(onPoll with { Date = inaugurationDate.AddDays(-1) }, true);
        var executive = Country(onInauguration, id).ExecutiveCycle!;
        Assert.Equal(new ExecutiveOfficeholder(null, inaugurationDate, 1), executive.Officeholder);
        Assert.Null(executive.PendingTransition);
        var handover = Assert.Single(onInauguration.Events, item => item.CountryId == id && item.Type == "executive_inauguration");
        Assert.Equal(inaugurationDate, handover.Date);
        Assert.Equal(election.Id, handover.CauseId);
    }

    [Fact]
    public void RestoredUsCalendarUsesTuesdayAfterTheFirstMondayAndRetainsEligibleIncumbent()
    {
        var engine = new WorldEngine(Scenario());
        var opening = engine.Create();
        var legacy = opening with
        {
            Date = new(2016, 11, 1),
            Countries = [.. opening.Countries.Select(country => country.Id == "USA"
                ? country with { ExecutiveCycle = null, ElectionCycle = null, GovernmentSupport = 100 }
                : country)],
        };
        var restored = engine.RestoreElections(legacy);
        var usa = Country(restored, "USA");
        Assert.Equal(new DateOnly(2016, 11, 8), usa.NextElection);
        Assert.Equal(new DateOnly(2016, 11, 8), usa.ExecutiveCycle!.NextElection);
        Assert.Equal(new ExecutiveOfficeholder(null, new(2013, 1, 20), 2), usa.ExecutiveCycle.Officeholder);
        Assert.Empty(restored.Events);

        var inSecondTerm = engine.RestoreElections(legacy with { Date = new(2004, 11, 3) });
        var reelected = Country(inSecondTerm, "USA").ExecutiveCycle!;
        Assert.Equal(new ExecutiveOfficeholder(null, new(2001, 1, 20), 1), reelected.Officeholder);
        Assert.Equal(new ExecutiveTransition(new(2005, 1, 20), true), reelected.PendingTransition);
        Assert.Same(inSecondTerm, engine.RestoreElections(inSecondTerm));
    }

    [Theory]
    [InlineData(49, false)]
    [InlineData(50, true)]
    public void ParliamentaryElectionChangesTheCabinetWhenTheIncumbentLoses(double support, bool retained)
    {
        var engine = new WorldEngine(Scenario());
        var opening = engine.Create();
        var poll = Country(opening, "GBR").NextElection;
        var before = opening with
        {
            Date = poll.AddDays(-1),
            Countries = [.. opening.Countries.Select(country => country.Id == "GBR" ? country with { GovernmentSupport = support } : country)],
        };

        var after = engine.Advance(before, true);
        var previous = Country(before, "GBR").ParliamentaryOffices!;
        var offices = Country(after, "GBR").ParliamentaryOffices!;
        Assert.Equal("Tony Blair", previous.HeadOfGovernment.Name);
        Assert.Equal(retained ? previous.HeadOfGovernment : new ParliamentaryOfficeholder(null, poll), offices.HeadOfGovernment);
        Assert.Equal(previous.HeadOfState, offices.HeadOfState);
        Assert.Contains(after.Events, item => item.CountryId == "GBR" && item.Type == "general_election");
    }

    [Theory]
    [InlineData("CZE", "Václav Havel", "2003-02-02")]
    [InlineData("DEU", "Johannes Rau", "2004-07-01")]
    public void HeadOfStateTermRenewsOnItsOwnCalendar(string id, string incumbent, string nextTerm)
    {
        var engine = new WorldEngine(Scenario());
        var date = DateOnly.ParseExact(nextTerm, "yyyy-MM-dd");
        var opening = engine.Create();
        var before = engine.RestoreElections(opening with
        {
            Date = date.AddDays(-1),
            Countries = [.. opening.Countries.Select(country => country.Id == id ? country with { ElectionCycle = null } : country)],
        });
        var previous = Country(before, id);
        Assert.Equal(incumbent, previous.ParliamentaryOffices!.HeadOfState.Name);

        var after = engine.Advance(before, true);
        var selected = Country(after, id);
        Assert.Equal(new ParliamentaryOfficeholder(null, date), selected.ParliamentaryOffices!.HeadOfState);
        Assert.Equal(previous.ParliamentaryOffices.HeadOfGovernment, selected.ParliamentaryOffices.HeadOfGovernment);
        Assert.Equal(previous.NextElection, selected.NextElection);
        Assert.Equal(previous.GovernmentTerm, selected.GovernmentTerm);
        Assert.Single(after.Events, item => item.CountryId == id && item.Type == "head_of_state_term_started");
    }

    [Fact]
    public void LegacyRunAndArchiveRestoreTheRecordedCabinetDecision()
    {
        var scenario = Scenario();
        var engine = new WorldEngine(scenario);
        var opening = engine.Create();
        var poll = Country(opening, "CZE").NextElection;
        var elected = engine.Advance(opening with
        {
            Date = poll.AddDays(-1),
            Countries = [.. opening.Countries.Select(country => country.Id == "CZE" ? country with { GovernmentSupport = 40 } : country)],
        }, true);
        var dispatch = Assert.Single(elected.Events, item => item.CountryId == "CZE" && item.Type == "general_election");

        var saved = elected with
        {
            Date = new(2003, 1, 1),
            Countries = [.. elected.Countries.Select(country => country with { GovernmentSupport = 80, ParliamentaryOffices = null })],
            Events = [],
        };
        var run = new RunState(Guid.NewGuid(), Guid.NewGuid(), scenario.Id, true, saved, 1, true, 0, scenario.SaveGeneration);
        var directory = Directory.CreateTempSubdirectory("worldsim-cabinet-");
        try
        {
            using var store = new SqliteRunStore(Path.Combine(directory.FullName, "worlds.db"));
            store.Commit(run, [run with { World = Legacy(opening) }, run], [dispatch]);
            var restored = new WorldRunner(scenario, store, TimeProvider.System);

            Assert.Equal(run.BranchId, restored.Current.BranchId);
            var active = Country(restored.Current.World, "CZE");
            Assert.Equal(new ParliamentaryOfficeholder(null, poll), active.ParliamentaryOffices!.HeadOfGovernment);
            Assert.Equal("Václav Havel", active.ParliamentaryOffices.HeadOfState.Name);
            Assert.Equal(80, active.GovernmentSupport);
            Assert.Equal(Country(saved, "CZE").GovernmentTerm, active.GovernmentTerm);
            Assert.Equal(active, Country(restored.Checkpoint(saved.Date)!.World, "CZE"));
            Assert.Equal("Miloš Zeman", Country(restored.Checkpoint(opening.Date)!.World, "CZE").ParliamentaryOffices!.HeadOfGovernment.Name);
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            directory.Delete(recursive: true);
        }

        static WorldState Legacy(WorldState world) => world with
        {
            Countries = [.. world.Countries.Select(country => country with { ParliamentaryOffices = null })],
        };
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
