using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class ElectionCalendar
{
    private const string CabinetRetained = "The incumbent cabinet retained office.";
    private const string CabinetReplaced = "The opposition formed a new cabinet.";

    public static CountryState Initialize(CountryState state, CountryDefinition definition, DateOnly start, bool useFixtureCycle) =>
        (definition.ElectionLaw is { } law
            ? ScheduleLegislature(state, law)
            : state with { NextElection = useFixtureCycle ? AddYears(start, 4) : DateOnly.MaxValue }) with
        {
            ExecutiveCycle = ExecutiveCalendar.Initialize(definition),
            ParliamentaryOffices = ParliamentaryCalendar.Initialize(definition.ParliamentaryProfile),
            NationalOffice = OpeningCabinet(definition),
        };

    public static CountryState Restore(CountryState state, CountryDefinition definition, DateOnly date,
        Func<string, WorldEvent?>? readEvent)
    {
        var restored = RestoreLegislature(state, definition, date, readEvent);
        restored = ParliamentaryCalendar.RestoreHeadOfState(restored, definition, date);
        var executive = ExecutiveCalendar.Restore(state, definition, date);
        return ReferenceEquals(executive, restored.ExecutiveCycle) ? restored : restored with { ExecutiveCycle = executive };
    }

    private static ParliamentaryOfficeholder? OpeningCabinet(CountryDefinition definition) =>
        definition is
        {
            ExecutiveElectionLaw: null, ParliamentaryProfile: null, ElectionLaw.FormsGovernment: true,
            Leadership: { ChangesWithCabinet: true, Opening: { } opening },
        }
            ? new(opening.Holder, opening.InOfficeSince) : null;

    private static CountryState ScheduleLegislature(CountryState state, ElectionLaw law) =>
        state with { NextElection = law.FirstElection, ElectionCycle = new(law.PreviousElection, law.TermYears) };

    private static CountryState RestoreLegislature(CountryState state, CountryDefinition definition, DateOnly date,
        Func<string, WorldEvent?>? readEvent)
    {
        var openingOffices = state.ParliamentaryOffices is null ? ParliamentaryCalendar.Initialize(definition.ParliamentaryProfile) : null;
        var openingCabinet = state.NationalOffice is null ? OpeningCabinet(definition) : null;
        if ((state.ElectionCycle is not null && openingOffices is null && openingCabinet is null) || definition.ElectionLaw is not { } law)
        {
            return state;
        }

        var schedule = ScheduleLegislature(state with { ParliamentaryOffices = openingOffices, NationalOffice = openingCabinet, LegislativeWinner = null }, law);
        foreach (var amendment in law.Amendments ?? [])
        {
            if (amendment.EffectiveDate > date) break;
            while (schedule.NextElection < amendment.EffectiveDate)
            {
                schedule = AdvanceLegislature(schedule, definition, schedule.NextElection, readEvent: readEvent);
            }
            schedule = AdvanceLegislature(schedule, definition, amendment.EffectiveDate, readEvent: readEvent);
        }
        while (schedule.NextElection <= date && schedule.NextElection < DateOnly.MaxValue)
        {
            schedule = AdvanceLegislature(schedule, definition, schedule.NextElection, readEvent: readEvent);
        }
        return state with
        {
            NextElection = state.ElectionCycle is null ? schedule.NextElection : state.NextElection,
            ElectionCycle = state.ElectionCycle ?? schedule.ElectionCycle,
            ParliamentaryOffices = state.ParliamentaryOffices ?? schedule.ParliamentaryOffices,
            NationalOffice = state.NationalOffice ?? schedule.NationalOffice,
            LegislativeWinner = state.LegislativeWinner ?? schedule.LegislativeWinner,
        };
    }

    public static bool IsDue(CountryState country, CountryDefinition definition, DateOnly date) =>
        ExecutiveCalendar.IsDue(country.ExecutiveCycle, definition.ExecutiveElectionLaw, date) || ParliamentaryCalendar.IsDue(country, definition, date) ||
        (country.NextElection == date && date < DateOnly.MaxValue) ||
        definition.ElectionLaw?.Amendments?.Any(change => change.EffectiveDate == date) == true;

    public static CountryState Advance(CountryState state, CountryDefinition definition, DateOnly date,
        ImmutableArray<WorldEvent>.Builder? events = null)
    {
        var legislature = AdvanceLegislature(state, definition, date, events);
        var parliamentary = ParliamentaryCalendar.AdvanceHeadOfState(legislature, definition, date, events);
        return ExecutiveCalendar.Advance(parliamentary, definition, date, events);
    }

    private static CountryState AdvanceLegislature(CountryState state, CountryDefinition definition, DateOnly date,
        ImmutableArray<WorldEvent>.Builder? events = null, Func<string, WorldEvent?>? readEvent = null)
    {
        var law = definition.ElectionLaw;
        var cycle = state.ElectionCycle;
        var next = state.NextElection;
        string? reformId = null;
        if (cycle is not null && law?.Amendments?.FirstOrDefault(change => change.EffectiveDate == date) is { } amendment)
        {
            if (amendment.AppliesToSittingTerm)
            {
                cycle = cycle with { TermYears = amendment.TermYears };
            }
            if (amendment.AppliesToSittingTerm || amendment.PollingMonth.HasValue)
            {
                next = Project(law, cycle, date);
                if (next < date) next = date;
            }
            reformId = EventId(date, "election_law_changed", definition.Id);
            events?.Add(new(reformId, "election_law_changed", date, definition.Id, null, "Election law changed",
                amendment.PollingMonth.HasValue ? "The regular legislative polling window changed."
                    : amendment.AppliesToSittingTerm
                        ? FormattableString.Invariant($"The regular parliamentary term is now {amendment.TermYears} years.")
                        : FormattableString.Invariant($"The next parliamentary term will last {amendment.TermYears} years."), null));
            state = state with { ElectionCycle = cycle, NextElection = next };
        }

        if (date != next || next == DateOnly.MaxValue) return state;

        var formsGovernment = law?.FormsGovernment ?? true;
        var offices = state.ParliamentaryOffices;
        var electionId = EventId(date, "general_election", definition.Id);
        var roster = definition.CompetitiveElections?.Legislature;
        var recorded = offices is not null || roster is not null || state.NationalOffice is not null ? readEvent?.Invoke(electionId) : null;
        var incumbentPartyId = state.LegislativeWinner?.PartyId ?? roster?.OpeningPartyId;
        var incumbentFavored = state.GovernmentSupport >= 50;
        var winner = recorded is null
            ? CandidateSelection.Choose(roster, date, definition.Id, incumbentPartyId, incumbentFavored)
            : recorded.ElectionWinner;
        var incumbent = recorded?.Explanation switch
        {
            CabinetRetained or "The incumbent coalition retained office." => true,
            CabinetReplaced => false,
            _ => winner is not null && incumbentPartyId is not null
                ? winner.PartyId == incumbentPartyId : incumbentFavored,
        };
        if (events is not null)
        {
            var outcome = law is { FormsGovernment: false }
                ? $"Voters elected the {law.Chamber}."
                : incumbent ? CabinetRetained : CabinetReplaced;
            if (winner is not null)
            {
                outcome = $"{CandidateSelection.Describe(winner)} won the election.";
            }
            events.Add(new(electionId, "general_election", date,
                definition.Id, null, formsGovernment ? "General election" : "Legislative election", outcome, reformId, winner));
        }
        if (cycle is not null)
        {
            var term = law?.Amendments?.LastOrDefault(change => change.EffectiveDate <= date);
            cycle = cycle with { LastElection = date, TermYears = term?.TermYears ?? cycle.TermYears };
        }

        var nationalOffice = state.NationalOffice;
        var outgoing = offices?.HeadOfGovernment ?? nationalOffice;
        if (formsGovernment && outgoing is not null && (!incumbent || (winner?.Name is { } nominee && nominee != outgoing.Name)))
        {
            var title = definition.ParliamentaryProfile?.HeadOfGovernment.Title ?? definition.Leadership?.Opening.Title;
            var incoming = new ParliamentaryOfficeholder(
                winner?.Name ?? definition.Leadership?.NameFor(date, title ?? "Head of government", outgoing.Name), date);
            if (offices is not null) offices = offices with { HeadOfGovernment = incoming };
            else nationalOffice = incoming;
        }
        return state with
        {
            ElectionCycle = cycle,
            NextElection = law is not null && cycle is not null ? Project(law, cycle, date) : AddYears(date, 4),
            ParliamentaryOffices = offices,
            NationalOffice = nationalOffice,
            LegislativeWinner = winner ?? (incumbent ? state.LegislativeWinner : null),
            GovernmentTerm = formsGovernment ? state.GovernmentTerm + 1 : state.GovernmentTerm,
            GovernmentSupport = formsGovernment && !incumbent ? 53 : state.GovernmentSupport,
        };
    }

    private static DateOnly Project(ElectionLaw law, ElectionCycle cycle, DateOnly knownOn)
    {
        var reform = law.Amendments?.LastOrDefault(change => change.EffectiveDate <= knownOn && change.PollingMonth.HasValue);
        var month = reform?.PollingMonth ?? law.PollingMonth;
        return law.SharedSchedule is not null && month is null
            ? AddYears(cycle.LastElection, cycle.TermYears)
            : ProjectPolling(cycle.LastElection.Year + cycle.TermYears, month ?? law.FirstElection.Month,
                law.PollingWeekday, reform?.PollingWeek ?? law.PollingWeek, law.PollingStartDay);
    }

    internal static DateOnly ProjectPolling(int year, int month, DayOfWeek weekday, int week, int startDay)
    {
        if (year > DateOnly.MaxValue.Year) return DateOnly.MaxValue;
        var first = new DateOnly(year, month, startDay);
        var offset = ((int)weekday - (int)first.DayOfWeek + 7) % 7 + 7 * (week - 1);
        return DateOnly.MaxValue.DayNumber - first.DayNumber < offset ? DateOnly.MaxValue : first.AddDays(offset);
    }

    internal static DateOnly AddYears(DateOnly date, int years) =>
        date.Year > DateOnly.MaxValue.Year - years ? DateOnly.MaxValue : date.AddYears(years);

    internal static string EventId(DateOnly date, string type, string countryId) =>
        FormattableString.Invariant($"{date:yyyy-MM-dd}/{type}/{countryId}");
}
