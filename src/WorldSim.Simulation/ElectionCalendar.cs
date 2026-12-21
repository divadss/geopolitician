using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class ElectionCalendar
{
    private const string CabinetRetained = "The incumbent cabinet retained office.";
    private const string CabinetReplaced = "The opposition formed a new cabinet.";

    public static CountryState Resume(CountryState country, DateOnly restored)
    {
        var next = AddYears(restored, 1);
        return country with
        {
            NextElection = country.NextElection <= restored ? next : country.NextElection,
            ElectionCycle = country.ElectionCycle is { } cycle ? cycle with { EarlyElectionCalledOn = null } : null,
            ExecutiveCycle = country.ExecutiveCycle is { } executive && executive.NextElection <= restored
                ? executive with { NextElection = next, PendingTransition = null, Runoff = null } : country.ExecutiveCycle,
            Assembly = country.Assembly is { Pending: { } pending } assembly && pending.Date <= restored
                ? assembly with { Pending = null } : country.Assembly,
        };
    }

    public static CountryState Initialize(CountryState state, CountryDefinition definition, DateOnly start, bool useFixtureCycle) =>
        (definition.ElectionLaw is { } law
            ? ScheduleLegislature(state, law)
            : state with { NextElection = useFixtureCycle ? AddYears(start, 4) : DateOnly.MaxValue }) with
        {
            ExecutiveCycle = ExecutiveCalendar.Initialize(definition),
            ParliamentaryOffices = ParliamentaryCalendar.Initialize(definition.ParliamentaryProfile),
            NationalOffice = OpeningCabinet(definition),
            Assembly = JapaneseDiet.Opening(AssemblyCalendar.Initialize(definition.Assembly, start), definition.Id, start),
        };

    public static CountryState Restore(CountryState state, CountryDefinition definition, DateOnly date,
        Func<string, WorldEvent?>? readEvent)
    {
        if (state.Institutions?.Government is { NewConstitution: true } or { Suspended: true }) return state;
        if (state.Politics?.Power.CharterAdopted != null) definition = state.Politics.WithParties(definition);
        var restored = RestoreLegislature(state, definition, date, readEvent);
        restored = ParliamentaryCalendar.RestoreHeadOfState(restored, definition, date);
        var executive = ExecutiveCalendar.Restore(state, definition, date);
        var assembly = AssemblyCalendar.Restore(restored, definition, date);
        return ReferenceEquals(executive, restored.ExecutiveCycle) && ReferenceEquals(assembly, restored.Assembly)
            ? restored : restored with { ExecutiveCycle = executive, Assembly = assembly };
    }

    // A replacement charter owns its own calendar. No pre-coup runoffs,
    // titular officeholders or scheduled appointments survive the transition.
    internal static CountryState ConstitutionalPoll(CountryState state, RegimeState order, DateOnly date,
        ImmutableArray<WorldEvent>.Builder? events)
    {
        if (order.Suspended || state.NextElection != date || date == DateOnly.MaxValue || state.Politics is not { } life)
            return state;
        var parties = life.Parties.Where(p => p.Admitted && p.Id != order.SuppressedParty).ToArray();
        if (parties.Length == 0) return state with { NextElection = date.AddMonths(1) };
        var votes = parties.ToDictionary(p => p.Id, p => Math.Max(.001, p.Official));
        var size = Math.Max(1, state.Assembly?.Seats.Values.Sum() ?? 100);
        var seats = RegionalVoting.Apportion(votes, size).ToDictionary(x => x.Key, x => (int)x.Value);
        foreach (var party in parties) seats.TryAdd(party.Id, 0);
        var ranked = parties.OrderByDescending(p => seats[p.Id]).ThenByDescending(p => votes[p.Id])
            .ThenBy(p => p.Id, StringComparer.Ordinal).ToArray();
        var presidential = order.System == RegimeState.Presidential;
        var winner = presidential ? parties.OrderByDescending(p => votes[p.Id]).ThenBy(p => p.Id, StringComparer.Ordinal).First() : ranked[0];
        var cabinet = new List<string> { winner.Id };
        if (!presidential)
            foreach (var other in ranked.Skip(1).OrderBy(p => p.Program.Distance(winner.Program)))
            {
                if (cabinet.Sum(p => seats[p]) > size / 2) break;
                if (seats[other.Id] > 0) cabinet.Add(other.Id);
            }
        var same = winner.Id == order.GoverningParty;
        // A limit forces a new mandate holder, never a ban on the incumbent party.
        var renew = same && (!presidential || order.UnlimitedTerms || order.PartyTerms < 2);
        var next = AddYears(date, 4);
        var changed = order with { GoverningParty = winner.Id, PartyTerms = renew ? order.PartyTerms + 1 : 1 };
        events?.Add(new(EventId(date, "constitutional_poll", state.Id), "constitutional_poll", date, state.Id, null,
            presidential ? "Presidential election" : "Parliamentary election", "Government formed under the new constitution", null));
        return state with
        {
            GovernmentTerm = state.GovernmentTerm + 1,
            LegislativeWinner = new(null, winner.Id, winner.Name),
            NationalOffice = new(null, renew ? state.NationalOffice?.InOfficeSince ?? date : date, winner.Name),
            Assembly = state.Assembly == null ? null : new(date, seats, cabinet),
            Institutions = state.Institutions! with { Government = changed },
            ElectionCycle = new(date, 4),
            NextElection = next
        };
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
        if (definition.ElectionLaw is not { } law)
        {
            return state.ElectionCycle is null ? state : state with { NextElection = DateOnly.MaxValue, ElectionCycle = null };
        }

        var openingOffices = state.ParliamentaryOffices is null ? ParliamentaryCalendar.Initialize(definition.ParliamentaryProfile) : null;
        var openingCabinet = state.NationalOffice is null ? OpeningCabinet(definition) : null;
        if (state.ElectionCycle is not null && openingOffices is null && openingCabinet is null)
        {
            return RestoreNextPoll(state, law, date);
        }

        var schedule = ScheduleLegislature(state with { ParliamentaryOffices = openingOffices, NationalOffice = openingCabinet, LegislativeWinner = null }, law);
        foreach (var amendment in law.Amendments ?? [])
        {
            if (amendment.EffectiveDate > date) break;
            while (schedule.NextElection < amendment.EffectiveDate)
            {
                schedule = AdvanceLegislature(schedule, definition, schedule.NextElection, readEvent: readEvent, restoring: true);
            }
            schedule = AdvanceLegislature(schedule, definition, amendment.EffectiveDate, readEvent: readEvent, restoring: true);
        }
        while (schedule.NextElection <= date && schedule.NextElection < DateOnly.MaxValue)
        {
            schedule = AdvanceLegislature(schedule, definition, schedule.NextElection, readEvent: readEvent, restoring: true);
        }
        return RestoreNextPoll(state with
        {
            NextElection = state.ElectionCycle is null ? schedule.NextElection : state.NextElection,
            ElectionCycle = state.ElectionCycle ?? schedule.ElectionCycle,
            ParliamentaryOffices = state.ParliamentaryOffices ?? schedule.ParliamentaryOffices,
            NationalOffice = state.NationalOffice ?? schedule.NationalOffice,
            LegislativeWinner = state.LegislativeWinner ?? schedule.LegislativeWinner,
        }, law, date);
    }

    private static CountryState RestoreNextPoll(CountryState state, ElectionLaw law, DateOnly date)
    {
        // Upgrade legacy projections while leaving elections already held in the saved timeline intact.
        return state.ElectionCycle is { EarlyElectionCalledOn: null } cycle &&
            RecordedProjection(law, cycle, date) is { } observed && observed > date &&
            state.NextElection == ProjectRegularPoll(law, cycle, date)
            ? state with { NextElection = observed } : state;
    }

    // Special election under the temporary direct election law. The assembly keeps its mandate.
    internal static DateOnly? PremierPoll(string id) => id == "ISR" ? new DateOnly(2001, 2, 6) : null;

    internal static CountryState ElectPremier(CountryState state, DateOnly date, ImmutableArray<WorldEvent>.Builder? events)
    {
        if (date != PremierPoll(state.Id) || state.Assembly is not { Pending: null, Cabinet.Count: > 0 } a ||
            a.Election >= date || state.Politics is not { } politics || state.ElectionCycle?.SuspendedOn != null)
            return state;
        var incumbent = a.Cabinet[0];
        var candidates = politics.Parties.Where(p => p.Admitted && a.Seats.GetValueOrDefault(p.Id) > 0)
            .Where(p => p.Id == incumbent || !a.Cabinet.Contains(p.Id)).ToArray();
        var challenger = candidates.Where(p => p.Id != incumbent).MaxBy(p => a.Seats[p.Id]);
        var leader = candidates.FirstOrDefault(p => p.Id == incumbent);
        if (challenger == null || leader == null) return state;
        var score = Math.Clamp(.52 * state.GovernmentSupport + .24 * politics.Trust +
            .24 * (50 + leader.Poll - challenger.Poll) - 22 * (state.Society?.Civic?.Risk ?? 0), 1, 99);
        var retained = score >= 50;
        var winner = retained ? leader : challenger;
        var name = retained ? state.NationalOffice?.Name ?? winner.Leader.Name :
            winner.Id == "IL615" ? "Ariel Sharon" : winner.Leader.Name;
        var members = new List<string> { winner.Id };
        foreach (var party in politics.Parties.Where(p => p.Id != winner.Id && a.Seats.GetValueOrDefault(p.Id) > 0)
            .OrderByDescending(p => a.Seats[p.Id] - .4 * p.Program.Distance(winner.Program)))
        {
            if (members.Sum(id => a.Seats[id]) * 2 > a.Seats.Values.Sum()) break;
            members.Add(party.Id);
        }
        events?.Add(new(EventId(date, "premier_election", state.Id), "premier_election", date, state.Id, null,
            "Direct election of the prime minister", FormattableString.Invariant($"{winner.Name} · {Math.Max(score, 100 - score):F1}%"),
            null, new(name, winner.Id, winner.Name)));
        return state with
        {
            NationalOffice = retained && state.NationalOffice != null ? state.NationalOffice : new(name, date, winner.Name),
            GovernmentTerm = state.GovernmentTerm + 1,
            Assembly = a with { Cabinet = members, Confidence = null, ConfidenceLostOn = null, Caretaker = false },
            Politics = politics with { Power = politics.Power with { Leader = winner.Leader with { Name = name } } }
        };
    }

    public static bool IsDue(CountryState country, CountryDefinition definition, DateOnly date)
    {
        if (country.Institutions?.Government is { } order)
        {
            if (order.Suspended) return false;
            if (order.NewConstitution) return date == country.NextElection && date != DateOnly.MaxValue;
        }
        if (date == PremierPoll(country.Id) || country.ElectionCycle?.ReviewOn == date || country.NextElection == date && date < DateOnly.MaxValue ||
            ExecutiveCalendar.IsDue(country.ExecutiveCycle, definition.ExecutiveElectionLaw, date) ||
            ParliamentaryCalendar.IsDue(country, definition, date) ||
            ExtraordinaryCalendar.NeedsModelReview(country, definition, date) ||
            AssemblyCalendar.IsDue(country, definition, date) || ExtraordinaryCalendar.IsDue(definition.Assembly, date))
            return true;
        if (definition.ElectionLaw?.Amendments is { } amendments)
            foreach (var amendment in amendments)
                if (amendment.EffectiveDate == date) return true;
        if (definition.Assembly?.EarlyElectionMotions is { } motions)
            foreach (var motion in motions)
                if (motion.VoteOn == date) return true;
        return false;
    }

    public static CountryState Advance(CountryState state, CountryDefinition definition, DateOnly date,
        ImmutableArray<WorldEvent>.Builder? events = null, double? legislativeSupport = null)
    {
        if (state.Institutions?.Government is { } order)
        {
            if (order.Suspended) return state;
            if (order.NewConstitution) return ConstitutionalPoll(state, order, date, events);
        }
        if (state.Politics is { } politics) definition = politics.WithParties(definition);
        state = CivicContinuity.Review(state, definition, date, events);
        var convened = state.ElectionCycle?.SuspendedOn != null ? state : AssemblyCalendar.Convene(state, definition, date, events);
        var reviewed = ExtraordinaryCalendar.IsDue(definition.Assembly, date)
            ? ExtraordinaryCalendar.Advance(convened, definition, date, events) : convened;
        if (ExtraordinaryCalendar.NeedsModelReview(reviewed, definition, date))
            reviewed = ExtraordinaryCalendar.ModelReview(reviewed, definition, date, events);
        var cabinet = AssemblyCalendar.Appoint(reviewed, definition, date, events);
        AssemblyCalendar.AnnounceConfidence(cabinet, definition, date, events);
        var legislature = definition.Assembly?.ChamberTransitions?.Any(change => change.SuspendedOn <= date && date < change.ConvenesOn) == true
            ? cabinet : AdvanceLegislature(cabinet, definition, date, events,
                legislativeSupport: cabinet.GovernmentTerm == state.GovernmentTerm ? legislativeSupport : null);
        var parliamentary = ParliamentaryCalendar.AdvanceHeadOfState(legislature, definition, date, events);
        return ElectPremier(ExecutiveCalendar.Advance(parliamentary, definition, date, events), date, events);
    }

    private static CountryState AdvanceLegislature(CountryState state, CountryDefinition definition, DateOnly date,
        ImmutableArray<WorldEvent>.Builder? events = null, Func<string, WorldEvent?>? readEvent = null, bool restoring = false,
        double? legislativeSupport = null)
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
                var regularPoll = Project(law, cycle, date);
                if (cycle.EarlyElectionCalledOn is null || regularPoll <= next)
                {
                    next = regularPoll < date ? date : regularPoll;
                    cycle = cycle with { EarlyElectionCalledOn = null };
                }
            }
            reformId = EventId(date, "election_law_changed", definition.Id);
            events?.Add(new(reformId, "election_law_changed", date, definition.Id, null, "Election law changed",
                amendment.PollingMonth.HasValue ? "The regular legislative polling window changed."
                    : amendment.AppliesToSittingTerm
                        ? FormattableString.Invariant($"The regular parliamentary term is now {amendment.TermYears} years.")
                        : FormattableString.Invariant($"The next parliamentary term will last {amendment.TermYears} years."), null));
            state = state with { ElectionCycle = cycle, NextElection = next };
        }

        if (!restoring && cycle is not null && law is not null &&
            definition.Assembly?.EarlyElectionMotions?.FirstOrDefault(motion => motion.VoteOn == date) is { } motion &&
            VoteOnEarlyElection(state, definition, law, cycle, motion, events))
        {
            return state with { ElectionCycle = cycle with { EarlyElectionCalledOn = date }, NextElection = motion.PollOn };
        }

        if (date != next || next == DateOnly.MaxValue) return state;
        var causeId = cycle?.RerunOrderedOn is { } annulled ? EventId(annulled, "poll_annulled", definition.Id) :
            cycle?.EarlyElectionCalledOn is { } called ? EventId(called, "early_election_called", definition.Id) : reformId;

        if (cycle is not null)
        {
            var term = law?.Amendments?.LastOrDefault(change => change.EffectiveDate <= date);
            var review = !restoring && cycle.RerunOrderedOn == null && cycle.SuspendedOn == null &&
                CivicContinuity.ReviewPoll(state, definition, date);
            if (cycle.SuspendedOn is { } suspension)
                events?.Add(new(EventId(date, "legislature_replaced", definition.Id), "legislature_replaced", date,
                    definition.Id, null, "Replacement legislature elected", "An election ended the suspension.",
                    EventId(suspension, "legislature_suspended", definition.Id)));
            cycle = new(date, term?.TermYears ?? cycle.TermYears, ReviewOn: review ? date.AddDays(7) : null);
        }
        state = state with
        {
            ElectionCycle = cycle,
            NextElection = law is not null && cycle is not null ? Project(law, cycle, date) : AddYears(date, 4),
        };
        if (!restoring && definition.Assembly is not null)
        {
            return AssemblyCalendar.Elect(state, definition, date, causeId, events, legislativeSupport ?? state.GovernmentSupport);
        }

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
                outcome = $"{winner.Party} won the election.";
            }
            events.Add(new(electionId, "general_election", date,
                definition.Id, null, formsGovernment ? "General election" : "Legislative election", outcome, causeId, winner));
        }
        if (formsGovernment)
        {
            state = ParliamentaryCalendar.AppointHeadOfGovernment(state, definition, date, winner?.Name, incumbent);
        }
        return state with
        {
            LegislativeWinner = winner ?? (incumbent ? state.LegislativeWinner : null),
            GovernmentTerm = formsGovernment ? state.GovernmentTerm + 1 : state.GovernmentTerm,
            GovernmentSupport = formsGovernment && !incumbent ? 53 : state.GovernmentSupport,
        };
    }

    private static bool VoteOnEarlyElection(CountryState state, CountryDefinition definition, ElectionLaw law,
        ElectionCycle cycle, EarlyElectionMotion motion, ImmutableArray<WorldEvent>.Builder? events)
    {
        if (cycle.EarlyElectionCalledOn is not null || cycle.LastElection != motion.AssemblyElectedOn ||
            motion.PollOn >= state.NextElection ||
            state.Assembly is not { Cabinet: { Count: > 0 } cabinet, Pending: null, Provisional: false } assembly ||
            assembly.Election != motion.AssemblyElectedOn || cabinet[0] != motion.Sponsor ||
            law.Amendments?.Any(change => change.EffectiveDate > cycle.LastElection && change.EffectiveDate <= motion.VoteOn) == true)
        {
            return false;
        }

        var seats = assembly.Seats.Values.Sum();
        var votes = motion.SupportingParties.Sum(id => assembly.Seats.GetValueOrDefault(id));
        var threshold = (int)(((long)seats * motion.SupportNumerator + motion.SupportDenominator - 1) / motion.SupportDenominator);
        var approved = votes >= threshold;
        var type = approved ? "early_election_called" : "early_election_motion_rejected";
        var title = approved ? "Early election called" : "Early election motion fails";
        var explanation = approved
            ? FormattableString.Invariant($"The motion received {votes} votes of the {threshold} required. Polling is set for {motion.PollOn:dd MMM yyyy}.")
            : FormattableString.Invariant($"The motion received {votes} votes of the {threshold} required. The regular polling date remains in effect.");
        events?.Add(new(EventId(motion.VoteOn, type, definition.Id), type, motion.VoteOn, definition.Id, null,
            title, explanation, EventId(assembly.Election, "general_election", definition.Id)));
        return approved;
    }

    private static DateOnly Project(ElectionLaw law, ElectionCycle cycle, DateOnly knownOn) =>
        RecordedProjection(law, cycle, knownOn) ?? ProjectRegularPoll(law, cycle, knownOn);

    private static DateOnly? RecordedProjection(ElectionLaw law, ElectionCycle cycle, DateOnly knownOn) =>
        law.ObservedFollowingPolls is not null && law.Amendments?.Any(change => change.EffectiveDate <= knownOn &&
            (change.AppliesToSittingTerm || change.PollingMonth.HasValue || change.EffectiveDate <= cycle.LastElection)) != true
            ? law.NextObservedPoll(cycle.LastElection) : null;

    private static DateOnly ProjectRegularPoll(ElectionLaw law, ElectionCycle cycle, DateOnly knownOn)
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
