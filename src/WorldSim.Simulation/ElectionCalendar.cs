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
        if (country.Assembly is { Supplementary: { } by } pendingHouse && by.Due <= restored)
            country = country with
            {
                Assembly = pendingHouse with
                {
                    Supplementary = by with { Due = restored.AddDays(Math.Min(30, DateOnly.MaxValue.DayNumber - restored.DayNumber)) }
                }
            };
        return country with
        {
            NextElection = country.NextElection <= restored ? next : country.NextElection,
            ElectionCycle = country.ElectionCycle is { } cycle ? cycle with { EarlyElectionCalledOn = null, OrdinaryPoll = null } : null,
            ExecutiveCycle = country.ExecutiveCycle is { } executive && executive.NextElection <= restored
                ? executive with { NextElection = next, PendingTransition = null, Runoff = null, Delegation = null } : country.ExecutiveCycle,
            Assembly = country.Assembly is { Formation: { } round } negotiating && round.Due <= restored
                ? negotiating with { Formation = round with { Due = restored.AddDays(Math.Min(1, DateOnly.MaxValue.DayNumber - restored.DayNumber)) } } :
                country.Assembly is { Pending: { } pending } assembly && pending.Date <= restored
                ? assembly with { Pending = null } :
                country.Assembly is { Nomination: { } poll } elected && poll.Due <= restored
                    ? elected with
                    {
                        Nomination = poll with
                        {
                            Due = restored.AddDays(Math.Min(30, DateOnly.MaxValue.DayNumber - restored.DayNumber))
                        }
                    } : country.Assembly,
        };
    }

    public static CountryState Initialize(CountryState state, CountryDefinition definition, DateOnly start, bool useFixtureCycle)
    {
        if (definition.Authority?.Regime is RegimeState.Junta or RegimeState.Interim)
            return state with
            {
                NextElection = DateOnly.MaxValue,
                ElectionCycle = null,
                ExecutiveCycle = null,
                Assembly = definition.Authority.Regime == RegimeState.Interim
                    ? AssemblyCalendar.Initialize(definition.Assembly, start) : null,
            };
        return (definition.ElectionLaw is { } law
            ? ScheduleLegislature(state, law)
            : state with { NextElection = useFixtureCycle ? AddYears(start, 4) : DateOnly.MaxValue }) with
        {
            ExecutiveCycle = ExecutiveCalendar.Initialize(definition),
            ParliamentaryOffices = ParliamentaryCalendar.Initialize(definition.ParliamentaryProfile),
            NationalOffice = OpeningCabinet(definition),
            Assembly = AssemblyCalendar.Initialize(definition.Assembly, start),
        };
    }

    public static CountryState Restore(CountryState state, CountryDefinition definition, DateOnly date,
        Func<string, WorldEvent?>? readEvent)
    {
        if (state.Institutions?.Government is { NewConstitution: true } orderAtSave)
            return CharterBallot.Restore(state, orderAtSave, date);
        if (state.Institutions?.Government is { Suspended: true } ||
            state.Institutions?.Government == null && definition.Authority?.Regime is RegimeState.Junta or RegimeState.Interim)
            return state;
        if (state.Politics?.Power.CharterAdopted is { } adopted)
        {
            definition = state.Politics.WithParties(definition);
            // Recover a save taken after enactment but before the monthly
            // review. Never overwrite a later decision to restore royal rule.
            if (adopted <= date && state.Institutions is { Government: { } order } institutions &&
                order.Since <= adopted && (order.Charter ?? definition.Charter) is { Executive: ExecutiveModel.Royal } crown)
                state = state with
                {
                    Institutions = institutions with
                    {
                        Government = RoyalReform.Enact(order with { Charter = crown }, institutions.Practice.Axes, adopted)
                    }
                };
        }
        if (definition.Charter?.Representation?.Presidency != null)
            state = LinkedElectionCalendar.Restore(state, definition, date);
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
        return CharterBallot.Hold(state, order, date, events);
    }

    private static ParliamentaryOfficeholder? OpeningCabinet(CountryDefinition definition) =>
        LinkedElectionCalendar.Opening(definition) ?? (definition is
        {
            ParliamentaryProfile: null, ElectionLaw.FormsGovernment: true,
            Leadership: { ChangesWithCabinet: true, Opening: { } opening },
        } && (definition.ExecutiveElectionLaw == null || definition.Leadership.SeparateOffice)
            ? new(opening.Holder, opening.InOfficeSince) : null);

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
            LegislativeWinner = state.Assembly?.Provisional == true ? null : state.LegislativeWinner ?? schedule.LegislativeWinner,
        }, law, date);
    }

    private static CountryState RestoreNextPoll(CountryState state, ElectionLaw law, DateOnly date)
    {
        // Upgrade legacy projections while leaving elections already held in the saved timeline intact.
        return state.ElectionCycle is { EarlyElectionCalledOn: null, OrdinaryPoll: null } cycle &&
            RecordedProjection(law, cycle, date) is { } observed && observed > date &&
            state.NextElection == ProjectRegularPoll(law, cycle, date)
            ? state with { NextElection = observed } : state;
    }

    public static bool IsDue(CountryState country, CountryDefinition definition, DateOnly date)
    {
        if (country.Institutions?.Government is { } order)
        {
            if (order.Suspended) return AssemblyCalendar.ConventionDue(country, definition, date);
            if (order.NewConstitution) return order.PermitsElections() && date != DateOnly.MaxValue &&
                (date == country.NextElection || date == order.Presidency?.Next || date == country.Assembly?.Pending?.Date ||
                    date == country.Assembly?.Premier?.Due || date == country.ElectionCycle?.ReviewOn ||
                    date == country.Assembly?.Formation?.Due);
        }
        if (date == country.Assembly?.Nomination?.Due || date == country.Assembly?.Premier?.Due || country.ElectionCycle?.ReviewOn == date || country.NextElection == date && date < DateOnly.MaxValue ||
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
        ImmutableArray<WorldEvent>.Builder? events = null, double? legislativeSupport = null, int seed = 0)
    {
        if (state.Institutions?.Government is { } order)
        {
            if (order.Suspended) return AssemblyCalendar.ConventionDue(state, definition, date)
                ? AssemblyCalendar.Convene(state, definition, date, events) : state;
            if (order.NewConstitution) return CharterBallot.Advance(state, definition, order, date, events, seed);
        }
        // Accounting can invoke the calendar even in a month with no
        // scheduled election. Expand the live party catalog only when a
        // procedure may need it. Keep the crisis review active every month.
        if (state.Politics is { } politics &&
            (politics.Power.CharterAdopted != null || IsDue(state, definition, date)))
            definition = politics.WithParties(definition);
        state = CivicContinuity.Review(state, definition, date, events);
        var convened = state.ElectionCycle?.SuspendedOn != null ? state : AssemblyCalendar.Convene(state, definition, date, events);
        var reviewed = ExtraordinaryCalendar.IsDue(definition.Assembly, date)
            ? ExtraordinaryCalendar.Advance(convened, definition, date, events) : convened;
        if (ExtraordinaryCalendar.NeedsModelReview(reviewed, definition, date))
            reviewed = ExtraordinaryCalendar.ModelReview(reviewed, definition, date, events);
        if (reviewed.Assembly?.Supplementary?.Due == date)
            reviewed = ByElectionCalendar.Advance(reviewed, definition, date, events);
        // An outgoing president cannot install a ministry on the day the
        // new mandate begins. The incoming office submits a fresh nomination.
        var cabinet = reviewed.Assembly?.Pending is { } appointment && appointment.Date == date &&
            (reviewed.NextElection == date || appointment.Presidential != null &&
                reviewed.ExecutiveCycle?.PendingTransition?.Inauguration == date)
            ? reviewed with { Assembly = reviewed.Assembly with { Pending = null } }
            : AssemblyCalendar.Appoint(reviewed, definition, date, events);
        if (cabinet.Assembly?.Formation?.Due == date)
            cabinet = CabinetFormation.Advance(cabinet, definition, date, seed, events);
        AssemblyCalendar.AnnounceConfidence(cabinet, definition, date, events);
        var legislature = definition.Assembly?.ChamberTransitions?.Any(change => change.SuspendedOn <= date && date < change.ConvenesOn) == true
            ? cabinet : AdvanceLegislature(cabinet, definition, date, events,
                legislativeSupport: cabinet.GovernmentTerm == state.GovernmentTerm ? legislativeSupport : null, seed: seed);
        if (legislature.Institutions?.Government?.Charter?.Representation?.Presidency != null)
            return LinkedElectionCalendar.Advance(state, legislature, definition, date, seed, events);
        var parliamentary = ParliamentaryCalendar.AdvanceHeadOfState(legislature, definition, date, events);
        var elected = ExecutiveCalendar.Advance(parliamentary, definition, date, events);
        if (elected.Institutions?.Government?.Charter?.Articles?.Ministry != null)
            return PresidentialMinistry.Reconsider(state, elected, definition, date, events);
        return PremierCalendar.Advance(elected, definition, date, events);
    }

    private static CountryState AdvanceLegislature(CountryState state, CountryDefinition definition, DateOnly date,
        ImmutableArray<WorldEvent>.Builder? events = null, Func<string, WorldEvent?>? readEvent = null, bool restoring = false,
        double? legislativeSupport = null, int seed = 0)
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
                    cycle = cycle with { EarlyElectionCalledOn = null, OrdinaryPoll = null };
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
            return state with
            {
                ElectionCycle = cycle.Call(date, state.NextElection, state.Institutions?.Government?.Charter ?? definition.Charter),
                NextElection = motion.PollOn
            };
        }

        if (date != next || next == DateOnly.MaxValue) return state;
        // A negotiated joint poll is decided once, at the monthly review,
        // when the authorities know whether electoral access still exists.
        if (law == null && cycle == null && definition.ExecutiveElectionLaw == null && state.ExecutiveCycle == null &&
            state.Institutions?.Government?.Charter?.Representation?.ByAgreement == true) return state;
        var causeId = cycle?.RerunOrderedOn is { } annulled ? EventId(annulled, "poll_annulled", definition.Id) :
            cycle?.EarlyElectionCalledOn is { } called ? EventId(called, "early_election_called", definition.Id) : reformId;

        if (cycle is not null)
        {
            var term = law?.Amendments?.LastOrDefault(change => change.EffectiveDate <= date);
            var review = !restoring && cycle.RerunOrderedOn == null && cycle.SuspendedOn == null &&
                CivicContinuity.ReviewPoll(state, definition, date, seed);
            if (cycle.SuspendedOn is { } suspension)
                events?.Add(new(EventId(date, "legislature_replaced", definition.Id), "legislature_replaced", date,
                    definition.Id, null, "Replacement legislature elected", "An election ended the suspension.",
                    EventId(suspension, "legislature_suspended", definition.Id)));
            cycle = ElectionCycle.Renew(cycle, date, term?.TermYears ?? cycle.TermYears, review);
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
        var votes = motion.SupportingParties.Sum(id => AssemblyState.Vacant(id) ? 0 : assembly.Seats.GetValueOrDefault(id));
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
        cycle.OrdinaryPoll > knownOn ? cycle.OrdinaryPoll.Value :
            RecordedProjection(law, cycle, knownOn) ?? ProjectRegularPoll(law, cycle, knownOn);

    private static DateOnly? RecordedProjection(ElectionLaw law, ElectionCycle cycle, DateOnly knownOn) =>
        law.ObservedFollowingPolls is not null && law.Amendments?.Any(change => change.EffectiveDate <= knownOn &&
            (change.AppliesToSittingTerm || change.PollingMonth.HasValue || change.EffectiveDate <= cycle.LastElection)) != true
            ? law.NextObservedPoll(cycle.LastElection) : null;

    internal static DateOnly ProjectRegularPoll(ElectionLaw law, ElectionCycle cycle, DateOnly knownOn)
    {
        var reform = law.Amendments?.LastOrDefault(change => change.EffectiveDate <= knownOn && change.PollingMonth.HasValue);
        var month = reform?.PollingMonth ?? law.PollingMonth;
        if (month == null && law.Window is { } window)
            return FromExpiry(cycle.LastElection, cycle.TermYears, window);
        return law.SharedSchedule is not null && month is null
            ? AddYears(cycle.LastElection, cycle.TermYears)
            : ProjectPolling(cycle.LastElection.Year + cycle.TermYears, month ?? law.FirstElection.Month,
                law.PollingWeekday, reform?.PollingWeek ?? law.PollingWeek, law.PollingStartDay);
    }

    internal static DateOnly FromExpiry(DateOnly previous, int years, PollingWindow window)
    {
        var expiry = AddYears(previous, years);
        if (expiry == DateOnly.MaxValue) return expiry;
        if (window.Month is { } month && window.Day is { } day)
            expiry = new(expiry.Year, month, day);
        var first = Math.Clamp(expiry.DayNumber + window.OffsetDays, 0, DateOnly.MaxValue.DayNumber);
        var delta = ((int)window.Weekday - (int)DateOnly.FromDayNumber(first).DayOfWeek + 7) % 7;
        return DateOnly.FromDayNumber(Math.Min(first + delta, DateOnly.MaxValue.DayNumber));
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
