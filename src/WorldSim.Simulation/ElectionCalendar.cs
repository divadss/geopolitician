using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class ElectionCalendar
{
    public static CountryState Initialize(CountryState state, ElectionLaw? law, DateOnly start) => law is null
        ? state with { NextElection = AddYears(start, 4) }
        : state with { NextElection = law.FirstElection, ElectionCycle = new(law.PreviousElection, law.TermYears) };

    public static CountryState Restore(CountryState state, CountryDefinition definition, DateOnly date)
    {
        if (state.ElectionCycle is not null || definition.ElectionLaw is not { } law)
        {
            return state;
        }

        var schedule = Initialize(state, law, date);
        foreach (var amendment in law.Amendments ?? [])
        {
            if (amendment.EffectiveDate > date) break;
            while (schedule.NextElection < amendment.EffectiveDate)
            {
                schedule = Advance(schedule, definition, schedule.NextElection);
            }
            schedule = Advance(schedule, definition, amendment.EffectiveDate);
        }
        while (schedule.NextElection <= date && schedule.NextElection < DateOnly.MaxValue)
        {
            schedule = Advance(schedule, definition, schedule.NextElection);
        }
        return state with { NextElection = schedule.NextElection, ElectionCycle = schedule.ElectionCycle };
    }

    public static bool IsDue(CountryState country, CountryDefinition definition, DateOnly date) =>
        country.NextElection == date || definition.ElectionLaw?.Amendments?.Any(change => change.EffectiveDate == date) == true;

    public static CountryState Advance(CountryState state, CountryDefinition definition, DateOnly date,
        ImmutableArray<WorldEvent>.Builder? events = null)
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

        var incumbent = state.GovernmentSupport >= 50;
        events?.Add(new(EventId(date, "general_election", definition.Id), "general_election", date,
            definition.Id, null, "General election", incumbent ? "The incumbent coalition retained office." :
                "The opposition formed a new cabinet.", reformId));
        if (cycle is not null) cycle = cycle with { LastElection = date };
        return state with
        {
            ElectionCycle = cycle,
            NextElection = law is not null && cycle is not null ? Project(law, cycle) : AddYears(date, 4),
            GovernmentTerm = state.GovernmentTerm + 1,
            GovernmentSupport = incumbent ? state.GovernmentSupport : 53,
        };
    }

    private static DateOnly Project(ElectionLaw law, ElectionCycle cycle)
    {
        var year = cycle.LastElection.Year + cycle.TermYears;
        if (year > DateOnly.MaxValue.Year) return DateOnly.MaxValue;
        var first = new DateOnly(year, law.FirstElection.Month, 1);
        var offset = ((int)law.PollingWeekday - (int)first.DayOfWeek + 7) % 7;
        return first.AddDays(offset + 7 * (law.PollingWeek - 1));
    }

    private static DateOnly AddYears(DateOnly date, int years) =>
        date.Year > DateOnly.MaxValue.Year - years ? DateOnly.MaxValue : date.AddYears(years);

    private static string EventId(DateOnly date, string type, string countryId) =>
        FormattableString.Invariant($"{date:yyyy-MM-dd}/{type}/{countryId}");
}
