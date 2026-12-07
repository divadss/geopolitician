using System.Collections.Frozen;
using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class ExecutiveCalendar
{
    public static ExecutiveCycle? Initialize(CountryDefinition definition)
    {
        if (definition.ExecutiveElectionLaw is not { } law) return null;

        var officeholder = WithOpeningParty(law.OpeningOfficeholder, definition);
        return new(officeholder, law.PreviousElection, law.FirstElection, CurrentTermYears: law.TermYears);
    }

    public static ExecutiveCycle? Restore(CountryState state, CountryDefinition definition, DateOnly date)
    {
        if (definition.ExecutiveElectionLaw is not { } law) return state.ExecutiveCycle;
        if (state.ExecutiveCycle is { } saved)
        {
            var officeholder = WithOpeningParty(saved.Officeholder, definition);
            if (officeholder.Name is null && definition.Leadership is { } leadership)
            {
                officeholder = officeholder with { Name = leadership.NameFor(officeholder.TermStarted, law.Office) };
            }
            var cycle = ReferenceEquals(officeholder, saved.Officeholder) ? saved : saved with { Officeholder = officeholder };
            return RestoreTerms(cycle, law, date);
        }

        var restored = Initialize(definition)!;
        var through = law.PreviousElection;
        while (true)
        {
            var next = NextChange(restored);
            if (law.Amendments?.FirstOrDefault(amendment => amendment.EffectiveDate > through) is { } amendment &&
                amendment.EffectiveDate < next)
            {
                next = amendment.EffectiveDate;
            }
            if (next > date || next == DateOnly.MaxValue) return restored;
            restored = Advance(state with { ExecutiveCycle = restored }, definition, next).ExecutiveCycle!;
            through = next;
        }
    }

    public static bool IsDue(ExecutiveCycle? cycle, ExecutiveElectionLaw? law, DateOnly date) =>
        cycle is not null && date < DateOnly.MaxValue &&
        (NextChange(cycle) == date || law?.Amendments?.Any(amendment => amendment.EffectiveDate == date) == true);

    public static CountryState Advance(CountryState state, CountryDefinition definition, DateOnly date,
        ImmutableArray<WorldEvent>.Builder? events = null)
    {
        if (definition.ExecutiveElectionLaw is not { } law || state.ExecutiveCycle is not { } cycle || date == DateOnly.MaxValue)
        {
            return state;
        }

        string? reformId = null;
        if (law.Amendments?.FirstOrDefault(amendment => amendment.EffectiveDate == date) is { } amendment)
        {
            reformId = ElectionCalendar.EventId(date, "executive_election_law_changed", definition.Id);
            events?.Add(new(reformId, "executive_election_law_changed", date, definition.Id, null,
                "Presidential election law changed", amendment.Description, null));
            if (amendment.AppliesToSittingTerm && amendment.TermYears is { } years && cycle.PendingTransition is null)
            {
                var poll = ProjectElection(law, cycle.LastElection, years);
                cycle = cycle with { CurrentTermYears = years, NextElection = poll < date ? date : poll };
            }
        }

        if (NextChange(cycle) != date)
        {
            return ReferenceEquals(cycle, state.ExecutiveCycle) ? state : state with { ExecutiveCycle = cycle };
        }

        if (cycle.PendingTransition is { } transition)
        {
            return state with { ExecutiveCycle = Inaugurate(cycle, law, definition, date, transition, events) };
        }

        var rules = law.RulesFor(date, date);
        var canRun = rules.CanStand(cycle, cycle.Officeholder.Name);
        var incumbentFavored = state.GovernmentSupport >= 50;
        var roster = definition.CompetitiveElections?.Presidency;
        var winner = CandidateSelection.Choose(roster, date, definition.Id, cycle.Officeholder.PartyId, incumbentFavored,
            candidate => rules.CanStand(cycle, candidate.Name));
        var reelected = winner is null
            ? canRun && incumbentFavored
            : winner.Name is not null && winner.Name == cycle.Officeholder.Name;
        var explanation = winner is not null ? $"{CandidateSelection.Describe(winner)} won the presidency." :
            reelected ? "The incumbent won a new term." : canRun ? "A challenger won the presidency." :
            "A successor won the election after the incumbent reached the term limit.";
        events?.Add(new(ElectionCalendar.EventId(date, "executive_election", definition.Id), "executive_election", date,
            definition.Id, null, "Presidential election", explanation, reformId, winner));
        var inauguration = ProjectInauguration(law, rules.Inauguration, date);
        var nextElection = ProjectElection(law, date, rules.TermYears);
        return state with
        {
            ExecutiveCycle = cycle with
            {
                LastElection = date,
                NextElection = nextElection <= inauguration ? FollowingDay(inauguration) : nextElection,
                PendingTransition = new(inauguration, reelected, winner, rules.TermYears),
            },
        };
    }

    private static ExecutiveCycle Inaugurate(ExecutiveCycle cycle, ExecutiveElectionLaw law, CountryDefinition definition, DateOnly date,
        ExecutiveTransition transition, ImmutableArray<WorldEvent>.Builder? events)
    {
        var officeholder = transition.IncumbentReelected
            ? cycle.Officeholder with
            {
                TermStarted = date,
                ConsecutiveTerms = cycle.Officeholder.ConsecutiveTerms + 1,
                PartyId = transition.Winner?.PartyId ?? cycle.Officeholder.PartyId,
                Party = transition.Winner?.Party ?? cycle.Officeholder.Party,
            }
            : new ExecutiveOfficeholder(transition.Winner?.Name ??
                definition.Leadership?.NameFor(date, law.Office, cycle.Officeholder.Name),
                date, 1, transition.Winner?.PartyId, transition.Winner?.Party);
        var earlierTerms = cycle.EarlierTerms;
        if (law.LifetimeLimit && !transition.IncumbentReelected && cycle.Officeholder.Name is { } outgoing)
        {
            var counts = earlierTerms?.ToDictionary(StringComparer.Ordinal) ?? new Dictionary<string, int>(StringComparer.Ordinal);
            counts[outgoing] = counts.GetValueOrDefault(outgoing) + cycle.Officeholder.ConsecutiveTerms;
            earlierTerms = counts.ToFrozenDictionary(StringComparer.Ordinal);
        }
        events?.Add(new(ElectionCalendar.EventId(date, "executive_inauguration", definition.Id), "executive_inauguration",
            date, definition.Id, null, "Presidential inauguration", transition.Winner is { } winner
                ? $"{CandidateSelection.Describe(winner)} took office."
                : transition.IncumbentReelected ? "The incumbent began a new term." : "A new president took office.",
            ElectionCalendar.EventId(cycle.LastElection, "executive_election", definition.Id), transition.Winner));
        return cycle with
        {
            Officeholder = officeholder,
            PendingTransition = null,
            EarlierTerms = earlierTerms,
            CurrentTermYears = transition.TermYears ?? law.RulesFor(cycle.LastElection, cycle.LastElection).TermYears,
        };
    }

    private static ExecutiveCycle RestoreTerms(ExecutiveCycle cycle, ExecutiveElectionLaw law, DateOnly date)
    {
        if (cycle.CurrentTermYears is not null || law.Amendments is not { Count: > 0 }) return cycle;

        var pending = cycle.PendingTransition;
        var openingTerm = cycle.Officeholder.TermStarted == law.OpeningOfficeholder.TermStarted;
        // A legacy save retains only the latest poll. Use the sitting president's inauguration
        // as a proxy for the earlier election if the next president has already been elected.
        var termElection = pending is null ? cycle.LastElection : cycle.Officeholder.TermStarted;
        var currentYears = openingTerm ? law.TermYears : law.RulesFor(termElection, termElection).TermYears;
        foreach (var amendment in law.Amendments)
        {
            if (amendment.EffectiveDate > date) break;
            if (amendment.AppliesToSittingTerm && amendment.TermYears is { } years &&
                amendment.EffectiveDate > cycle.Officeholder.TermStarted &&
                (pending is null || amendment.EffectiveDate < cycle.LastElection))
            {
                currentYears = years;
            }
        }

        int? pendingYears = pending is null ? null : pending.TermYears ?? law.RulesFor(cycle.LastElection, cycle.LastElection).TermYears;
        var next = openingTerm && pending is null && currentYears == law.TermYears
            ? law.FirstElection
            : ProjectElection(law, cycle.LastElection, pendingYears ?? currentYears);
        var through = pending is not null && pending.Inauguration > date ? pending.Inauguration : date;
        return cycle with
        {
            CurrentTermYears = currentYears,
            NextElection = next <= through ? FollowingDay(through) : next,
            PendingTransition = pending is not null ? pending with { TermYears = pendingYears } : null,
        };
    }

    private static ExecutiveOfficeholder WithOpeningParty(ExecutiveOfficeholder holder, CountryDefinition definition) =>
        holder.ConsecutiveTerms > 0 && holder.PartyId is null && holder.Name == definition.ExecutiveElectionLaw?.OpeningOfficeholder.Name &&
        definition.CompetitiveElections?.Presidency is { OpeningPartyId: { } id } roster
            ? holder with { PartyId = id, Party = roster.OpeningParty }
            : holder;

    private static DateOnly NextChange(ExecutiveCycle cycle) => cycle.PendingTransition?.Inauguration ?? cycle.NextElection;

    private static DateOnly ProjectElection(ExecutiveElectionLaw law, DateOnly election, int years) =>
        law.ProjectByAnniversary ? ElectionCalendar.AddYears(election, years) :
            ElectionCalendar.ProjectPolling(election.Year + years, law.FirstElection.Month,
                law.PollingWeekday, law.PollingWeek, law.PollingStartDay);

    private static DateOnly ProjectInauguration(ExecutiveElectionLaw law, ExecutiveInauguration rule, DateOnly election)
    {
        var year = election.Year + (law.FirstInauguration.Year - law.FirstElection.Year);
        if (year > DateOnly.MaxValue.Year) return DateOnly.MaxValue;

        var inauguration = new DateOnly(year, rule.Month, rule.Day);
        return inauguration > election ? inauguration : ElectionCalendar.AddYears(inauguration, 1);
    }

    private static DateOnly FollowingDay(DateOnly date) => date == DateOnly.MaxValue ? date : date.AddDays(1);
}
