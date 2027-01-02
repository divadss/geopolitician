using System.Text.Json;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed class AssemblyCalendarTests
{
    [Theory]
    [InlineData("CZE", "CZ2", 74, 200)]
    [InlineData("DEU", "DE2", 298, 669)]
    [InlineData("SWE", "SE5", 131, 349)]
    [InlineData("GBR", "GB6", 418, 659)]
    [InlineData("BGD", "awami-league", 173, 330)]
    [InlineData("CHN", "communist-party-of-china", 2130, 2979)]
    [InlineData("DZA", "national-democratic-rally", 156, 380)]
    public void TheOpeningChamberUsesRecordedSeats(string country, string leadingParty, int count, int size)
    {
        var scenario = LoadScenario();
        var assembly = GetCountry(new WorldEngine(scenario).Create(), country).Assembly!;
        Assert.Equal(count, assembly.Seats[leadingParty]);
        Assert.Equal(size, assembly.Seats.Values.Sum());
        Assert.Null(assembly.Pending);
    }

    [Fact]
    public void TheWorldIncludesOpeningSeatsWhereAChamberExists()
    {
        var scenario = LoadScenario();
        var engine = new WorldEngine(scenario);
        var world = engine.Create();
        Assert.Equal(["AFG", "BRN", "CIV", "COD", "COM", "KOS", "MMR", "PAK", "SOM"],
            world.Countries.Where(country => country.Assembly is null).Select(country => country.Id).Order(StringComparer.Ordinal));
        Assert.All(scenario.Countries, country => Assert.NotNull(country.Assembly));

        var dissolved = GetCountry(world, "CIV");
        Assert.Equal(RegimeState.Junta, scenario.Countries.Single(c => c.Id == dissolved.Id).Authority!.Regime);
        Assert.Null(GetCountry(engine.RestoreElections(world), dissolved.Id).Assembly);
        var appointed = GetCountry(world, "SAU");
        Assert.Equal(DateOnly.MaxValue, appointed.NextElection);
        Assert.Equal(90, appointed.Assembly!.Seats.Values.Sum());
        var legacy = WithCountry(world, appointed with { Assembly = null }, world.Date);
        Assert.Equal(90, GetCountry(engine.RestoreElections(legacy), "SAU").Assembly!.Seats.Values.Sum());
    }

    [Theory]
    [InlineData("AFG", 2005, 12, 19, 249)]
    [InlineData("BRN", 2004, 9, 25, 21)]
    [InlineData("COD", 2000, 8, 21, 300)]
    [InlineData("COM", 2004, 6, 4, 33)]
    [InlineData("MMR", 2011, 1, 31, 440)]
    [InlineData("PAK", 2002, 11, 16, 342)]
    [InlineData("SOM", 2000, 8, 13, 245)]
    public void TheChamberConvenesOnItsRecordedDate(string id, int year, int month, int day, int seats)
    {
        var engine = new WorldEngine(WorldTestData.Reference);
        var date = new DateOnly(year, month, day);
        var previous = engine.Create() with { Date = date.AddDays(-1) };
        var country = GetCountry(previous, id);

        Assert.Null(GetCountry(engine.RestoreElections(previous), id).Assembly);
        var advanced = engine.Advance(previous, true);
        var assembly = GetCountry(advanced, id).Assembly!;
        Assert.Equal(seats, assembly.Seats.Values.Sum());
        Assert.Equal(country.NationalOffice, GetCountry(advanced, id).NationalOffice);
        var dispatch = Assert.Single(advanced.Events, item => item.CountryId == id && item.Type == "legislature_convened");
        Assert.Equal(date, dispatch.Date);
        Assert.DoesNotContain(engine.Advance(advanced, true).Events, item => item.Id == dispatch.Id);

        var legacy = WithCountry(advanced, country, date);
        var restored = GetCountry(engine.RestoreElections(legacy), id);
        Assert.Equal(assembly.Seats, restored.Assembly!.Seats);
    }

    [Fact]
    public void ComorosUsesTheReformedSeatDistributionAtTheNextElection()
    {
        var engine = new WorldEngine(WorldTestData.Reference);
        var world = engine.Create() with { Date = new DateOnly(2004, 6, 3) };
        var convened = engine.Advance(world, true);
        var comoros = GetCountry(convened, "COM") with { GovernmentSupport = 50 };
        Assert.Equal(new DateOnly(2009, 12, 6), comoros.NextElection);
        Assert.Equal(15, comoros.Assembly!.Seats["island"]);

        var election = WithCountry(convened, comoros, comoros.NextElection.AddDays(-1));
        var updated = GetCountry(engine.Advance(election, true), "COM");
        Assert.Equal(33, updated.Assembly!.Seats.Values.Sum());
        Assert.Equal(9, updated.Assembly.Seats["island"]);
        Assert.Equal(19, updated.Assembly.Seats["government"]);
        Assert.Null(updated.Assembly.Pending);
        Assert.Equal(new DateOnly(2014, 12, 6), updated.NextElection);
    }

    [Fact]
    public void BangladeshUsesItsRecordedPostElectionChamberAndCabinet()
    {
        var engine = new WorldEngine(WorldTestData.Reference);
        var world = engine.Create();
        var bangladesh = GetCountry(world, "BGD") with { GovernmentSupport = 50 };
        var elected = engine.Advance(WithCountry(world, bangladesh, bangladesh.NextElection.AddDays(-1)), true);
        var chamber = GetCountry(elected, "BGD").Assembly!;
        Assert.Equal(300, chamber.Seats.Values.Sum());
        Assert.Equal(193, chamber.Seats["bangladesh-nationalist-party"]);
        Assert.Equal(["awami-league"], chamber.Cabinet);
        var appointment = Assert.IsType<CabinetAppointment>(chamber.Pending);
        Assert.Equal(["bangladesh-nationalist-party", "jamaat-e-islami"], appointment.Parties);
        Assert.Equal(new DateOnly(2001, 10, 10), appointment.Date);
        var appointed = GetCountry(engine.Advance(elected with { Date = appointment.Date.AddDays(-1) }, true), "BGD");
        Assert.Equal(appointment.Parties, appointed.Assembly!.Cabinet);
    }

    [Fact]
    public void ElectionUpdatesSeatsThenAppointsTheSavedCoalition()
    {
        var engine = new WorldEngine(WorldTestData.Reference);
        var opening = engine.Create();
        var czechia = GetCountry(opening, "CZE");
        var poll = czechia.NextElection;
        var elected = engine.Advance(WithCountry(opening, czechia with { GovernmentSupport = 50 }, poll.AddDays(-1)), true);
        var electedCountry = GetCountry(elected, "CZE");
        var assembly = electedCountry.Assembly!;
        var appointment = assembly.Pending!;
        Assert.Equal(elected.Date, assembly.Election);
        Assert.Equal(czechia.Assembly!.Seats, assembly.PreviousSeats);
        Assert.Equal(200, assembly.Seats.Values.Sum());
        Assert.Equal(70, assembly.Seats["CZ2"]);
        Assert.Equal(31, assembly.Seats["CZ680"]);
        Assert.Equal(["CZ2"], assembly.Cabinet);
        Assert.Equal(["CZ2", "CZ680"], appointment.Parties);
        Assert.Equal("Vladimír Špidla", appointment.Nominee.Name);
        Assert.Equal(new DateOnly(2002, 7, 15), appointment.Date);
        Assert.Equal(czechia.ParliamentaryOffices, electedCountry.ParliamentaryOffices);
        Assert.Equal(czechia.GovernmentTerm, electedCountry.GovernmentTerm);

        var restoredCountry = JsonSerializer.Deserialize<CountryState>(JsonSerializer.Serialize(electedCountry))!;
        Assert.Equal(czechia.Assembly!.Seats.OrderBy(p => p.Key), restoredCountry.Assembly!.PreviousSeats!.OrderBy(p => p.Key));
        var restored = engine.RestoreElections(WithCountry(elected, restoredCountry, appointment.Date.AddDays(-1)));
        var appointed = engine.Advance(restored, true);
        var government = GetCountry(appointed, "CZE");
        Assert.Equal(appointment.Parties, government.Assembly!.Cabinet);
        Assert.Null(government.Assembly.Pending);
        Assert.Equal(new("Vladimír Špidla", appointment.Date), government.ParliamentaryOffices!.HeadOfGovernment);
        Assert.Equal(czechia.GovernmentTerm + 1, government.GovernmentTerm);
        var election = Assert.Single(elected.Events, item => item.CountryId == "CZE" && item.Type == "general_election");
        var formation = Assert.Single(appointed.Events, item => item.CountryId == "CZE" && item.Type == "cabinet_formed");
        Assert.Equal(election.Id, formation.CauseId);
    }

    [Fact]
    public void TheOpeningConfidenceAgreementRecoversInAnOlderSave()
    {
        var engine = new WorldEngine(LoadScenario());
        var opening = engine.Create();
        var newZealand = GetCountry(opening, "NZL");
        var chamber = newZealand.Assembly!;
        Assert.NotNull(chamber.Cabinet);
        Assert.NotNull(chamber.Confidence);
        Assert.Equal(["NZ3", "NZ600"], chamber.Cabinet);
        Assert.Equal(["NZ17"], chamber.Confidence.Parties);
        Assert.Equal(59, chamber.Cabinet.Sum(id => chamber.Seats[id]));
        Assert.Equal(66, chamber.Cabinet.Concat(chamber.Confidence.Parties).Sum(id => chamber.Seats[id]));

        var legacy = WithCountry(opening, newZealand with { Assembly = chamber with { Confidence = null } }, opening.Date);
        var restored = GetCountry(engine.RestoreElections(legacy), "NZL");
        Assert.Equal(chamber, restored.Assembly);
        Assert.Equal(newZealand.NationalOffice, restored.NationalOffice);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    public void ConfidenceSupportAccompaniesTheCabinetAndTakesEffectOnItsDate(int delay)
    {
        var engine = new WorldEngine(WorldTestData.Reference);
        var opening = engine.Create();
        var newZealand = GetCountry(opening, "NZL") with { GovernmentSupport = 50 };
        var elected = engine.Advance(WithCountry(opening, newZealand, newZealand.NextElection.AddDays(-1)), true);
        var electedCountry = GetCountry(elected, "NZL");
        var chamber = electedCountry.Assembly!;
        var appointment = Assert.IsType<CabinetAppointment>(chamber.Pending);
        Assert.Null(chamber.Confidence);
        Assert.Equal(["NZ3", "NZ30"], appointment.Parties);
        Assert.Equal(["NZ29"], appointment.Confidence!.Parties);
        Assert.Equal(new DateOnly(2002, 8, 15), appointment.Date);
        Assert.Equal(appointment.Date, appointment.Confidence.EffectiveOn);
        Assert.Equal(54, appointment.Parties.Sum(id => chamber.Seats[id]));
        Assert.Equal(62, appointment.Parties.Concat(appointment.Confidence.Parties).Sum(id => chamber.Seats[id]));

        var effective = appointment.Date.AddDays(delay);
        var delayed = appointment with { Confidence = appointment.Confidence with { EffectiveOn = effective } };
        var saved = electedCountry with { Assembly = chamber with { Pending = delayed } };
        var restored = JsonSerializer.Deserialize<CountryState>(JsonSerializer.Serialize(saved))!;
        var appointed = engine.Advance(WithCountry(elected, restored, appointment.Date.AddDays(-1)), true);
        var government = GetCountry(appointed, "NZL");
        Assert.Equal(appointment.Parties, government.Assembly!.Cabinet);
        Assert.Equal(effective, government.Assembly.Confidence!.EffectiveOn);

        var announced = appointed;
        if (delay > 0)
        {
            Assert.DoesNotContain(appointed.Events, item => item.CountryId == "NZL" && item.Type == "confidence_agreement");
            announced = engine.Advance(appointed with { Date = effective.AddDays(-1) }, true);
        }

        var dispatch = Assert.Single(announced.Events, item => item.CountryId == "NZL" && item.Type == "confidence_agreement");
        Assert.Equal(effective, dispatch.Date);
        Assert.Contains("United Future New Zealand", dispatch.Explanation);
        Assert.Equal(Assert.Single(elected.Events, item => item.CountryId == "NZL" && item.Type == "general_election").Id, dispatch.CauseId);
        Assert.DoesNotContain(engine.Advance(announced, true).Events, item => item.Id == dispatch.Id);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(100)]
    public void AChangedSeatBalanceCanRuleOutTheHistoricalAgreement(double support)
    {
        var engine = new WorldEngine(WorldTestData.Reference);
        var opening = engine.Create();
        var newZealand = GetCountry(opening, "NZL") with { GovernmentSupport = support };
        var elected = engine.Advance(WithCountry(opening, newZealand, newZealand.NextElection.AddDays(-1)), true);
        var appointment = Assert.IsType<CabinetAppointment>(GetCountry(elected, "NZL").Assembly!.Pending);
        Assert.Null(appointment.Confidence);
    }

    [Fact]
    public void LossOfSupportCanChangeBothTheLargestGroupAndTheIncomingCabinet()
    {
        var engine = new WorldEngine(WorldTestData.Reference);
        var opening = engine.Create();
        var czechia = GetCountry(opening, "CZE");
        var poll = czechia.NextElection;
        var elected = engine.Advance(WithCountry(opening, czechia with { GovernmentSupport = 5 }, poll.AddDays(-1)), true);
        var country = GetCountry(elected, "CZE");
        var assembly = country.Assembly!;
        var appointment = assembly.Pending!;
        Assert.Equal("CZ5", country.LegislativeWinner!.PartyId);
        Assert.Equal("CZ5", appointment.Parties[0]);
        Assert.Equal(poll.AddDays(14), appointment.Date);
        Assert.Equal(200, assembly.Seats.Values.Sum());
        Assert.True(appointment.Parties.Sum(id => assembly.Seats[id]) >= 101);
        Assert.Equal(["CZ2"], assembly.Cabinet);
    }

    [Fact]
    public void AHouseElectionInAPresidentialSystemDoesNotFormACabinet()
    {
        var engine = new WorldEngine(LoadScenario());
        var opening = engine.Create();
        var mexico = GetCountry(opening, "MEX");
        var after = GetCountry(engine.Advance(opening with { Date = mexico.NextElection.AddDays(-1) }, true), "MEX");
        Assert.Equal(500, after.Assembly!.Seats.Values.Sum());
        Assert.Equal(mexico.NextElection, after.Assembly.Election);
        Assert.Null(after.Assembly.Pending);
        Assert.Equal(mexico.GovernmentTerm, after.GovernmentTerm);
        Assert.NotNull(after.ExecutiveCycle!.PendingTransition);
    }

    [Fact]
    public void AFormerSaveRecoversSeatsWithoutRenegotiatingItsCabinet()
    {
        var engine = new WorldEngine(LoadScenario());
        var opening = engine.Create();
        var czechia = GetCountry(opening, "CZE");
        var elected = new ElectionCandidate("Václav Klaus", "CZ5", "Civic Democratic Party");
        var legacy = czechia with
        {
            Assembly = null,
            LegislativeWinner = elected,
            ElectionCycle = new(czechia.NextElection, 4),
            NextElection = czechia.NextElection.AddYears(4),
            ParliamentaryOffices = czechia.ParliamentaryOffices! with { HeadOfGovernment = new(elected.Name, czechia.NextElection) },
            GovernmentTerm = 2,
        };
        var state = engine.RestoreElections(WithCountry(opening, legacy, czechia.NextElection.AddMonths(1)));
        var restored = GetCountry(state, "CZE");
        Assert.Same(elected, restored.LegislativeWinner);
        Assert.Equal(legacy.ParliamentaryOffices, restored.ParliamentaryOffices);
        Assert.Equal(legacy.NextElection, restored.NextElection);
        Assert.Equal(legacy.GovernmentTerm, restored.GovernmentTerm);
        Assert.Equal(200, restored.Assembly!.Seats.Values.Sum());
        Assert.Equal(["CZ5"], restored.Assembly.Cabinet);
        Assert.Null(restored.Assembly.Pending);
        Assert.Empty(state.Events);
        Assert.Same(state, engine.RestoreElections(state));
    }

    [Fact]
    public void AFormerSaveWithTheSameOfficeholderRecoversItsOpeningCabinet()
    {
        var engine = new WorldEngine(LoadScenario());
        var opening = engine.Create();
        var czechia = GetCountry(opening, "CZE");
        var legacy = czechia with
        {
            Assembly = null,
            ElectionCycle = new(czechia.NextElection, 4),
            NextElection = czechia.NextElection.AddYears(4),
        };

        var state = engine.RestoreElections(WithCountry(opening, legacy, czechia.NextElection.AddMonths(1)));
        var restored = GetCountry(state, "CZE");
        Assert.Same(czechia.ParliamentaryOffices, restored.ParliamentaryOffices);
        Assert.Equal(["CZ2"], restored.Assembly!.Cabinet);
        Assert.Null(restored.Assembly.Pending);
    }

    [Fact]
    public void AnApprovedEarlyPollFormsTheNextCabinetAndStartsARegularTerm()
    {
        var scenario = WorldTestData.Reference;
        var definition = scenario.Countries.Single(country => country.Id == "GBR");
        var law = definition.ElectionLaw!;
        var motion = Assert.Single(definition.Assembly!.EarlyElectionMotions!);
        var engine = new WorldEngine(scenario);
        var state = engine.Create();
        foreach (var date in new[] { law.FirstElection, new(2005, 5, 5), new(2010, 5, 6), motion.AssemblyElectedOn })
        {
            var before = GetCountry(state, "GBR") with { GovernmentSupport = 50 };
            Assert.Equal(date, before.NextElection);
            state = engine.Advance(WithCountry(state, before, date.AddDays(-1)), true);
            var elected = GetCountry(state, "GBR");
            state = engine.Advance(WithCountry(state, elected, elected.Assembly!.Pending!.Date.AddDays(-1)), true);
        }

        var regular = GetCountry(state, "GBR");
        Assert.Equal(new DateOnly(2020, 5, 7), regular.NextElection);
        var approved = engine.Advance(state with { Date = motion.VoteOn.AddDays(-1) }, true);
        var call = Assert.Single(approved.Events, item => item.Type == "early_election_called");
        var britain = GetCountry(approved, "GBR");
        Assert.Equal(motion.PollOn, britain.NextElection);
        Assert.Equal(motion.VoteOn, britain.ElectionCycle!.EarlyElectionCalledOn);
        Assert.Equal(regular.GovernmentTerm, britain.GovernmentTerm);
        Assert.Equal(regular.Assembly, britain.Assembly);

        var saved = JsonSerializer.Deserialize<CountryState>(JsonSerializer.Serialize(britain))!;
        var restored = engine.RestoreElections(WithCountry(approved, saved, motion.PollOn.AddDays(-1)));
        var result = engine.Advance(restored, true);
        var poll = Assert.Single(result.Events, item => item.CountryId == "GBR" && item.Type == "general_election");
        Assert.Equal(call.Id, poll.CauseId);
        var electedBritain = GetCountry(result, "GBR");
        Assert.Equal(new DateOnly(2022, 5, 5), electedBritain.NextElection);
        Assert.Null(electedBritain.ElectionCycle!.EarlyElectionCalledOn);

        var appointed = engine.Advance(result with { Date = new(2017, 6, 10) }, true);
        var cabinet = GetCountry(appointed, "GBR").Assembly!;
        Assert.NotNull(cabinet.Cabinet);
        Assert.Equal(["GB1"], cabinet.Cabinet);
        Assert.Equal(317, cabinet.Seats["GB1"]);
        Assert.Equal(["GB24"], cabinet.Confidence!.Parties);
        Assert.Equal(327, cabinet.Cabinet.Concat(cabinet.Confidence.Parties).Sum(id => cabinet.Seats[id]));
        var agreement = engine.Advance(appointed with { Date = new(2017, 6, 25) }, true);
        Assert.Contains(agreement.Events, item => item.Type == "confidence_agreement" && item.CauseId == poll.Id);
    }

    [Theory]
    [InlineData(133, true, false)]
    [InlineData(134, true, true)]
    [InlineData(134, false, false)]
    public void AnEarlyElectionNeedsItsSponsorAndTheRequiredChamberVotes(int oppositionSeats, bool sponsorGoverns, bool approved)
    {
        var scenario = WorldTestData.Reference;
        var definition = scenario.Countries.Single(country => country.Id == "GBR");
        var motion = Assert.Single(definition.Assembly!.EarlyElectionMotions!);
        var engine = new WorldEngine(scenario);
        var opening = engine.Create();
        var regularPoll = new DateOnly(2020, 5, 7);
        var country = GetCountry(opening, "GBR") with
        {
            NextElection = regularPoll,
            ElectionCycle = new(motion.AssemblyElectedOn, 5),
            Assembly = new(motion.AssemblyElectedOn,
                new Dictionary<string, int> { ["GB1"] = 300, ["GB6"] = oppositionSeats, ["GB11"] = 350 - oppositionSeats },
                sponsorGoverns ? ["GB1"] : ["GB6"]),
        };
        var result = engine.Advance(WithCountry(opening, country, motion.VoteOn.AddDays(-1)), true);
        Assert.Equal(approved ? motion.PollOn : regularPoll, GetCountry(result, "GBR").NextElection);
        Assert.Equal(approved, result.Events.Any(item => item.Type == "early_election_called"));
        Assert.Equal(sponsorGoverns && !approved, result.Events.Any(item => item.Type == "early_election_motion_rejected"));
    }

    private static CountryState GetCountry(WorldState state, string id) => state.Countries.Single(country => country.Id == id);

    private static WorldState WithCountry(WorldState state, CountryState country, DateOnly date) => state with
    {
        Date = date,
        Countries = [.. state.Countries.Select(item => item.Id == country.Id ? country : item)],
    };

    private static Scenario LoadScenario() => WorldTestData.Opening;
}
