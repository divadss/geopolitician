using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class ExtraordinaryCalendar
{
    public static bool NeedsModelReview(CountryState state, CountryDefinition definition, DateOnly date) =>
        // A live party system holds the vote on the parliamentary floor.
        // This legacy fallback has no model of coalition or abstention votes.
        state.Politics == null && definition.ModeledPolitics && date.Day == 1 &&
        definition.ElectionLaw is { FormsGovernment: true } &&
        state.GovernmentSupport < 25 && state.ElectionCycle is { EarlyElectionCalledOn: null, RerunOrderedOn: null } &&
        state.Assembly is { Cabinet.Count: > 0, Caretaker: false, Pending: null, Provisional: false } &&
        state.NextElection.DayNumber - date.DayNumber > 95 && !IsDue(definition.Assembly, date) &&
        state.Institutions?.Government?.Charter?.Procedure.Constructive != true &&
        LegislativeConsent.MayDissolve(state, date, true);

    public static CountryState ModelReview(CountryState state, CountryDefinition definition, DateOnly date,
        ImmutableArray<WorldEvent>.Builder? events)
    {
        var assembly = state.Assembly!;
        var occupied = PoliticalBallots.Occupied(assembly);
        var majority = assembly.StatutoryMajority ? assembly.Majority() : occupied / 2 + 1;
        // A confidence motion also needs votes against. Both pledged
        // supporters and members bound to abstain reduce that maximum.
        var support = 0;
        var pact = assembly.Confidence;
        foreach (var (id, count) in assembly.Seats)
            if (assembly.Cabinet!.Contains(id) || pact?.Active(date) == true && pact.Parties.Contains(id)) support += count;
        if (support >= majority) return state;

        var hasMajorityAgainst = occupied - support >= majority;
        if (!hasMajorityAgainst) return state;
        var cause = Add(events, date, "government_lost_confidence", definition.Id, "Government loses confidence",
            "The simulated parliamentary majority withdrew confidence during a review.", null);
        var poll = LegislativeConsent.ElectionDate(date, state.Institutions?.Government?.Charter ?? definition.Charter);
        Add(events, date, "early_election_called", definition.Id, "Early legislative election called",
            FormattableString.Invariant($"The chamber set a poll for {poll:yyyy-MM-dd}."), cause);
        return state with
        {
            NextElection = poll,
            ElectionCycle = state.ElectionCycle!.Call(date, state.NextElection, state.Institutions?.Government?.Charter ?? definition.Charter),
            Assembly = assembly with
            {
                Confidence = null,
                ConfidenceLostOn = date,
                Pending = CaretakerMandate.Appointment(date.AddDays(7), cause)
            }
        };
    }

    public static bool IsDue(AssemblyDefinition? assembly, DateOnly date)
    {
        if (assembly?.NoConfidenceMotions is { } motions)
            foreach (var motion in motions)
                if (motion.VoteOn == date) return true;
        if (assembly?.ConfidenceWithdrawals is { } withdrawals)
            foreach (var withdrawal in withdrawals)
                if (withdrawal.Date == date) return true;
        if (assembly?.PollReviews is { } reviews)
            foreach (var review in reviews)
                if (review.DecisionOn == date) return true;
        if (assembly?.ChamberTransitions is { } changes)
            foreach (var change in changes)
                if (change.SuspendedOn == date || change.ConvenesOn == date) return true;
        return false;
    }

    public static CountryState Advance(CountryState state, CountryDefinition country, DateOnly date,
        ImmutableArray<WorldEvent>.Builder? events)
    {
        if (country.Assembly is not { } profile) return state;
        var transition = profile.ChamberTransitions?.FirstOrDefault(change => change.SuspendedOn == date || change.ConvenesOn == date);
        if (transition is not null)
        {
            if (transition.SuspendedOn == date)
            {
                Add(events, date, "legislature_suspended", country.Id, "Legislature suspended",
                    "The chamber ceased sitting. The administration continues until the replacement convenes.", null);
                var next = state.NextElection < transition.ConvenesOn ? transition.ConvenesOn.AddDays(1) : state.NextElection;
                return state with { Assembly = null, NextElection = next };
            }
            Add(events, date, "legislature_replaced", country.Id, "Replacement legislature convenes",
                $"The {transition.ReplacementChamber} convened.", ElectionCalendar.EventId(transition.SuspendedOn, "legislature_suspended", country.Id));
            return state with { Assembly = new(date, transition.Seats, transition.Cabinet, Chamber: transition.ReplacementChamber) };
        }

        if (state.Assembly is not { } assembly) return state;
        if (assembly.Confidence is { } agreement && !(agreement.EffectiveOn > date) &&
            profile.ConfidenceWithdrawals?.FirstOrDefault(item => item.Date == date && item.AssemblyElectedOn == assembly.Election) is { } withdrawal)
        {
            var leaving = agreement.Parties.Intersect(withdrawal.Parties, StringComparer.Ordinal).ToArray();
            if (leaving.Length > 0)
            {
                var remaining = agreement.Parties.Except(leaving, StringComparer.Ordinal).ToArray();
                Add(events, date, "confidence_withdrawn", country.Id,
                    agreement.AbstainOnly ? "Tolerance agreement withdrawn" : "Confidence and supply withdrawn",
                    $"{string.Join(", ", leaving.Select(id => profile.Parties[id].Name))} withdrew parliamentary support.", null);
                assembly = assembly with
                {
                    Confidence = remaining.Length > 0 ? agreement with { Parties = remaining } : null,
                    LastConfidenceWithdrawal = date,
                };
                state = state with { Assembly = assembly };
            }
        }

        if (assembly.Provisional && state.ElectionCycle is { } cycle &&
            profile.PollReviews?.FirstOrDefault(review => review.DecisionOn == date && review.PollOn == assembly.Election) is { } review)
        {
            Add(events, date, "poll_annulled", country.Id, "Legislative result annulled", review.Reason,
                ElectionCalendar.EventId(assembly.Election, "general_election", country.Id));
            return state with
            {
                NextElection = review.RerunOn,
                ElectionCycle = cycle with { RerunOrderedOn = date },
                LegislativeWinner = null,
            };
        }

        var motion = profile.NoConfidenceMotions?.FirstOrDefault(item => item.VoteOn == date);
        if (motion is null || assembly.Provisional || assembly.Pending is not null || assembly.Caretaker ||
            assembly.Election != motion.AssemblyElectedOn || assembly.Cabinet is not { Count: > 0 } cabinet ||
            cabinet[0] != motion.GoverningParty) return state;

        var votes = motion.VotesByParty.Sum(pair => AssemblyState.Vacant(pair.Key) ? 0 :
            Math.Min(pair.Value ?? int.MaxValue, assembly.Seats.GetValueOrDefault(pair.Key)));
        var majority = assembly.Majority();
        var approved = votes >= majority;
        var voteId = Add(events, date, approved ? "government_lost_confidence" : "no_confidence_rejected",
            country.Id, approved ? "Government loses confidence" : "No-confidence motion fails",
            FormattableString.Invariant($"The motion received {votes} votes of the {majority} required."),
            ElectionCalendar.EventId(assembly.Election, "general_election", country.Id));
        if (!approved) return state;

        return state with
        {
            Assembly = assembly with
            {
                Confidence = null,
                ConfidenceLostOn = date,
                Pending = new(motion.AppointmentOn, [], new(null, "independent-caretaker", "Independent (technocratic)"),
                    CauseId: voteId, Caretaker: true),
            },
        };
    }

    private static string Add(ImmutableArray<WorldEvent>.Builder? events, DateOnly date, string type, string country,
        string title, string explanation, string? cause)
    {
        var id = ElectionCalendar.EventId(date, type, country);
        events?.Add(new(id, type, date, country, null, title, explanation, cause));
        return id;
    }
}
