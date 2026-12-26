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
            if (officeholder is { Name: null, Acting: false } && definition.Leadership is { } leadership)
            {
                var name = leadership.NameFor(officeholder.TermStarted, law.Office);
                if (IsLivingCandidate(saved, name)) officeholder = officeholder with { Name = name };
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

    public static bool IsDue(ExecutiveCycle? cycle, ExecutiveElectionLaw? law, DateOnly date)
    {
        if (cycle is null || date == DateOnly.MaxValue) return false;
        if (NextChange(cycle) == date) return true;
        if (law?.Amendments is { } amendments)
            foreach (var amendment in amendments)
                if (amendment.EffectiveDate == date) return true;
        return false;
    }

    public static CountryState Succeed(CountryState state, CountryDefinition definition, DateOnly date,
        string cause, ImmutableArray<WorldEvent>.Builder events)
    {
        if (state.ExecutiveCycle is not { Officeholder: { Name: { } departed, Acting: false } } cycle) return state;
        var deceased = (cycle.DeceasedOfficeholders ?? []).Append(departed).ToArray();
        var successor = definition.Leadership?.NameFor(date, "Acting president", departed);
        if (successor is null || deceased.Contains(successor, StringComparer.Ordinal))
            successor = definition.Leadership?.FictionalNames.FirstOrDefault(name => !deceased.Contains(name, StringComparer.Ordinal))
                ?? FormattableString.Invariant($"acting/{definition.Id}/{date.DayNumber}");
        events.Add(new(ElectionCalendar.EventId(date, "acting_president", definition.Id), "acting_president", date,
            definition.Id, null, "Dočasné převzetí prezidentského úřadu",
            "Prezidentské pravomoci dočasně vykonává zastupující úřad.", cause));
        return state with
        {
            ExecutiveCycle = cycle with
            {
                Officeholder = new(successor, date, 0, cycle.Officeholder.PartyId, cycle.Officeholder.Party, Acting: true),
                DeceasedOfficeholders = deceased,
            },
        };
    }

    public static bool IsLivingCandidate(ExecutiveCycle cycle, string? name) =>
        name is null || cycle.DeceasedOfficeholders?.Contains(name, StringComparer.Ordinal) != true;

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
            if (amendment.AppliesToSittingTerm && amendment.TermYears is { } years && cycle.PendingTransition is null && cycle.Runoff is null)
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

        if (cycle.Delegation is { } vote)
            return ContingentElection.Review(state, definition, date, cycle, vote, events);
        var rules = law.RulesFor(date, date);
        if (state.Institutions?.Government?.UnlimitedTerms == true)
            rules = rules with { MaximumTerms = int.MaxValue, LifetimeLimit = false };
        var canRun = !cycle.Officeholder.Acting && rules.CanStand(cycle, cycle.Officeholder.Name);
        var incumbentFavored = state.GovernmentSupport >= 50;
        var roster = definition.CompetitiveElections?.Presidency;
        PresidentialResult? result = null;
        ElectionCandidate? winner;
        if (cycle.Runoff is { } runoff)
        {
            double Score(ElectionCandidate candidate, double share) =>
                share + (candidate.PartyId == cycle.Officeholder.PartyId ? (state.GovernmentSupport - 50) / 5 : 0);
            winner = Score(runoff.First, runoff.FirstShare) >= Score(runoff.Second, runoff.SecondShare) ? runoff.First : runoff.Second;
            reformId ??= ElectionCalendar.EventId(runoff.FirstRound, "executive_first_round", definition.Id);
        }
        else if (definition.Assembly?.Map?.Federal is { } plan &&
            (state.Institutions?.Government?.Charter ?? definition.Charter)?.Head == HeadSelection.Electors &&
            state.Institutions?.Government?.NewConstitution != true && state.Politics is { Congress: not null } federalLife &&
            Candidates(definition, state, date, roster, law.Estimated).Where(c => Eligible(c.Name))
                .DistinctBy(c => c.PartyId).ToArray() is { Length: > 0 } slate)
        {
            result = FederalElections.President(federalLife, date, slate, plan);
            if (result.HouseDecision)
            {
                var count = ContingentElection.FirstVote(date, plan);
                var transfer = ProjectInauguration(law, rules.Inauguration, date);
                const string kind = "executive_delegations";
                events?.Add(new(ElectionCalendar.EventId(date, kind, definition.Id), kind, date, definition.Id, null,
                    "No majority of electors", "The election goes to a vote of state delegations.", reformId));
                return state with
                {
                    ExecutiveCycle = cycle with
                    {
                        LastElection = date,
                        NextElection = ProjectElection(law, date, rules.TermYears),
                        Result = result,
                        Delegation = new(count < transfer ? count : transfer, transfer,
                            FederalElections.Finalists(result, slate), rules.TermYears)
                    }
                };
            }
            if (result.Winner.Length == 0)
                return state with
                {
                    ExecutiveCycle = cycle with
                    {
                        NextElection = date.AddDays(Math.Min(30, DateOnly.MaxValue.DayNumber - date.DayNumber)),
                        Result = result
                    }
                };
            winner = slate.Single(c => c.PartyId == result.Winner);
        }
        else if (law.RunoffDelayDays is { } delay &&
            Candidates(definition, state, date, roster, law.Estimated).Where(candidate => Eligible(candidate.Name))
                .GroupBy(candidate => candidate.PartyId, StringComparer.Ordinal).Select(group => group.First())
                .Select(candidate => (Candidate: candidate, Votes: candidate.Weight *
                    (candidate.PartyId == cycle.Officeholder.PartyId ? (50 + state.GovernmentSupport) / 100 : 1)))
                .OrderByDescending(item => item.Votes).ThenBy(item => item.Candidate.PartyId, StringComparer.Ordinal).ToArray() is { Length: > 0 } ranked)
        {
            var total = ranked.Sum(item => item.Votes);
            winner = ranked[0].Candidate;
            if (ranked.Length > 1 && ranked[0].Votes * 2 <= total && DateOnly.MaxValue.DayNumber - date.DayNumber > delay)
            {
                var secondRound = date.AddDays(delay);
                if (definition.Id == "BRA" && date.Month == 10)
                {
                    var end = new DateOnly(date.Year, 10, 31);
                    secondRound = end.AddDays(-(int)end.DayOfWeek);
                }
                var first = ranked[0].Votes / total * 100;
                var second = ranked[1].Votes / total * 100;
                const string type = "executive_first_round";
                events?.Add(new(ElectionCalendar.EventId(date, type, definition.Id), type, date, definition.Id, null,
                    "Presidential first round", FormattableString.Invariant($"The two leading affiliations advance to a runoff on {secondRound:dd MMM yyyy}."),
                    reformId));
                return state with
                {
                    ExecutiveCycle = cycle with
                    {
                        NextElection = secondRound,
                        Runoff = new(secondRound, date, winner, ranked[1].Candidate, first, second)
                    }
                };
            }
        }
        else
        {
            winner = state.Politics is { } life && life.Parties.Any(p => p.Admitted)
                ? Candidates(definition, state, date, roster, law.Estimated).Where(c => Eligible(c.Name)).MaxBy(c => c.Weight)
                : CandidateSelection.Choose(roster, date, definition.Id, cycle.Officeholder.PartyId, incumbentFavored,
                candidate => Eligible(candidate.Name));
        }
        var reelected = !cycle.Officeholder.Acting && (winner is null
            ? canRun && incumbentFavored
            : winner.Name is not null && winner.Name == cycle.Officeholder.Name);
        var explanation = winner is not null ? $"{winner.Party} won the presidency." :
            reelected ? "The incumbent won a new term." : canRun ? "A challenger won the presidency." :
            "A successor won the election after the incumbent reached the term limit.";
        events?.Add(new(ElectionCalendar.EventId(date, "executive_election", definition.Id), "executive_election", date,
            definition.Id, null, "Presidential election", explanation, reformId, winner));
        var firstPoll = cycle.Runoff?.FirstRound ?? date;
        var inauguration = ProjectInauguration(law, rules.Inauguration, firstPoll);
        if (inauguration <= date) inauguration = FollowingDay(date);
        var nextElection = ProjectElection(law, firstPoll, rules.TermYears);
        bool Eligible(string? name) => rules.CanStand(cycle, name) && IsLivingCandidate(cycle, name);
        return state with
        {
            ExecutiveCycle = cycle with
            {
                LastElection = date,
                NextElection = nextElection <= inauguration ? FollowingDay(inauguration) : nextElection,
                PendingTransition = new(inauguration, reelected, winner, rules.TermYears),
                Result = result,
                Runoff = null,
            },
        };
    }

    private static IEnumerable<ElectionCandidate> Candidates(CountryDefinition definition, CountryState state, DateOnly date,
        ElectionRoster? roster, bool estimated)
    {
        if (definition.Id == "VEN" && date == new DateOnly(2000, 7, 30))
        {
            var appeal = state.Politics?.Power.Leader.Appeal ?? 50;
            var backing = Math.Clamp((int)Math.Round(.70 * state.GovernmentSupport + .24 * appeal), 8, 88);
            return [new("Hugo Chávez", "VE8", "Fifth Republic Movement", backing),
                new("Francisco Arias Cárdenas", "VE3", "The Radical Cause", 97 - backing),
                new("Claudio Fermín", "independent", "Independent", 3)];
        }
        if (definition.Id == "UGA" && date == new DateOnly(2001, 3, 12) && roster == null)
        {
            // The Movement system allowed rival candidates without party lists.
            // Weights are a prior, adjusted by the current level of support.
            var backing = Math.Clamp((int)Math.Round(state.GovernmentSupport + 8), 10, 88);
            return [new("Yoweri Museveni", "movement-incumbent", "Movement", backing),
                new("Kizza Besigye", "movement-challenger", "Independent", 100 - backing)];
        }
        if (definition.Assembly?.Map?.Federal != null && date == definition.ExecutiveElectionLaw!.FirstElection &&
            (state.Institutions?.Government?.Charter ?? definition.Charter)?.Head == HeadSelection.Electors &&
            state.Institutions?.Government?.NewConstitution != true &&
            roster?.Candidates(date.Year) is { Length: > 0 } opening && state.Politics is { } first)
        {
            // Use names from the opening ballot. The outcome follows current preferences.
            return opening.Where(c => first.Parties.All(p => p.Id != c.PartyId || p.Admitted))
                .Select(c => c with { Weight = c.Weight * 10 });
        }
        // Preserve the actual first ballot, including independents. Parliamentary
        // leaders can differ from presidential nominees. Later ballots evolve in game.
        if (date == definition.ExecutiveElectionLaw!.FirstElection &&
            roster?.Ballots.GetValueOrDefault(date.Year) is { Length: > 0 } ballot)
        {
            var incumbent = state.ExecutiveCycle!.Officeholder;
            var approval = Math.Clamp((state.GovernmentSupport - 45) / 60, -.65, .65);
            var order = state.Institutions?.Government;
            var charter = order?.Charter ?? definition.Charter;
            bool Registered(string? ticket)
            {
                var id = PowerSharing.Alliance(charter, ticket);
                if (charter?.Procedure.GuardianReview == true && order?.Vetting?.Bars(id, date) == true)
                    return false;
                return state.Politics?.Parties.All(p => p.Id != id || p.Admitted) ?? true;
            }
            var candidates = ballot.Where(c => c.Name != null && c.PartyId != "RU995" && Registered(c.PartyId)).ToArray();
            if (candidates.Length > 0)
                return candidates.Select(c => c with
                {
                    Weight = Math.Max(1, (int)Math.Round(c.Weight * (c.Name == incumbent.Name ? 1 + approval : 1)))
                });
        }
        if (state.Politics is { } politics && politics.Parties.Any(p => p.Admitted))
            return politics.Parties.Where(p => p.Admitted).Select(p =>
            {
                var cycle = state.ExecutiveCycle!;
                var rules = definition.ExecutiveElectionLaw!.RulesFor(date, date);
                if (state.Institutions?.Government?.UnlimitedTerms == true)
                    rules = rules with { MaximumTerms = int.MaxValue, LifetimeLimit = false };
                var name = cycle.Officeholder.PartyId == p.Id ? cycle.Officeholder.Name : p.Leader.Name;
                var nominee = politics.Congress?.Primaries?.Where(n => n.Year == date.Year && n.Party == p.Id)
                    .OrderByDescending(n => n.Delegates).ThenByDescending(n => n.States)
                    .FirstOrDefault(n => rules.CanStand(cycle, n.Name) && IsLivingCandidate(cycle, n.Name));
                if (nominee != null) name = nominee.Name;
                if (!rules.CanStand(cycle, name) || !IsLivingCandidate(cycle, name))
                    name = definition.Leadership?.NameFor(date, p.Id, name);
                return new ElectionCandidate(name, p.Id, p.Name, Math.Max(1, (int)Math.Round(p.Official * 1000)));
            });
        var recorded = roster?.Candidates(date.Year) ?? [];
        if (recorded.Length > 0 || !estimated || definition.Assembly is not { } assembly)
            return recorded;
        return (state.Assembly?.Seats ?? assembly.Opening.Seats).Where(seat => seat.Value > 0 &&
                assembly.Parties.TryGetValue(seat.Key, out var party) && !party.Unaffiliated)
            .Select(seat => new ElectionCandidate(null, seat.Key, assembly.Parties[seat.Key].Name, seat.Value));
    }

    private static ExecutiveCycle Inaugurate(ExecutiveCycle cycle, ExecutiveElectionLaw law, CountryDefinition definition, DateOnly date,
        ExecutiveTransition transition, ImmutableArray<WorldEvent>.Builder? events)
    {
        var successor = transition.Winner?.Name ?? definition.Leadership?.NameFor(date, law.Office, cycle.Officeholder.Name);
        if (!IsLivingCandidate(cycle, successor))
            successor = definition.Leadership?.FictionalNames.FirstOrDefault(name => IsLivingCandidate(cycle, name))
                ?? FormattableString.Invariant($"executive/{definition.Id}/{date.DayNumber}");
        var officeholder = transition.IncumbentReelected
            ? cycle.Officeholder with
            {
                TermStarted = date,
                ConsecutiveTerms = cycle.Officeholder.ConsecutiveTerms + 1,
                PartyId = transition.Winner?.PartyId ?? cycle.Officeholder.PartyId,
                Party = transition.Winner?.Party ?? cycle.Officeholder.Party,
                Acting = false,
            }
            : new ExecutiveOfficeholder(successor, date, 1, transition.Winner?.PartyId, transition.Winner?.Party);
        var earlierTerms = cycle.EarlierTerms;
        if (law.LifetimeLimit && !transition.IncumbentReelected && cycle.Officeholder.Name is { } outgoing)
        {
            var counts = earlierTerms?.ToDictionary(StringComparer.Ordinal) ?? new Dictionary<string, int>(StringComparer.Ordinal);
            counts[outgoing] = counts.GetValueOrDefault(outgoing) + cycle.Officeholder.ConsecutiveTerms;
            earlierTerms = counts.ToFrozenDictionary(StringComparer.Ordinal);
        }
        events?.Add(new(ElectionCalendar.EventId(date, "executive_inauguration", definition.Id), "executive_inauguration",
            date, definition.Id, null, "Presidential inauguration", transition.Winner is { } winner
                ? $"{winner.Party} took office."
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

    internal static DateOnly NextChange(ExecutiveCycle cycle) =>
        cycle.PendingTransition?.Inauguration ?? cycle.Delegation?.Next ?? cycle.NextElection;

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
