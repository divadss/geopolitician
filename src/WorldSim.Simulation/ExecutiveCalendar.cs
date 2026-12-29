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
        return new(officeholder, law.Transfer?.Poll ?? law.OpeningRunoff?.FirstRound ?? law.PreviousElection,
            law.OpeningRunoff?.Poll ?? law.FirstElection, law.Transfer?.Transition, CurrentTermYears: law.TermYears,
            Runoff: law.OpeningRunoff);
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
        var through = restored.LastElection;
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
        // Acting service confers neither a mandate nor an automatic nomination.
        // An explicitly nominated acting holder can win a first elected term.
        bool Eligible(string? name) => rules.CanStand(cycle, name) && IsLivingCandidate(cycle, name) &&
            (name == null || name != cycle.RejectedNominee);
        var government = state.Institutions?.Government;
        bool Qualified(ElectionCandidate contender) => Eligible(contender.Name) &&
            ElectionField.Admitted(definition, state, contender.PartyId, date);
        var canRun = !cycle.Officeholder.Acting && Eligible(cycle.Officeholder.Name);
        var incumbentFavored = state.GovernmentSupport >= 50;
        var roster = definition.CompetitiveElections?.Presidency;
        var charter = government?.Charter ?? definition.Charter;
        var unopposed = false;
        PresidentialResult? result = null;
        ElectionCandidate? winner;
        var voting = law.Voting ?? PresidentialBallots.Majority;
        var life = state.Politics;
        var individual = roster?.Ballots.Count is not > 0 && ExecutiveCampaigns.Individual(definition, state);
        var organized = life != null && (life.Parties.Any(p => p.Admitted) || definition.Assembly != null &&
            state.Assembly != null && PoliticalBallots.Occupied(state.Assembly) > 0);
        var openingCampaign = definition.Assembly != null && definition.PoliticalBaseline?.Landscape?.Presidency != null &&
            date == law.FirstElection && government?.NewConstitution != true;
        var federalVote = definition.Assembly?.Map?.Federal != null &&
            (state.Institutions?.Government?.Charter ?? definition.Charter)?.Head == HeadSelection.Electors;
        if (!federalVote && !(cycle.Runoff != null && voting.Method == PresidentialVote.Congress) &&
            !PresidentialBallots.VotesCast(life))
            return Repeat(state, cycle, date, events, "No votes were cast.");
        if (cycle.Runoff is { } runoff)
        {
            if (!Qualified(runoff.First) || !Qualified(runoff.Second))
                return Repeat(state, cycle, date, events, "A finalist is no longer eligible.");
            unopposed = ElectionField.Alliance(charter, runoff.First.PartyId) ==
                ElectionField.Alliance(charter, runoff.Second.PartyId);
            var chamber = voting.Method == PresidentialVote.Congress;
            winner = chamber
                ? PresidentialBallots.Congress(state, runoff, runoff.Repetitions + 1)
                : PresidentialBallots.SecondRound(state, runoff);
            if (winner == null || voting is { Method: PresidentialVote.Territorial, Repeat: true } &&
                runoff.Repetitions == 0 && !PresidentialBallots.HasSpread(voting, life, winner.PartyId,
                    winner == runoff.First ? runoff.Second.PartyId : runoff.First.PartyId))
            {
                // Repeated deadlocks must reopen nominations. Replaying a
                // frozen pair forever can mean a daily vote in an empty chamber.
                if (winner == null && runoff.Repetitions >= 2)
                    return Repeat(state, cycle, date, events, "The deadlock requires a fresh presidential ballot.");
                var delay = chamber ? 1 : law.RunoffDelayDays ?? 14;
                return Repeat(state, cycle, date, events, chamber ?
                    "The legislature has not elected a president." : "A further runoff is required.", delay, runoff);
            }
            if (runoff.FirstRound >= law.FirstElection)
                reformId ??= ElectionCalendar.EventId(runoff.FirstRound, "executive_first_round", definition.Id);
        }
        else if (voting.Method == PresidentialVote.Confirmation)
        {
            var nominee = PresidentialBallots.Nominate(state, cycle, date, canRun);
            if (nominee == null)
                return Repeat(state, cycle, date, events, "The legislature has not nominated a candidate.", voting.RenewalDays);
            if (!PresidentialBallots.Confirmed(state, cycle, nominee))
                return Repeat(state, cycle with { RejectedNominee = nominee.Name }, date, events,
                    "The nomination was rejected by referendum.", voting.RenewalDays);
            // A confirmation vote offers a veto, not an alternative slate.
            unopposed = true;
            winner = nominee;
        }
        else if (definition.Assembly?.Map?.Federal is { } plan &&
            (state.Institutions?.Government?.Charter ?? definition.Charter)?.Head == HeadSelection.Electors &&
            state.Institutions?.Government?.NewConstitution != true && state.Politics is { Congress: not null } federalLife &&
            Candidates(definition, state, date, roster).Where(Qualified)
                .DistinctBy(c => c.PartyId).ToArray() is { Length: > 0 } slate)
        {
            unopposed = ElectionField.Unopposed(charter, slate.Select(c => c.PartyId));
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
                        Unopposed = unopposed,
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
        else if (individual || openingCampaign || organized || law.RunoffDelayDays != null ||
            voting.Method == PresidentialVote.Preference)
        {
            var choices = (individual ? ExecutiveCampaigns.Independents(state, date, canRun) :
                Candidates(definition, state, date, roster)).Where(Qualified);
            var ranked = PresidentialBallots.Rank(choices, cycle, state.GovernmentSupport);
            unopposed = ElectionField.Unopposed(charter, ranked.Select(item => item.Candidate.PartyId));
            var total = ranked.Sum(item => item.Votes);
            if (ranked.Length == 0 || total <= 0)
            {
                if (openingCampaign || organized)
                    return Repeat(state, cycle, date, events, "No eligible presidential nominee.");
                winner = null;
            }
            else if (voting.Method == PresidentialVote.Preference)
            {
                winner = PresidentialBallots.Preferences(life, ranked, voting.Preferences);
                if (winner == null)
                    return Repeat(state, cycle, date, events, "The presidential ballot was tied.");
            }
            else
            {
                winner = ranked[0].Candidate;
                var runner = ranked.Length > 1 ? ranked[1].Votes : 0;
                var tied = ranked[0].Votes == runner;
                var decisive = voting.Method == PresidentialVote.Territorial
                    ? !tied && PresidentialBallots.HasSpread(voting, life, winner.PartyId)
                    : voting.Sufficient(ranked[0].Votes, runner, total);
                if (law.RunoffDelayDays != null && !decisive && ranked.Length > 1)
                {
                    var secondRound = PresidentialBallots.NextRound(law, date);
                    var first = ranked[0].Votes / total * 100;
                    var challenger = PresidentialBallots.RunnerUp(voting, life, ranked);
                    var second = challenger.Votes / total * 100;
                    const string type = "executive_first_round";
                    var message = voting.Method == PresidentialVote.Congress
                        ? "The legislature will choose between the two leading affiliations."
                        : FormattableString.Invariant($"The two qualifying affiliations advance to a runoff on {secondRound:dd MMM yyyy}.");
                    events?.Add(new(ElectionCalendar.EventId(date, type, definition.Id), type, date, definition.Id, null,
                        "Presidential first round", message, reformId));
                    return state with
                    {
                        ExecutiveCycle = cycle with
                        {
                            NextElection = secondRound,
                            Runoff = new(secondRound, date, winner, challenger.Candidate, first, second)
                        }
                    };
                }
                if (tied || voting.Method == PresidentialVote.Territorial && !decisive)
                    return Repeat(state, cycle, date, events, tied ? "The presidential ballot was tied." : "Insufficient regional support.");
            }
        }
        else
            winner = CandidateSelection.Choose(roster, date, definition.Id, cycle.Officeholder.PartyId, incumbentFavored,
                Qualified);
        if (winner != null && (law.Nonpartisan || individual || winner.PartyId is
            "independent-incumbent" or "independent-first" or "independent-second"))
            winner = winner with { PartyId = "independent", Party = "Independent" };
        var reelected = !cycle.Officeholder.Acting && (winner is null
            ? canRun && incumbentFavored
            : winner.Name is not null && winner.Name == cycle.Officeholder.Name);
        var explanation = winner?.Party == "Independent" ? "An independent candidate won the presidency." :
            winner is not null ? $"{winner.Party} won the presidency." :
            reelected ? "The incumbent won a new term." : canRun ? "A challenger won the presidency." :
            "A successor won the election after the incumbent reached the term limit.";
        events?.Add(new(ElectionCalendar.EventId(date, "executive_election", definition.Id), "executive_election", date,
            definition.Id, null, "Presidential election", explanation, reformId, winner));
        var firstPoll = cycle.Runoff?.FirstRound ?? date;
        var inauguration = ProjectInauguration(law, rules.Inauguration, firstPoll);
        if (inauguration <= date) inauguration = FollowingDay(date);
        var nextElection = firstPoll == law.OpeningRunoff?.FirstRound
            ? law.FirstElection : ProjectElection(law, firstPoll, rules.TermYears);
        return state with
        {
            ExecutiveCycle = cycle with
            {
                LastElection = date,
                Unopposed = unopposed,
                NextElection = nextElection <= inauguration ? FollowingDay(inauguration) : nextElection,
                PendingTransition = new(inauguration, reelected, winner, rules.TermYears),
                Result = result,
                Runoff = null,
                RejectedNominee = null,
            },
        };
    }

    private static IEnumerable<ElectionCandidate> Candidates(CountryDefinition definition, CountryState state, DateOnly date,
        ElectionRoster? roster)
    {
        if (definition.Assembly?.Map?.Federal != null && date == definition.ExecutiveElectionLaw!.FirstElection &&
            (state.Institutions?.Government?.Charter ?? definition.Charter)?.Head == HeadSelection.Electors &&
            state.Institutions?.Government?.NewConstitution != true &&
            roster?.Candidates(date.Year) is { Length: > 0 } opening && state.Politics is { } first)
        {
            // Use names from the opening ballot. The outcome follows current preferences.
            return opening.Where(c => first.Parties.All(p => p.Id != c.PartyId || p.Admitted))
                .Select(c => c with { Weight = c.Weight * 10 });
        }
        // Recorded returns are available only in the reference experiment or
        // in a scenario that explicitly supplies its own ballot.
        if (date == definition.ExecutiveElectionLaw!.FirstElection &&
            roster?.Ballots.GetValueOrDefault(date.Year) is { Length: > 0 } ballot)
        {
            var incumbent = state.ExecutiveCycle!.Officeholder;
            var approval = Math.Clamp((state.GovernmentSupport - 45) / 60, -.65, .65);
            var candidates = ballot.Where(c => ElectionField.Admitted(definition, state, c.PartyId, date)).ToArray();
            if (candidates.Length > 0)
                return candidates.Select(c => c with
                {
                    Weight = Math.Max(1, (int)Math.Round(c.Weight * (!incumbent.Acting && c.Name == incumbent.Name &&
                        (c.Name != null || c.PartyId == incumbent.PartyId) ? 1 + approval : 1)))
                });
        }
        if (definition.Assembly != null && date == definition.ExecutiveElectionLaw!.FirstElection &&
            definition.PoliticalBaseline?.Landscape?.Presidency is { } campaign && campaign.AsOf < date &&
            state.Institutions?.Government?.NewConstitution != true)
            return ExecutiveCampaigns.Nominees(definition, state, date, campaign);

        if (state.Politics is { } politics && politics.Parties.Any(p => p.Admitted))
        {
            var cycle = state.ExecutiveCycle!;
            var rules = definition.ExecutiveElectionLaw!.RulesFor(date, date);
            var government = state.Institutions?.Government;
            if (government?.UnlimitedTerms == true)
                rules = rules with { MaximumTerms = int.MaxValue, LifetimeLimit = false };
            var review = ElectionField.Review(government, government?.Charter ?? definition.Charter);
            var holder = cycle.Officeholder;
            var governing = PowerSharing.Alliance(government?.Charter ?? definition.Charter,
                holder.PartyId != null && state.Assembly?.OpeningExecutive?.Ticket == holder.PartyId
                    ? ExecutiveCaucus.Current(state, government) ?? holder.PartyId : holder.PartyId);
            var nominees = politics.Parties.Where(p => p.Admitted && p.Id != government?.SuppressedParty &&
                review?.Bars(p.Id, date) != true).Select(p =>
            {
                var returning = !holder.Acting && governing == p.Id;
                var name = returning ? holder.Name : p.Leader.Name;
                var nominee = politics.Congress?.Primaries?.Where(n => n.Year == date.Year && n.Party == p.Id)
                    .OrderByDescending(n => n.Delegates).ThenByDescending(n => n.States)
                    .FirstOrDefault(n => rules.CanStand(cycle, n.Name) && IsLivingCandidate(cycle, n.Name));
                if (nominee != null) name = nominee.Name;
                bool Available(string? id) => id != null && (returning || id != holder.Name) &&
                    rules.CanStand(cycle, id) && IsLivingCandidate(cycle, id) &&
                    cycle.RejectedNominee != id;
                if (!Available(name)) name = definition.Leadership?.NameFor(date, p.Id, name);
                if (!Available(name)) name = FormattableString.Invariant($"nominee/{p.Id}/{date.DayNumber}");
                var retained = returning && name == holder.Name && holder.PartyId != null;
                return new ElectionCandidate(name, retained ? holder.PartyId! : p.Id,
                    retained ? holder.Party ?? p.Name : p.Name, Math.Max(1, (int)Math.Round(p.Official * 1000)));
            });
            return !holder.Acting && ExecutiveCampaigns.Unaffiliated(holder) && rules.CanStand(cycle, holder.Name) &&
                !politics.Parties.Any(p => p.Id == governing) && review?.Bars(holder.PartyId, date) != true
                ? ExecutiveCampaigns.IncludeIndependent(nominees, holder, state) : nominees;
        }
        if (state.Politics != null && definition.Assembly != null) return [];
        var recorded = roster?.Candidates(date.Year) ?? [];
        if (recorded.Length > 0 || definition.Assembly is not { } assembly)
            return recorded;
        return (state.Assembly?.Seats ?? assembly.Opening.Seats).Where(seat => seat.Value > 0 &&
                assembly.Parties.TryGetValue(seat.Key, out var party) && !party.Unaffiliated)
            .Select(seat => new ElectionCandidate(null, seat.Key, assembly.Parties[seat.Key].Name, seat.Value));
    }

    private static CountryState Repeat(CountryState state, ExecutiveCycle cycle, DateOnly date,
        ImmutableArray<WorldEvent>.Builder? events, string reason, int days = 30, ExecutiveRunoff? runoff = null)
    {
        var next = date.AddDays(Math.Min(days, DateOnly.MaxValue.DayNumber - date.DayNumber));
        const string kind = "executive_repeat";
        events?.Add(new(ElectionCalendar.EventId(date, kind, state.Id), kind, date, state.Id, null,
            "Presidential ballot repeated", reason, null));
        return state with
        {
            ExecutiveCycle = cycle with
            {
                NextElection = next,
                Runoff = runoff == null ? null : runoff with { Poll = next, Repetitions = runoff.Repetitions + 1 },
                Result = null,
            }
        };
    }

    private static ExecutiveCycle Inaugurate(ExecutiveCycle cycle, ExecutiveElectionLaw law, CountryDefinition definition, DateOnly date,
        ExecutiveTransition transition, ImmutableArray<WorldEvent>.Builder? events)
    {
        var retained = transition.IncumbentReelected && !cycle.Officeholder.Acting &&
            (transition.Winner?.Name == null || transition.Winner.Name == cycle.Officeholder.Name);
        var successor = retained ? cycle.Officeholder.Name : transition.Winner?.Name ??
            definition.Leadership?.NameFor(date, law.Office, cycle.Officeholder.Name) ??
            LeadershipProfile.OfficeKey(date, law.Office, cycle.Officeholder.Name);
        if (!IsLivingCandidate(cycle, successor))
            successor = definition.Leadership?.FictionalNames.FirstOrDefault(name =>
                name != cycle.Officeholder.Name && IsLivingCandidate(cycle, name))
                ?? FormattableString.Invariant($"executive/{definition.Id}/{date.DayNumber}");
        var officeholder = retained
            ? cycle.Officeholder with
            {
                TermStarted = date,
                ConsecutiveTerms = cycle.Officeholder.ConsecutiveTerms + 1,
                PartyId = transition.Winner?.PartyId ?? cycle.Officeholder.PartyId,
                Party = transition.Winner?.Party ?? cycle.Officeholder.Party,
                Acting = false,
            }
            : new ExecutiveOfficeholder(successor, date, 1, transition.Winner?.PartyId, transition.Winner?.Party);
        // A ban for two intervening terms is distinct from a lifetime ban.
        // Decrement only on transfers, never during a runoff or a recount.
        IReadOnlyDictionary<string, int>? waiting = null;
        if (law.Interval > 1)
        {
            var barred = new Dictionary<string, int>(StringComparer.Ordinal);
            if (cycle.Waiting != null)
                foreach (var (person, left) in cycle.Waiting)
                    if (left > 1) barred[person] = left - 1;
            if (!retained && cycle.Officeholder is { Acting: false, Name: { } prior })
                barred[prior] = law.Interval - 1;
            if (barred.Count > 0) waiting = barred.ToFrozenDictionary(StringComparer.Ordinal);
        }
        var earlierTerms = cycle.EarlierTerms;
        if (law.LifetimeLimit && !retained && cycle.Officeholder is { Acting: false, Name: { } outgoing })
        {
            var counts = earlierTerms?.ToDictionary(StringComparer.Ordinal) ?? new Dictionary<string, int>(StringComparer.Ordinal);
            counts[outgoing] = counts.GetValueOrDefault(outgoing) + cycle.Officeholder.ConsecutiveTerms;
            earlierTerms = counts.ToFrozenDictionary(StringComparer.Ordinal);
        }
        events?.Add(new(ElectionCalendar.EventId(date, "executive_inauguration", definition.Id), "executive_inauguration",
            date, definition.Id, null, "Presidential inauguration", transition.Winner?.Party == "Independent"
                ? "An independent president took office."
                : transition.Winner is { } winner
                ? $"{winner.Party} took office."
                : retained ? "The incumbent began a new term." : "A new president took office.",
            cycle.LastElection == law.Transfer?.Poll ? null :
                ElectionCalendar.EventId(cycle.LastElection, "executive_election", definition.Id), transition.Winner));
        return cycle with
        {
            Officeholder = officeholder,
            PendingTransition = null,
            EarlierTerms = earlierTerms,
            Waiting = waiting,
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
        holder.ConsecutiveTerms > 0 && holder.PartyId is null && definition.ExecutiveElectionLaw?.OpeningOfficeholder is { } opening &&
        holder.Name == opening.Name && (holder.Name != null || holder.TermStarted == opening.TermStarted) &&
        definition.CompetitiveElections?.Presidency is { OpeningPartyId: { } id } roster
            ? holder with { PartyId = id, Party = roster.OpeningParty }
            : holder;

    internal static DateOnly NextChange(ExecutiveCycle cycle) =>
        cycle.PendingTransition?.Inauguration ?? cycle.Delegation?.Next ?? cycle.NextElection;

    internal static DateOnly ProjectElection(ExecutiveElectionLaw law, DateOnly election, int years) =>
        law.Window is { } window ? ElectionCalendar.FromExpiry(election, years, window) :
        law.ProjectByAnniversary ? ElectionCalendar.AddYears(election, years) :
            ElectionCalendar.ProjectPolling(election.Year + years, law.PollingMonth ?? law.FirstElection.Month,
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
