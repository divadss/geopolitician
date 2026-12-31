using System.Text.Json;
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

        var observed = new HashSet<string>(["JPN", "MEX", "USA", "GBR", "NOR", "CZE", "SWE", "DEU"], StringComparer.Ordinal);
        List<WorldEvent> elections = [];
        while (state.Date < new DateOnly(2002, 9, 22))
        {
            state = engine.Advance(state, true);
            elections.AddRange(state.Events.Where(item => item.Type == "general_election" && observed.Contains(item.CountryId)));
        }
        Assert.Equal(new[]
        {
            ("JPN", new DateOnly(2000, 6, 25)), ("MEX", new DateOnly(2000, 7, 2)), ("USA", new DateOnly(2000, 11, 7)),
            ("GBR", new DateOnly(2001, 6, 7)), ("NOR", new DateOnly(2001, 9, 10)), ("CZE", new DateOnly(2002, 6, 15)),
            ("SWE", new DateOnly(2002, 9, 15)), ("DEU", new DateOnly(2002, 9, 22)),
        }, elections.Select(item => (item.CountryId, item.Date)));
        Assert.Equal(new DateOnly(2005, 9, 12), Country(state, "NOR").NextElection);
        Assert.Equal(new DateOnly(2005, 5, 5), Country(state, "GBR").NextElection);
        Assert.Equal(new DateOnly(2006, 9, 17), Country(state, "SWE").NextElection);
    }

    [Theory]
    [InlineData(2004, true)]
    [InlineData(2005, false)]
    public void RestoringTheBritishCalendarUpdatesOnlyFuturePolls(int year, bool recorded)
    {
        var scenario = Scenario();
        var law = scenario.Countries.Single(country => country.Id == "GBR").ElectionLaw!;
        var engine = new WorldEngine(scenario);
        var opening = engine.Create();
        var legacy = opening with
        {
            Date = new(year, 6, 1),
            Countries = [.. opening.Countries.Select(country => country.Id == "GBR" ? country with
            {
                ElectionCycle = new(law.FirstElection, 5),
                NextElection = new(2006, 5, 4),
            } : country)],
        };
        var restored = engine.RestoreElections(legacy);
        var britain = Country(restored, "GBR");
        Assert.Equal(recorded ? new DateOnly(2005, 5, 5) : new DateOnly(2006, 5, 4), britain.NextElection);
        Assert.Equal(recorded, law.IsObservedPoll(britain.ElectionCycle!.LastElection, britain.NextElection));
        Assert.Equal(Country(legacy, "GBR").GovernmentTerm, britain.GovernmentTerm);
        Assert.Empty(restored.Events);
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
        Assert.Equal(new ExecutiveTransition(inaugurationDate, false,
            TermYears: scenario.Countries.Single(country => country.Id == id).ExecutiveElectionLaw!.TermYears), elected.ExecutiveCycle.PendingTransition);
        Assert.Single(onPoll.Events, item => item.CountryId == id && item.Type == "general_election");
        var election = Assert.Single(onPoll.Events, item => item.CountryId == id && item.Type == "executive_election");
        Assert.Equal(pollDate, election.Date);

        var onInauguration = engine.Advance(onPoll with { Date = inaugurationDate.AddDays(-1) }, true);
        var executive = Country(onInauguration, id).ExecutiveCycle!;
        var office = scenario.Countries.Single(country => country.Id == id).ExecutiveElectionLaw!.Office;
        Assert.Equal(new ExecutiveOfficeholder(LeadershipProfile.OfficeKey(inaugurationDate, office), inaugurationDate, 1), executive.Officeholder);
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
        var electedIn2009 = LeadershipProfile.OfficeKey(new(2009, 1, 20), "President");
        Assert.Equal(new ExecutiveOfficeholder(electedIn2009, new(2013, 1, 20), 2), usa.ExecutiveCycle.Officeholder);
        Assert.Empty(restored.Events);

        var inSecondTerm = engine.RestoreElections(legacy with { Date = new(2004, 11, 3) });
        var reelected = Country(inSecondTerm, "USA").ExecutiveCycle!;
        var electedIn2001 = LeadershipProfile.OfficeKey(new(2001, 1, 20), "President");
        Assert.Equal(new ExecutiveOfficeholder(electedIn2001, new(2001, 1, 20), 1), reelected.Officeholder);
        Assert.Equal(new ExecutiveTransition(new(2005, 1, 20), true, TermYears: 4), reelected.PendingTransition);
        Assert.Same(inSecondTerm, engine.RestoreElections(inSecondTerm));
    }

    [Theory]
    [InlineData("FRA", "2000-10-03", "2002-04-21", "2002-05-17", "2007-04-22", 7)]
    [InlineData("ROU", "2003-10-29", "2004-11-28", "2004-12-20", "2009-11-22", 4)]
    public void TermReformTakesEffectAtTheNextInauguration(string id, string effective, string poll, string inauguration,
        string nextPoll, int previousYears)
    {
        var scenario = Scenario();
        var law = scenario.Countries.Single(country => country.Id == id).ExecutiveElectionLaw!;
        var engine = new WorldEngine(scenario);
        var effectiveDate = DateOnly.ParseExact(effective, "yyyy-MM-dd");
        var pollDate = DateOnly.ParseExact(poll, "yyyy-MM-dd");
        var inaugurationDate = DateOnly.ParseExact(inauguration, "yyyy-MM-dd");
        var before = RestorePresidency(engine, id, effectiveDate.AddDays(-1));
        var after = engine.Advance(before, true);
        Assert.Equal(previousYears, law.RulesFor(before.Date, pollDate).TermYears);
        Assert.Equal(5, law.RulesFor(after.Date, pollDate).TermYears);
        Assert.Single(after.Events, item => item.CountryId == id && item.Type == "executive_election_law_changed");
        Assert.Same(Country(before, id).ExecutiveCycle, Country(after, id).ExecutiveCycle);
        Assert.Equal(pollDate, Country(after, id).ExecutiveCycle!.NextElection);

        var polled = engine.Advance(after with { Date = pollDate.AddDays(-1) }, true);
        var waiting = Country(polled, id).ExecutiveCycle!;
        Assert.Equal(previousYears, waiting.CurrentTermYears);
        Assert.Equal(5, waiting.PendingTransition!.TermYears);
        Assert.Equal(inaugurationDate, waiting.PendingTransition.Inauguration);
        Assert.Equal(DateOnly.ParseExact(nextPoll, "yyyy-MM-dd"), waiting.NextElection);
        var inaugurated = engine.Advance(polled with { Date = inaugurationDate.AddDays(-1) }, true);
        Assert.Equal(5, Country(inaugurated, id).ExecutiveCycle!.CurrentTermYears);
        Assert.Single(inaugurated.Events, item => item.CountryId == id && item.Type == "executive_inauguration");
    }

    [Fact]
    public void FranceAppliesConsecutiveTermLimitOnlyOnceEnacted()
    {
        var scenario = Scenario();
        var law = scenario.Countries.Single(country => country.Id == "FRA").ExecutiveElectionLaw!;
        var cycle = Country(new WorldEngine(scenario).Create(), "FRA").ExecutiveCycle!;
        cycle = cycle with { Officeholder = cycle.Officeholder with { ConsecutiveTerms = 2 } };
        Assert.True(law.RulesFor(new(2008, 7, 24), new(2012, 4, 22)).CanStand(cycle, cycle.Officeholder.Name));
        Assert.False(law.RulesFor(new(2008, 7, 25), new(2012, 4, 22)).CanStand(cycle, cycle.Officeholder.Name));
        Assert.True(law.RulesFor(new(2008, 7, 25), new(2012, 4, 22)).CanStand(cycle, "A former president"));
    }

    [Theory]
    [InlineData("2022-10-02", "2023-01-01")]
    [InlineData("2026-10-04", "2027-01-05")]
    public void BrazilPreservesTheCertifiedResultAndAppliesTheDelayedInaugurationRule(string poll, string inauguration)
    {
        var engine = new WorldEngine(Scenario(includeCandidates: true));
        var pollDate = DateOnly.ParseExact(poll, "yyyy-MM-dd");
        var inaugurationDate = DateOnly.ParseExact(inauguration, "yyyy-MM-dd");
        var elected = engine.Advance(RestorePresidency(engine, "BRA", pollDate.AddDays(-1)), true);
        var cycle = Country(elected, "BRA").ExecutiveCycle!;
        Assert.NotNull(cycle.Runoff);
        Assert.Null(cycle.PendingTransition);
        Assert.Equal(pollDate, cycle.Runoff.FirstRound);
        var runoffDate = new DateOnly(pollDate.Year, 10, pollDate.Year == 2022 ? 30 : 25);
        Assert.Equal(runoffDate, cycle.NextElection);
        elected = engine.Advance(elected with { Date = runoffDate.AddDays(-1) }, true);
        cycle = Country(elected, "BRA").ExecutiveCycle!;
        Assert.Null(cycle.Runoff);
        Assert.Equal(runoffDate, cycle.LastElection);
        var transition = cycle.PendingTransition!;
        Assert.Equal(inaugurationDate, transition.Inauguration);
        Assert.NotNull(transition.Winner?.Name);

        var saved = JsonSerializer.Deserialize<ExecutiveCycle>(JsonSerializer.Serialize(cycle));
        var before = elected with
        {
            Date = inaugurationDate.AddDays(-1),
            Countries = [.. elected.Countries.Select(country => country.Id == "BRA"
                ? country with { ExecutiveCycle = saved, GovernmentSupport = 0 } : country)],
        };
        var handover = engine.Advance(engine.RestoreElections(before), true);
        Assert.Equal(transition.Winner!.Name, Country(handover, "BRA").ExecutiveCycle!.Officeholder.Name);
        Assert.Equal(transition.Winner,
            Assert.Single(handover.Events, item => item.CountryId == "BRA" && item.Type == "executive_inauguration").ElectionWinner);
    }

    [Fact]
    public void LegacyFrenchCalendarKeepsItsOfficeholderAndUpdatesTheFuturePoll()
    {
        var engine = new WorldEngine(Scenario());
        var opening = engine.Create();
        var officeholder = new ExecutiveOfficeholder("Simulated President", new(2002, 5, 17), 1);
        var legacy = opening with
        {
            Date = new(2003, 10, 15),
            Countries = [.. opening.Countries.Select(country => country.Id == "FRA"
                ? country with { ExecutiveCycle = new(officeholder, new(2002, 4, 21), new(2009, 4, 21)) } : country)],
        };

        var restored = engine.RestoreElections(legacy);
        var presidency = Country(restored, "FRA").ExecutiveCycle!;
        Assert.Same(officeholder, presidency.Officeholder);
        Assert.Equal(new DateOnly(2002, 4, 21), presidency.LastElection);
        Assert.Equal(new DateOnly(2007, 4, 22), presidency.NextElection);
        Assert.Equal(5, presidency.CurrentTermYears);
        Assert.Equal(legacy.Revision, restored.Revision);
        Assert.Empty(restored.Events);
        Assert.Same(restored, engine.RestoreElections(restored));
    }

    [Fact]
    public void AReformOfTheSittingTermCanTriggerAnImmediatePoll()
    {
        var scenario = Scenario();
        var france = scenario.Countries.Single(country => country.Id == "FRA");
        var effective = new DateOnly(2000, 10, 3);
        var amended = france.ExecutiveElectionLaw! with
        {
            Amendments = [new(effective, "https://example.com", "The current term ends early.", 4, AppliesToSittingTerm: true)],
        };
        var engine = new WorldEngine(scenario with
        {
            Countries = [.. scenario.Countries.Select(country => country == france
                ? country with { ExecutiveElectionLaw = amended } : country)],
        });
        var before = engine.Create() with { Date = effective.AddDays(-1) };
        var after = engine.Advance(before, true);
        var reform = Assert.Single(after.Events, item => item.CountryId == france.Id && item.Type == "executive_election_law_changed");
        var election = Assert.Single(after.Events, item => item.CountryId == france.Id && item.Type == "executive_election");
        Assert.Equal(reform.Id, election.CauseId);
        var cycle = Country(after, france.Id).ExecutiveCycle!;
        Assert.Equal(4, cycle.CurrentTermYears);
        Assert.Equal(new DateOnly(2001, 5, 17), cycle.PendingTransition!.Inauguration);
        Assert.Equal(new DateOnly(2004, 4, 25), cycle.NextElection);
    }

    private static WorldState RestorePresidency(WorldEngine engine, string id, DateOnly date)
    {
        var opening = engine.Create();
        return engine.RestoreElections(opening with
        {
            Date = date,
            Countries = [.. opening.Countries.Select(country => country.Id == id ? country with { ExecutiveCycle = null } : country)],
        });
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
        var incoming = new ParliamentaryOfficeholder(LeadershipProfile.OfficeKey(poll, "Prime Minister"), poll);
        Assert.Equal(retained ? previous.HeadOfGovernment : incoming, offices.HeadOfGovernment);
        Assert.Equal(previous.HeadOfState, offices.HeadOfState);
        Assert.Contains(after.Events, item => item.CountryId == "GBR" && item.Type == "general_election");
    }

    [Theory]
    [InlineData("CZE", "Václav Havel", "2003-02-02")]
    [InlineData("DEU", "Johannes Rau", "2004-07-01")]
    public void HeadOfStateTermRenewsOnItsOwnCalendar(string id, string incumbent, string nextTerm)
    {
        var scenario = Scenario();
        var engine = new WorldEngine(scenario);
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
        var title = scenario.Countries.Single(country => country.Id == id).ParliamentaryProfile!.HeadOfState.Title;
        Assert.Equal(new ParliamentaryOfficeholder(LeadershipProfile.OfficeKey(date, title), date), selected.ParliamentaryOffices!.HeadOfState);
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
            var incoming = new ParliamentaryOfficeholder(LeadershipProfile.OfficeKey(poll, "Prime Minister"), poll);
            Assert.Equal(incoming, Country(elected, "CZE").ParliamentaryOffices!.HeadOfGovernment);
            Assert.Equal(incoming, active.ParliamentaryOffices!.HeadOfGovernment);
            Assert.Equal("Václav Havel", active.ParliamentaryOffices.HeadOfState.Name);
            Assert.Equal(80, active.GovernmentSupport);
            Assert.Equal(Country(saved, "CZE").GovernmentTerm, active.GovernmentTerm);
            var checkpoint = Country(restored.Checkpoint(saved.Date)!.World, "CZE");
            // ImmutableArray record equality compares storage, which differs
            // between independent reads. Compare every ledger field by value.
            Assert.Equivalent(active.PublicAccounts, checkpoint.PublicAccounts, strict: true);
            // Affiliation indices and yearly snapshots are both order-sensitive.
            Assert.Equal(JsonSerializer.Serialize(active.Faith), JsonSerializer.Serialize(checkpoint.Faith));
            Assert.Equal(JsonSerializer.Serialize(active.Communities), JsonSerializer.Serialize(checkpoint.Communities));
            Assert.Equal(active, checkpoint with { PublicAccounts = active.PublicAccounts, Faith = active.Faith, Communities = active.Communities });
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

    [Fact]
    public void EveryElectoralRegimeHasAnElectionCalendarAndEquivalentRulesAreShared()
    {
        var scenario = Scenario(includeCandidates: true);
        Assert.All(scenario.Countries.Where(country => country.Regime is "Liberal democracy" or "Electoral democracy" or "Electoral autocracy"),
            country => Assert.NotNull(country.ElectionLaw));
        Assert.Equal(169, scenario.Countries.Count(country => country.ElectionLaw is not null));
        foreach (var id in new[] { "FSM", "TON", "MCO", "JOR", "MAR", "SLE" })
            Assert.False(scenario.Countries.Single(country => country.Id == id).ElectionLaw!.FormsGovernment);
        var fiji = scenario.Countries.Single(country => country.Id == "FJI");
        Assert.True(fiji.ElectionLaw!.FormsGovernment);
        Assert.Equal(new DateOnly(1999, 5, 8), fiji.ElectionLaw.PreviousElection);
        Assert.Equal(new DateOnly(2001, 8, 25), fiji.ElectionLaw.FirstElection);
        Assert.Equal(25, scenario.Countries.Count(country => country.ExecutiveElectionLaw is { Estimated: false }));
        Assert.Contains(scenario.Countries, country => country.ExecutiveElectionLaw is { Estimated: true });
        var canada = scenario.Countries.Single(country => country.Id == "CAN").ElectionLaw!;
        var india = scenario.Countries.Single(country => country.Id == "IND").ElectionLaw!;
        Assert.Same(canada.SharedSchedule, india.SharedSchedule);
        Assert.Equal(new DateOnly(2000, 11, 27), canada.FirstElection);
        Assert.Equal(new DateOnly(2004, 4, 20), india.FirstElection);
        Assert.Null(scenario.Countries.Single(country => country.Id == "PRK").ElectionLaw);
        Assert.DoesNotContain(scenario.Countries, country => country.Id == "SDS");
    }

    [Fact]
    public void PalauVotesSeparatelyForPresidentAndHouseAndRespectsTheSecondTermLimit()
    {
        var scenario = WorldTestData.Opening;
        var definitions = scenario.Countries.ToDictionary(c => c.Id);
        foreach (var id in "ATG BHS LCA VCT KNA NRU KIR TUV".Split(' '))
        {
            var law = definitions[id].ElectionLaw!;
            Assert.True(law.TermIsMaximum);
            Assert.False(law.SharedSchedule!.TermIsEstimated);
            Assert.Equal(id == "NRU" ? 3 : id is "TUV" or "KIR" ? 4 : 5, law.TermYears);
        }
        Assert.False(definitions["MHL"].ElectionLaw!.SharedSchedule!.TermIsEstimated);
        Assert.False(definitions["PLW"].ElectionLaw!.FormsGovernment);
        var engine = new WorldEngine(scenario);
        var opening = engine.Create();
        var january = AdvanceTo(engine, opening, new(2000, 2, 1));
        var incumbent = Country(january, "PLW").ExecutiveCycle!;
        Assert.Equal("Kuniwo Nakamura", incumbent.Officeholder.Name);
        Assert.Equal(2, incumbent.Officeholder.ConsecutiveTerms);
        Assert.Null(incumbent.PendingTransition);
        var poll = new DateOnly(2000, 11, 7);
        var voted = engine.Advance(january with { Date = poll.AddDays(-1) }, true);
        var cycle = Country(voted, "PLW").ExecutiveCycle!;
        Assert.Equal(poll, cycle.LastElection);
        Assert.Equal(incumbent.Officeholder, cycle.Officeholder);
        Assert.False(cycle.PendingTransition!.IncumbentReelected);
        Assert.Equal(new DateOnly(2001, 1, 19), cycle.PendingTransition.Inauguration);
        Assert.Equal(new DateOnly(2004, 11, 2), cycle.NextElection);
        Assert.Equal(cycle.NextElection, Country(voted, "PLW").NextElection);
        var installed = engine.Advance(voted with { Date = new(2001, 1, 18) }, true);
        var successor = Country(installed, "PLW").ExecutiveCycle!;
        Assert.Null(successor.PendingTransition);
        Assert.NotEqual(incumbent.Officeholder.Name, successor.Officeholder.Name);
        Assert.Equal(1, successor.Officeholder.ConsecutiveTerms);
    }

    [Fact]
    public void AnActingOfficeholderDoesNotTransferApprovalToAnotherNomineeOnTheTicket()
    {
        var date = new DateOnly(2000, 3, 1);
        var holder = new ExecutiveOfficeholder("Interim", date.AddDays(-20), 0, "A", Acting: true);
        var cycle = new ExecutiveCycle(holder, date.AddYears(-4), date);
        ElectionCandidate[] slate = [new("Nominee", "A", "A", 40), new("Rival", "B", "B", 50)];
        var caretaker = PresidentialBallots.Rank(slate, cycle, 100);
        Assert.Equal("B", caretaker[0].Candidate.PartyId);
        Assert.Equal(40, caretaker[1].Votes);
        var elected = cycle with { Officeholder = holder with { Acting = false, ConsecutiveTerms = 1 } };
        Assert.Equal("A", PresidentialBallots.Rank(slate, elected, 100)[0].Candidate.PartyId);
    }

    [Fact]
    public void DemocracyWithoutAnObservedScheduleUsesTheSharedFourYearFallback()
    {
        var catalogPath = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(ScenarioPath())!, "..", "catalogs", "competitive-calendars.json"));
        var directory = Directory.CreateTempSubdirectory("worldsim-fallback-");
        try
        {
            var scenarios = directory.CreateSubdirectory("scenarios");
            var catalogs = directory.CreateSubdirectory("catalogs");
            var scenarioFile = Path.Combine(scenarios.FullName, "world.json");
            File.Copy(ScenarioPath(), scenarioFile);
            File.Copy(Path.Combine(Path.GetDirectoryName(catalogPath)!, "world-2000-profile.json"),
                Path.Combine(catalogs.FullName, "world-2000-profile.json"));
            using var source = File.OpenRead(catalogPath);
            var catalog = System.Text.Json.Nodes.JsonNode.Parse(source)!.AsObject();
            catalog["legislatures"]!.AsObject().Remove("BFA");
            catalog["legislatures"]!.AsObject().Remove("CAN");
            catalog.Remove("assembliesFile");
            catalog.Remove("presidentialTermsFile");
            catalog.Remove("baselinesFile");
            catalog.Remove("affiliationsFile");
            catalog.Remove("institutionEvidenceFile");
            catalog.Remove("constitutionsFile");
            catalog.Remove("authorityFile");
            File.WriteAllText(Path.Combine(catalogs.FullName, "competitive-calendars.json"), catalog.ToJsonString());
            // The stripped fixture needs the scheduled convenings for later
            // chambers. Only omit caucus bindings to the missing presidency data.
            var extra = catalog["additionalAssembliesFile"]!.GetValue<string>();
            using var input = File.OpenRead(Path.Combine(Path.GetDirectoryName(catalogPath)!, extra));
            var chambers = System.Text.Json.Nodes.JsonNode.Parse(input)!.AsObject();
            foreach (var (_, chamber) in chambers)
                chamber!["opening"]!.AsObject().Remove("executiveCaucus");
            File.WriteAllText(Path.Combine(catalogs.FullName, extra), chambers.ToJsonString());
            foreach (var file in new[] { "competitive-ballots.json", "leadership-2000.json",
                "security-2000.json", "armed-forces-1999.json", "equipment-2000.tsv", "formation-network-2000.json", "landing-coasts-2000.json",
                "vital-rates-2000.json", "regional-vital-rates-2000.json", "work-services-2000.json", "opening-relations-2000.json",
                "events.cs.json", "public-finance-2000.json", "opening-calibration-2000.json", "opening-economy-2000.json",
                "opening-economy-completion-2000.json", "regional-economy-2000.json" })
            {
                File.Copy(Path.Combine(Path.GetDirectoryName(catalogPath)!, file), Path.Combine(catalogs.FullName, file));
            }

            var scenario = ScenarioLoader.Load(scenarioFile);
            Assert.Null(scenario.Civil);
            Assert.NotNull(scenario.Countries.Single(c => c.Id == "BFA").Assembly);
            Assert.Null(scenario.Countries.Single(c => c.Id == "CAN").Assembly);
            var burkina = scenario.Countries.Single(country => country.Id == "BFA").ElectionLaw!;
            var canada = scenario.Countries.Single(country => country.Id == "CAN").ElectionLaw!;
            Assert.Same(burkina.SharedSchedule, canada.SharedSchedule);
            Assert.False(burkina.HasObservedFirstPoll);
            Assert.Equal(4, burkina.TermYears);
            Assert.Null(burkina.LawSource);
            var engine = new WorldEngine(scenario);
            var opening = engine.Create();
            var poll = Country(opening, "BFA").NextElection;
            var state = engine.Advance(opening with { Date = poll.AddDays(-1) }, true);
            Assert.Equal(poll.AddYears(4), Country(state, "BFA").NextElection);
            Assert.Contains(state.Events, item => item.CountryId == "BFA" && item.Type == "general_election");
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Theory]
    [InlineData(60, "Al Gore", "Democratic Party")]
    [InlineData(40, "George W. Bush", "Republican Party")]
    public void PresidentialWinnerComesFromTheWinningPartyAndSurvivesAStoredHandover(double support, string name, string party)
    {
        var engine = new WorldEngine(Scenario(includeCandidates: true));
        var opening = engine.Create();
        var poll = new DateOnly(2000, 11, 7);
        var before = opening with
        {
            Date = poll.AddDays(-1),
            Countries = [.. opening.Countries.Select(country => country.Id == "USA" ? country with { GovernmentSupport = support } : country)],
        };
        var voted = engine.Advance(before, true);
        var pending = Country(voted, "USA").ExecutiveCycle!;
        Assert.Equal("Bill Clinton", pending.Officeholder.Name);
        Assert.Equal(name, pending.PendingTransition!.Winner!.Name);
        Assert.Equal(party, pending.PendingTransition.Winner.Party);
        Assert.Contains(voted.Events, item => item.CountryId == "USA" && item.ElectionWinner?.Name == name);

        var stored = JsonSerializer.SerializeToUtf8Bytes(voted, ScenarioLoader.JsonOptions);
        var restored = JsonSerializer.Deserialize<WorldState>(stored, ScenarioLoader.JsonOptions)!;
        var inauguration = engine.Advance(restored with { Date = new(2001, 1, 19) }, true);
        Assert.Equal(name, Country(inauguration, "USA").ExecutiveCycle!.Officeholder.Name);
        Assert.Equal(party, Country(inauguration, "USA").ExecutiveCycle!.Officeholder.Party);
    }

    [Fact]
    public void AParliamentaryPartyCanKeepOfficeWithItsNewNominee()
    {
        var engine = new WorldEngine(Scenario(includeCandidates: true));
        var opening = engine.Create();
        var election = new DateOnly(2002, 6, 15);
        var before = opening with
        {
            Date = election.AddDays(-1),
            Countries = [.. opening.Countries.Select(country => country.Id == "CZE" ? country with { GovernmentSupport = 75 } : country)],
        };

        var state = engine.Advance(before, true);
        var czechia = Country(state, "CZE");
        Assert.Equal("Vladimír Špidla", czechia.ParliamentaryOffices!.HeadOfGovernment.Name);
        Assert.Equal("Václav Havel", czechia.ParliamentaryOffices.HeadOfState.Name);
        Assert.Equal("CZ2", czechia.LegislativeWinner!.PartyId);
        Assert.Contains(state.Events, item => item.CountryId == "CZE" && item.ElectionWinner == czechia.LegislativeWinner);
    }

    [Fact]
    public void AFormerPresidentAtTheLifetimeLimitCannotWinAgain()
    {
        var engine = new WorldEngine(Scenario(includeCandidates: true));
        var opening = engine.Create();
        var usa = Country(opening, "USA");
        var poll = new DateOnly(2024, 11, 5);
        var presidency = usa.ExecutiveCycle! with
        {
            NextElection = poll,
            Officeholder = new("Joe Biden", new(2021, 1, 20), 1, "US1", "Democratic Party"),
            EarlierTerms = new Dictionary<string, int>(StringComparer.Ordinal) { ["Donald Trump"] = 2 },
        };
        var state = opening with
        {
            Date = poll.AddDays(-1),
            Countries = [.. opening.Countries.Select(country => country.Id == "USA"
                ? country with { ExecutiveCycle = presidency, GovernmentSupport = 0 } : country)],
        };
        var after = engine.Advance(state, true);
        Assert.NotEqual("Donald Trump", Country(after, "USA").ExecutiveCycle!.PendingTransition!.Winner?.Name);
    }

    [Fact]
    public void LaterCandidaciesStayOutOfEarlierBallotsAndSupplementReaches2026()
    {
        var scenario = Scenario(includeCandidates: true);
        var brazil = scenario.Countries.Single(country => country.Id == "BRA").CompetitiveElections!.Presidency!;
        Assert.DoesNotContain(brazil.Candidates(2002), candidate => candidate.Name == "Flávio Bolsonaro");
        Assert.Contains(brazil.Candidates(2026), candidate => candidate.Name == "Flávio Bolsonaro" && candidate.Party == "Liberal Party");
        Assert.Empty(brazil.Candidates(2025));
        var romania = scenario.Countries.Single(country => country.Id == "ROU").CompetitiveElections!.Presidency!;
        Assert.Contains(romania.Candidates(2000), candidate => candidate.Name == "Ion Iliescu");
        Assert.Contains(romania.Candidates(2025), candidate => candidate.Name == "Nicușor Dan");
        Assert.DoesNotContain(romania.Candidates(2024), candidate => candidate.Name == "Nicușor Dan");
        var czechia = scenario.Countries.Single(country => country.Id == "CZE").CompetitiveElections!.Legislature!;
        Assert.Contains(czechia.Candidates(2002), candidate => candidate.Name == "Václav Klaus" && candidate.PartyId == "CZ5");
        Assert.Contains(czechia.Candidates(2025), candidate => candidate.Name == "Petr Fiala" && candidate.Party == "SPOLU");
        Assert.Contains(czechia.Candidates(2026), candidate => candidate.Name == "Andrej Babiš" && candidate.Party == "ANO 2011");
        Assert.Empty(czechia.Candidates(2027));
    }

    [Fact]
    public void RussianExecutiveAndDumaCalendarsApplySeparateTermsAndPollingRules()
    {
        var scenario = Scenario(includeCandidates: true);
        var engine = new WorldEngine(scenario);
        var opening = Country(engine.Create(), "RUS");
        Assert.Equal("Vladimir Putin", opening.ExecutiveCycle!.Officeholder.Name);
        Assert.Equal(0, opening.ExecutiveCycle.Officeholder.ConsecutiveTerms);
        Assert.Equal(new DateOnly(2000, 3, 26), opening.ExecutiveCycle.NextElection);
        Assert.Equal(new DateOnly(2003, 12, 7), opening.NextElection);

        var legacy = engine.Create() with { Date = new(2015, 7, 13) };
        legacy = legacy with
        {
            Countries = [.. legacy.Countries.Select(country => country.Id == "RUS"
                ? country with { ElectionCycle = null, ExecutiveCycle = null } : country)],
        };
        var before = engine.RestoreElections(legacy);
        var russia = Country(before, "RUS");
        Assert.Equal(5, russia.ElectionCycle!.TermYears);
        Assert.Equal(new DateOnly(2016, 12, 4), russia.NextElection);
        Assert.Equal(6, russia.ExecutiveCycle!.CurrentTermYears);
        var updated = engine.Advance(before, true);
        Assert.Equal(new DateOnly(2016, 9, 18), Country(updated, "RUS").NextElection);
        Assert.Equal(russia.ExecutiveCycle, Country(updated, "RUS").ExecutiveCycle);
    }

    [Fact]
    public void LeadershipProfilesPreserveOpeningHoldersAndSaveSuccessorKeys()
    {
        var scenario = WorldTestData.Opening;
        Assert.All(scenario.Countries, country => Assert.NotNull(country.Leadership));
        var definition = scenario.Countries.Single(country => country.Id == "CZE");
        var engine = new WorldEngine(scenario with
        {
            Countries = [.. scenario.Countries.Select(country => country.Id is "CZE" or "NOR"
                ? country with { CompetitiveElections = null, Assembly = null } : country)],
        });
        var opening = engine.Create();
        var czechia = Country(opening, "CZE");
        var poll = czechia.NextElection;
        var before = opening with
        {
            Date = poll.AddDays(-1),
            Countries = [.. opening.Countries.Select(country => country.Id == "CZE"
                ? country with { GovernmentSupport = 10 } : country)],
        };
        var after = engine.Advance(before, true);
        var elected = Country(after, "CZE").ParliamentaryOffices!.HeadOfGovernment;
        Assert.NotNull(elected.Name);
        Assert.StartsWith("office/", elected.Name, StringComparison.Ordinal);
        Assert.DoesNotContain(elected.Name, definition.Leadership!.FictionalNames);
        Assert.NotEqual(czechia.ParliamentaryOffices!.HeadOfGovernment.Name, elected.Name);
        var restored = engine.RestoreElections(JsonSerializer.Deserialize<WorldState>(JsonSerializer.Serialize(after))!);
        Assert.Equal(elected, Country(restored, "CZE").ParliamentaryOffices!.HeadOfGovernment);

        var norway = Country(opening, "NOR");
        Assert.Equal("Kjell Magne Bondevik", norway.NationalOffice!.Name);
        var cabinetBefore = opening with
        {
            Date = norway.NextElection.AddDays(-1),
            Countries = [.. opening.Countries.Select(country => country.Id == "NOR"
                ? country with { GovernmentSupport = 10 } : country)],
        };
        var cabinetAfter = Country(engine.Advance(cabinetBefore, true), "NOR").NationalOffice!;
        Assert.NotNull(cabinetAfter.Name);
        Assert.NotEqual(norway.NationalOffice.Name, cabinetAfter.Name);
        Assert.StartsWith("office/", cabinetAfter.Name, StringComparison.Ordinal);
    }

    private static CountryState Country(WorldState state, string id) => state.Countries.Single(country => country.Id == id);

    private static string ScenarioPath() => Path.Combine(AppContext.BaseDirectory, "data", "scenarios", "00-world.json");

    private static Scenario Scenario(bool includeCandidates = false)
    {
        // Replay an isolated calendar with recorded ballots and amendments.
        var scenario = WorldTestData.Reference;
        return scenario with
        {
            Countries = [.. scenario.Countries.Select(country => includeCandidates ? country with { Assembly = null } :
                country with { CompetitiveElections = null, Leadership = null, Assembly = null })],
        };
    }

    private static WorldState AdvanceTo(WorldEngine engine, WorldState state, DateOnly date)
    {
        while (state.Date < date) state = engine.Advance(state, true);
        return state;
    }
}
