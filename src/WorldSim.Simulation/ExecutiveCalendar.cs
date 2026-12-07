using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class ExecutiveCalendar
{
    public static ExecutiveCycle? Initialize(ExecutiveElectionLaw? law) =>
        law is null ? null : new(law.OpeningOfficeholder, law.PreviousElection, law.FirstElection);

    public static ExecutiveCycle? Restore(CountryState state, CountryDefinition definition, DateOnly date)
    {
        if (state.ExecutiveCycle is not null) return state.ExecutiveCycle;

        var cycle = Initialize(definition.ExecutiveElectionLaw);
        if (cycle is null) return null;

        var next = NextChange(cycle);
        while (next <= date && next < DateOnly.MaxValue)
        {
            cycle = Advance(state with { ExecutiveCycle = cycle }, definition, next).ExecutiveCycle!;
            next = NextChange(cycle);
        }
        return cycle;
    }

    public static bool IsDue(ExecutiveCycle? cycle, DateOnly date) =>
        cycle is not null && date < DateOnly.MaxValue && NextChange(cycle) == date;

    public static CountryState Advance(CountryState state, CountryDefinition definition, DateOnly date,
        ImmutableArray<WorldEvent>.Builder? events = null)
    {
        if (definition.ExecutiveElectionLaw is not { } law || state.ExecutiveCycle is not { } cycle || !IsDue(cycle, date))
        {
            return state;
        }

        if (cycle.PendingTransition is { } transition)
        {
            var officeholder = transition.IncumbentReelected
                ? cycle.Officeholder with { TermStarted = date, ConsecutiveTerms = cycle.Officeholder.ConsecutiveTerms + 1 }
                : new ExecutiveOfficeholder(null, date, 1);
            events?.Add(new(ElectionCalendar.EventId(date, "executive_inauguration", definition.Id), "executive_inauguration",
                date, definition.Id, null, "Presidential inauguration", transition.IncumbentReelected
                    ? "The incumbent began a new term." : "A new president took office.",
                ElectionCalendar.EventId(cycle.LastElection, "executive_election", definition.Id)));
            return state with { ExecutiveCycle = cycle with { Officeholder = officeholder, PendingTransition = null } };
        }

        var canRun = cycle.Officeholder.ConsecutiveTerms < law.MaximumConsecutiveTerms;
        var reelected = canRun && state.GovernmentSupport >= 50;
        events?.Add(new(ElectionCalendar.EventId(date, "executive_election", definition.Id), "executive_election", date,
            definition.Id, null, "Presidential election", reelected ? "The incumbent won a new term." :
                canRun ? "A challenger won the presidency." : "A successor won the election after the incumbent reached the term limit.", null));
        return state with
        {
            ExecutiveCycle = cycle with
            {
                LastElection = date,
                NextElection = ElectionCalendar.ProjectPolling(date.Year + law.TermYears, law.FirstElection.Month,
                    law.PollingWeekday, law.PollingWeek, law.PollingStartDay),
                PendingTransition = new(ProjectInauguration(law, date), reelected),
            },
        };
    }

    private static DateOnly NextChange(ExecutiveCycle cycle) => cycle.PendingTransition?.Inauguration ?? cycle.NextElection;

    private static DateOnly ProjectInauguration(ExecutiveElectionLaw law, DateOnly election)
    {
        var year = election.Year + (law.FirstInauguration.Year - law.FirstElection.Year);
        return year > DateOnly.MaxValue.Year
            ? DateOnly.MaxValue
            : new(year, law.FirstInauguration.Month, law.FirstInauguration.Day);
    }
}
