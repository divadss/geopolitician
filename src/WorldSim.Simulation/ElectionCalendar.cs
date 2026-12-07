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
            ExecutiveCycle = ExecutiveCalendar.Initialize(definition.ExecutiveElectionLaw),
            ParliamentaryOffices = ParliamentaryCalendar.Initialize(definition.ParliamentaryProfile),
        };

    public static CountryState Restore(CountryState state, CountryDefinition definition, DateOnly date,
        Func<string, WorldEvent?>? readEvent)
    {
        var restored = RestoreLegislature(state, definition, date, readEvent);
        restored = ParliamentaryCalendar.RestoreHeadOfState(restored, definition, date);
        var executive = ExecutiveCalendar.Restore(state, definition, date);
        return ReferenceEquals(executive, restored.ExecutiveCycle) ? restored : restored with { ExecutiveCycle = executive };
    }

    private static CountryState ScheduleLegislature(CountryState state, ElectionLaw law) =>
        state with { NextElection = law.FirstElection, ElectionCycle = new(law.PreviousElection, law.TermYears) };

    private static CountryState RestoreLegislature(CountryState state, CountryDefinition definition, DateOnly date,
        Func<string, WorldEvent?>? readEvent)
    {
        var openingOffices = state.ParliamentaryOffices is null ? ParliamentaryCalendar.Initialize(definition.ParliamentaryProfile) : null;
        if ((state.ElectionCycle is not null && openingOffices is null) || definition.ElectionLaw is not { } law)
        {
            return state;
        }

        var schedule = ScheduleLegislature(state with { ParliamentaryOffices = openingOffices }, law);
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
        };
    }

    public static bool IsDue(CountryState country, CountryDefinition definition, DateOnly date) =>
        ExecutiveCalendar.IsDue(country.ExecutiveCycle, date) || ParliamentaryCalendar.IsDue(country, definition, date) ||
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
            cycle = cycle with { TermYears = amendment.TermYears };
            next = Project(law, cycle);
            if (next < date) next = date;
            reformId = EventId(date, "election_law_changed", definition.Id);
            events?.Add(new(reformId, "election_law_changed", date, definition.Id, null, "Election law changed",
                FormattableString.Invariant($"The regular parliamentary term is now {cycle.TermYears} years."), null));
            state = state with { ElectionCycle = cycle, NextElection = next };
        }

        if (date != next || next == DateOnly.MaxValue) return state;

        var formsGovernment = law?.FormsGovernment ?? true;
        var offices = state.ParliamentaryOffices;
        var electionId = EventId(date, "general_election", definition.Id);
        // Earlier saves record the cabinet decision in the election dispatch.
        var recordedOutcome = offices is not null ? readEvent?.Invoke(electionId)?.Explanation : null;
        var incumbent = recordedOutcome switch
        {
            CabinetRetained or "The incumbent coalition retained office." => true,
            CabinetReplaced => false,
            _ => state.GovernmentSupport >= 50,
        };
        if (events is not null)
        {
            var outcome = law is { FormsGovernment: false }
                ? $"Voters elected the {law.Chamber}."
                : incumbent ? CabinetRetained : CabinetReplaced;
            events.Add(new(electionId, "general_election", date,
                definition.Id, null, formsGovernment ? "General election" : "Legislative election", outcome, reformId));
        }
        if (cycle is not null) cycle = cycle with { LastElection = date };
        if (formsGovernment && !incumbent && offices is not null) offices = offices with { HeadOfGovernment = new(null, date) };
        return state with
        {
            ElectionCycle = cycle,
            NextElection = law is not null && cycle is not null ? Project(law, cycle) : AddYears(date, 4),
            ParliamentaryOffices = offices,
            GovernmentTerm = formsGovernment ? state.GovernmentTerm + 1 : state.GovernmentTerm,
            GovernmentSupport = formsGovernment && !incumbent ? 53 : state.GovernmentSupport,
        };
    }

    private static DateOnly Project(ElectionLaw law, ElectionCycle cycle) =>
        ProjectPolling(cycle.LastElection.Year + cycle.TermYears, law.PollingMonth ?? law.FirstElection.Month, law.PollingWeekday,
            law.PollingWeek, law.PollingStartDay);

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
