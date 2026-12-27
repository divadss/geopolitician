using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

// Failed investiture is a parliamentary process with its own calendar.
// A confidence defeat is not automatically a failed attempt at forming
// the next government. Only unresolved mandates enter this schedule.
internal static class CabinetFormation
{
    internal static string? FirstNominee(FormationLaw? law, PoliticalLife life,
        IReadOnlyList<string> ranked, string? excluded)
    {
        if (law?.Ranked != true) return null;
        foreach (var id in ranked)
            if (id != excluded && CabinetSurvival.Member(life.Parties, id)?.Admitted == true) return id;
        return null;
    }

    private static DateOnly After(DateOnly date, int days) =>
        date.AddDays(Math.Min(days, DateOnly.MaxValue.DayNumber - date.DayNumber));

    internal static AssemblyState Begin(AssemblyState chamber, FormationLaw law, DateOnly on,
        string? cause, bool election = false)
    {
        var outgoing = CaretakerMandate.Continue(chamber, on);
        return outgoing with
        {
            Pending = null,
            Confidence = null,
            Caretaker = true,
            ConfidenceLostOn = election ? null : outgoing.ConfidenceLostOn,
            Formation = new(After(on, law.IntervalDays), null, 0, [], cause)
        };
    }

    // A cabinet can lose its majority between a negotiated agreement and
    // investiture. Keep the first rejection and the order of previous mandates.
    internal static AssemblyState FailedAppointment(AssemblyState chamber, FormationLaw law,
        DateOnly on, string cause, CabinetAppointment proposal)
    {
        var previous = proposal.PreviousRound;
        var first = previous?.FirstRejection ?? on;
        var rejections = Math.Min(law.Attempts, (previous?.Rejections ?? 0) + 1);
        IReadOnlyList<string> tried = previous?.Tries ?? [];
        if (law.Ranked && proposal.Nominee.PartyId is { } id && !tried.Contains(id)) tried = [.. tried, id];
        var next = After(on, law.IntervalDays);
        if (rejections >= law.Attempts)
        {
            var expiry = Earliest(law, first);
            next = expiry > on ? expiry : After(on, 1);
        }
        return chamber with { Formation = new(next, first, rejections, tried, cause) };
    }

    internal static DateOnly Earliest(FormationLaw law, DateOnly first)
    {
        if (law.MinimumMonths == 0) return After(first, law.MinimumDays);
        return first.Year == 9999 && first.Month + law.MinimumMonths > 12
            ? DateOnly.MaxValue : first.AddMonths(law.MinimumMonths);
    }

    internal static CountryState Advance(CountryState c, CountryDefinition definition, DateOnly on, int seed,
        ImmutableArray<WorldEvent>.Builder? events)
    {
        if (c.Assembly is not { Formation: { } round } chamber || round.Due != on ||
            on >= c.NextElection || on == DateOnly.MaxValue) return c;
        var order = c.Institutions?.Government;
        var rules = order?.Charter ?? (order?.NewConstitution == true ? null : definition.Charter);
        if (rules is not { Confidence: true, Articles.Formation: { } law } ||
            c.Politics is not { } life || order is { Suspended: true } or { Level: RegimeState.Closed } ||
            chamber is { Provisional: true } or { Constituent: true } or { Pending: not null } ||
            c.ElectionCycle is not { ReviewOn: null, RerunOrderedOn: null, SuspendedOn: null, EarlyElectionCalledOn: null })
            return c with { Assembly = chamber with { Formation = null } };

        var ranked = life.Parties.Where(p => p.Admitted && p.Id != order?.SuppressedParty &&
                chamber.Seats.GetValueOrDefault(p.Id) > 0 && !AssemblyState.Vacant(p.Id) &&
                definition.Assembly?.Parties.GetValueOrDefault(p.Id)?.Unaffiliated != true)
            .OrderByDescending(p => chamber.Seats[p.Id]).ThenBy(p => p.Id, StringComparer.Ordinal).ToArray();
        var majority = PoliticalBallots.Occupied(chamber) / 2 + 1;
        var ids = Array.ConvertAll(ranked, p => p.Id);
        var available = law.Ranked ? ranked.FirstOrDefault(p => !round.Tries.Contains(p.Id)) : null;
        var complete = round.Rejections >= law.Attempts;
        var exhausted = law.Ranked && available == null;
        var offer = exhausted || law.Ranked && complete ? CabinetOffer.Failed : PoliticalBallots.Negotiate(life, chamber, ids,
            majority, rules.Procedure.Investiture, PoliticalBallots.IndependentSeats(definition.Assembly, chamber),
            available?.Id);
        // A genuine change of backing can end a waiting period. A name on a
        // list alone cannot replace a rejected vote or lift a legal restriction.
        if (offer.Supported(majority, rules))
        {
            var leader = ranked.First(p => p.Id == offer.Cabinet[0]);
            var assumes = After(on, Math.Max(1, offer.Delay - law.IntervalDays));
            if (assumes < c.NextElection)
            {
                var confidence = offer.Confidence is { } backing ? backing with { EffectiveOn = assumes } : null;
                return c with
                {
                    Assembly = chamber with
                    {
                        Formation = null,
                        Pending = new(assumes, offer.Cabinet, new(leader.Leader.Name, leader.Id, leader.Name),
                            confidence, round.CauseId)
                        { Negotiated = true, Division = offer.Ballot(assumes), PreviousRound = round }
                    }
                };
            }
            return c with { Assembly = chamber with { Formation = null } };
        }
        var attempts = round.Rejections;
        var first = round.FirstRejection ?? on;
        var cause = round.CauseId;
        if (exhausted && round.FirstRejection.HasValue) complete = true;
        if (!complete)
        {
            var id = ElectionCalendar.EventId(on, "cabinet_formation_failed", c.Id);
            events?.Add(new(id, "cabinet_formation_failed", on, c.Id, null, "Government formation failed",
                exhausted ? "No further eligible parliamentary group could be nominated." :
                "The proposed government could not secure the support of parliament.", cause));
            cause = id;
            attempts++;
            complete = attempts >= law.Attempts || exhausted;
        }
        IReadOnlyList<string> tried = available == null || round.Rejections >= law.Attempts ? round.Tries : [.. round.Tries, available.Id];
        var earliest = Earliest(law, first);
        if (!complete || on < earliest)
        {
            var next = complete ? earliest : After(on, law.IntervalDays);
            return c with { Assembly = chamber with { Formation = new(next, first, attempts, tried, cause) } };
        }
        // If an ordinary election is already imminent the incumbent remains
        // responsible for routine administration until that poll.
        var scheduled = c.NextElection;
        var appoint = law.IndependentCaretaker && !chamber.IndependentCaretaker &&
            on.DayNumber + 1 < scheduled.DayNumber;
        if (law.OrdinaryWindow > 0 && scheduled.AddMonths(-law.OrdinaryWindow) <= on ||
            LegislativeConsent.ElectionDate(on, rules) >= scheduled)
            return c with
            {
                Assembly = chamber with
                {
                    Formation = null,
                    ConfidenceLostOn = null,
                    Pending = appoint ? CaretakerMandate.Appointment(on.AddDays(1), cause) : null
                }
            };
        var mayCall = LegislativeConsent.AfterRejections(c, on, law);
        var chooses = law.Mandatory || RandomEventCalendar.Sample(seed, on, "investiture/dissolve", c.Id) <
            Math.Clamp(.40 + .005 * (50 - c.GovernmentSupport) + .06 * (order?.Legislature?.StalledMonths ?? 0), .15, .95);
        if (!mayCall || !chooses)
        {
            // A protected presidency or emergency cannot be bypassed by
            // repeating an identical failed vote every month.
            var retry = After(on, 30);
            var active = !mayCall
                ? new FormationRound(retry, first, attempts, tried, cause)
                : new FormationRound(retry, null, 0, [], cause);
            // The outgoing head may have to appoint an interim government
            // even while barred from calling an election. Do this only once.
            return c with
            {
                Assembly = chamber with
                {
                    Formation = active,
                    Pending = appoint ? CaretakerMandate.Appointment(on.AddDays(1), cause) : null
                }
            };
        }
        var called = ElectionCalendar.EventId(on, "early_election_called", c.Id);
        events?.Add(new(called, "early_election_called", on, c.Id, null, "Early legislative election called",
            "The constitutional procedure for forming a government was exhausted.", cause));
        var poll = LegislativeConsent.ElectionDate(on, rules);
        return c with
        {
            Assembly = chamber with
            {
                Formation = null,
                Pending = appoint && poll.DayNumber - on.DayNumber > 1
                    ? CaretakerMandate.Appointment(on.AddDays(1), called) : null
            },
            ElectionCycle = c.ElectionCycle.Call(on, scheduled, rules),
            NextElection = poll
        };
    }
}
