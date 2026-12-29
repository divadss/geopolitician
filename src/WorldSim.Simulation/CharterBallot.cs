using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class CharterBallot
{
    internal static PoliticalSystem Rules(RegimeState government, InstitutionState institutions, DateOnly date)
    {
        if (!government.PermitsElections())
            return new("Internal appointment", 0, 0, false);
        var original = PoliticalBallots.Apply(new("Largest remainder", 0, 0, false), government.Elections?.Ballot, date);
        var statute = institutions.Statutes?.Ballot;
        if (statute == null || statute.EffectiveFrom > date) return original;
        return PoliticalBallots.Apply(original, statute, date);
    }

    // Earlier snapshots could discard a live calendar after a change in
    // political rights. Recover only a surviving electoral settlement.
    internal static CountryState Restore(CountryState state, RegimeState order, DateOnly on)
    {
        if (order is not { NewConstitution: true, Suspended: false, Elections: { } law }) return state;
        // A save between the poll and the next month-end could omit the
        // concurrent upper house. Recover it only from a certified poll
        // under this charter, preserving any already recorded mandates.
        if (state.Politics is { Senate: null } electorate && RecoverSenate(state, order, on) is { } seats)
            state = state with { Politics = electorate with { Senate = seats } };
        if (state.ElectionCycle != null || state.NextElection != DateOnly.MaxValue ||
            on >= DateOnly.MaxValue.AddMonths(-3)) return state;
        var last = state.Assembly?.Election ?? order.LastConvention ?? order.Since;
        if (last > on) return state;
        var next = ElectionCalendar.AddYears(last, law.TermYears);
        if (next <= on || order.PartyTerms == 0) next = on.AddMonths(3);
        return state with
        {
            ElectionCycle = new(last, law.TermYears),
            NextElection = next,
            Politics = state.Politics is { } life
                ? life with { System = Rules(order, state.Institutions!, on) } : null
        };
    }

    internal static PoliticalParty ElectPresident(PoliticalParty[] parties, bool plurality = false)
    {
        // Candidate appeal can tip a close race. A runoff transfers the other
        // lists by platform proximity, independently of the legislative vote.
        double Score(PoliticalParty party) => Math.Max(.001, party.Official) *
            (.8 + party.Leader.Appeal * .0025 + party.Credibility * .0015);
        var ranked = parties.OrderByDescending(Score).ThenBy(p => p.Id, StringComparer.Ordinal).ToArray();
        if (plurality || ranked.Length == 1) return ranked[0];
        var first = Score(ranked[0]);
        var second = Score(ranked[1]);
        if (first * 2 > ranked.Sum(Score)) return ranked[0];
        foreach (var other in ranked.AsSpan(2))
        {
            var gap = other.Program.Distance(ranked[1].Program) - other.Program.Distance(ranked[0].Program);
            var share = Math.Clamp(.5 + gap / 50, .1, .9);
            first += Score(other) * share;
            second += Score(other) * (1 - share);
        }
        return first >= second ? ranked[0] : ranked[1];
    }

    internal static PoliticalLife Field(CountryState state, RegimeState order, PoliticalSystem rules, DateOnly date)
    {
        // Legalization can precede the next survey. An organization that
        // was ineligible had no official share, but its supporters still exist.
        var life = ElectionField.AtPoll(state.Politics!, order, null, date);
        if (!ReferenceEquals(life, state.Politics) || life.Parties.Any(p => p.Admitted && p.Official <= 0 && p.Support > 0))
        {
            var registered = life.Parties.ToList();
            var weights = PoliticalMonth.BallotWeights(state, registered, registered.Select(p => p.Support).ToArray(),
                life.Power, rules);
            life = life with { Parties = weights };
        }
        return life;
    }

    internal static IReadOnlyDictionary<string, int>? RecoverSenate(CountryState state, RegimeState order, DateOnly on)
    {
        if (order.Charter?.Representation?.Renewal != null || state.Institutions == null ||
            state.Assembly is not { Provisional: false, Constituent: false, Ballots.Count: > 0 } house ||
            house.Election > on || house.Election < order.Since ||
            state.ElectionCycle is not { ReviewOn: null, RerunOrderedOn: null, SuspendedOn: null } cycle ||
            cycle.LastElection != house.Election) return null;
        var seats = Rules(order, state.Institutions, house.Election).UpperSeats;
        return ConcurrentSenate(house.Ballots, seats);
    }

    // With no separate renewal law the two houses sit after the same
    // certified poll. Use counted regional votes, never a later survey.
    internal static IReadOnlyDictionary<string, int>? ConcurrentSenate(IReadOnlyList<RegionalBallot> ballots, int seats)
    {
        if (seats <= 0) return null;
        var votes = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (var ballot in ballots)
            foreach (var (id, count) in ballot.ListVotes ?? ballot.Votes)
                if (count > 0) votes[id] = votes.GetValueOrDefault(id) + count;
        return votes.Count == 0 ? null : PoliticalBallots.Divide(votes, seats, 0);
    }

    internal static CountryState Hold(CountryState state, RegimeState order, DateOnly date,
        ImmutableArray<WorldEvent>.Builder? events, bool provisional = false)
    {
        if (!order.NewConstitution || !order.PermitsElections() ||
            date == DateOnly.MaxValue || state.Politics is not { } life) return state;
        var legislature = date == state.NextElection;
        var direct = order.System is RegimeState.Presidential or RegimeState.Dual;
        var head = direct && (order.Presidency == null ? legislature : order.Presidency.Next == date);
        if (!legislature && !head) return state;
        var rules = Rules(order, state.Institutions!, date);
        life = Field(state, order, rules, date);
        var parties = life.Parties.Where(p => p.Admitted).ToArray();
        if (parties.Length == 0 || !life.Regions.Any(r => Math.Round(r.Eligible * r.Turnout / 100) > 0))
        {
            var later = date.Year == 9999 && date.Month == 12 ? DateOnly.MaxValue : date.AddMonths(1);
            return state with
            {
                NextElection = legislature ? later : state.NextElection,
                Institutions = state.Institutions! with
                {
                    Government = head && order.Presidency is { } expiring
                        ? order with { Presidency = expiring with { Next = later } } : order
                }
            };
        }

        var settlement = order.Elections;
        var executive = order.System == RegimeState.Presidential;
        var years = settlement?.TermYears ?? 4;
        var result = state;
        void Record(string key, string title) => events?.Add(new(ElectionCalendar.EventId(date, key, state.Id),
            key, date, state.Id, null, title, "Election under the current constitution", null));

        if (head)
        {
            var victor = ElectPresident(parties);
            var returning = order.Presidency;
            var renew = returning is { Acting: false } && returning.Party == victor.Id &&
                (order.UnlimitedTerms || returning.Terms < (settlement?.TermLimit ?? 2));
            order = order with
            {
                Presidency = new(victor.Id, renew ? returning!.Since : date,
                    ElectionCalendar.AddYears(date, settlement?.HeadYears ?? years), renew ? returning!.Terms + 1 : 1)
                {
                    Unopposed = ElectionField.Unopposed(order.Charter, parties.Select(p => p.Id))
                }
            };
            if (executive)
            {
                order = order with { GoverningParty = victor.Id, PartyTerms = order.Presidency.Terms };
                result = result with
                {
                    NationalOffice = new(null, order.Presidency.Since, victor.Name),
                    GovernmentTerm = state.GovernmentTerm + 1
                };
            }
            Record("constitutional_presidency", "Presidential election");
        }
        if (legislature)
        {
            var size = state.Assembly is { } previous ? Math.Max(1, previous.OrdinarySize(rules.Act))
                : rules.Act?.Seats ?? 100;
            // Keep the original indexes into regional support vectors.
            var electorate = life with { System = rules };
            var (seats, ballots) = PoliticalBallots.Contest(electorate, parties, size, date);
            var ranked = parties.Where(p => seats.GetValueOrDefault(p.Id) > 0)
                .OrderByDescending(p => seats[p.Id]).ThenByDescending(p => p.Official)
                .ThenBy(p => p.Id, StringComparer.Ordinal).ToArray();
            if (ranked.Length == 0)
            {
                // No list can claim an empty chamber. An independently
                // completed head election remains valid.
                var retry = date.Year == 9999 && date.Month == 12 ? DateOnly.MaxValue : date.AddMonths(1);
                return result with
                {
                    NextElection = retry,
                    Institutions = result.Institutions! with { Government = order }
                };
            }
            var winner = ranked[0];
            var nominated = order.Charter?.Articles?.Ministry != null;
            var chamber = new AssemblyState(date, seats, executive && !nominated ? null : state.Assembly?.Cabinet,
                Ballots: ballots, Chamber: "National Assembly");
            if (provisional)
            {
                // A separate presidential vote is valid. The disputed
                // legislature cannot authorize a cabinet or a joint ballot.
                chamber = chamber with
                {
                    Provisional = true,
                    Confidence = state.Assembly?.Confidence,
                    ConfidenceLostOn = state.Assembly?.ConfidenceLostOn,
                    Caretaker = state.Assembly?.Caretaker == true,
                    OutgoingSince = state.Assembly?.OutgoingSince
                };
            }
            else if (nominated)
            {
                chamber = chamber with
                {
                    Caretaker = order.PartyTerms == 0 || state.Assembly?.Caretaker == true,
                    OutgoingSince = state.Assembly?.OutgoingSince,
                    Investiture = state.Assembly?.Investiture,
                    UpperInvestiture = state.Assembly?.UpperInvestiture,
                    Censure = order.Charter?.Articles?.Ministry?.AnnualCensure == true ? state.Assembly?.Censure : null,
                    AppointedOn = state.Assembly?.AppointedOn
                };
            }
            else if (!executive && order.Charter?.Representation?.Premier != null)
                chamber = PremierCalendar.Concurrent(state, chamber, date, "constitutional_poll");
            else if (!executive)
            {
                var majority = size / 2 + 1;
                var ranks = ranked.Select(p => p.Id).ToArray();
                var rounds = order.Charter?.Articles?.Formation;
                var sponsor = CabinetFormation.FirstNominee(rounds, electorate, ranks, order.SuppressedParty);
                var negotiation = PoliticalBallots.Negotiate(electorate, chamber, ranks, majority,
                    order.Charter?.Procedure.Investiture ?? InvestitureRule.Absolute, requiredLeader: sponsor);
                var cabinet = negotiation.Cabinet;
                var premier = negotiation.Supported(majority, order.Charter) ? parties.First(p => p.Id == cabinet[0]) : null;
                var first = order.PartyTerms == 0;
                var support = negotiation.Confidence;
                // The first convention invests its own cabinet. Subsequent
                // elections leave a caretaker until negotiations are complete.
                if (premier == null && rounds != null)
                {
                    chamber = CabinetFormation.Begin(chamber, rounds, date,
                        ElectionCalendar.EventId(date, "constitutional_poll", state.Id), true);
                }
                else if (premier == null)
                {
                    chamber = chamber with
                    {
                        Caretaker = true,
                        Cabinet = [],
                        ConfidenceLostOn = date,
                        Pending = CaretakerMandate.Appointment(date.AddDays(negotiation.Delay),
                            ElectionCalendar.EventId(date, "constitutional_poll", state.Id))
                    };
                }
                else if (first || settlement == null)
                {
                    chamber = chamber with { Cabinet = cabinet, Confidence = support, Investiture = negotiation.Ballot(date) };
                    var retain = premier.Id == order.GoverningParty;
                    order = order with { GoverningParty = premier.Id, PartyTerms = retain ? order.PartyTerms + 1 : 1 };
                    result = result with
                    {
                        NationalOffice = new(null, retain ? state.NationalOffice?.InOfficeSince ?? date : date, premier.Name),
                        GovernmentTerm = state.GovernmentTerm + 1
                    };
                }
                else
                {
                    var appointed = date.AddDays(negotiation.Delay);
                    chamber = chamber with
                    {
                        Caretaker = true,
                        Cabinet = [],
                        Pending = new(appointed, cabinet,
                        new(null, premier.Id, premier.Name), support is { } agreement ? agreement with { EffectiveOn = appointed } : null,
                            ElectionCalendar.EventId(date, "constitutional_poll", state.Id))
                        { Negotiated = true, Division = negotiation.Ballot(appointed) }
                    };
                }
                if (!first && chamber.Pending != null)
                    chamber = CaretakerMandate.AfterElection(chamber, state.Assembly, date, order.Charter);
            }
            var renewed = ElectionCycle.Renew(state.ElectionCycle, date, years, provisional);
            if (!provisional && order.Charter?.Representation?.Renewal == null &&
                (rules.UpperSeats > 0 || life.Senate != null))
            {
                var senate = ConcurrentSenate(ballots, rules.UpperSeats);
                var history = electorate.History;
                if (senate != null)
                {
                    var first = senate.MaxBy(s => s.Value).Key;
                    var label = parties.FirstOrDefault(p => p.Id == first)?.Name;
                    var record = new PoliticalRecord(date, "Upper chamber", $"{rules.UpperSeats} seats renewed · {label}");
                    history = [.. history.TakeLast(23), record];
                }
                result = result with { Politics = electorate with { Senate = senate, History = history } };
            }
            result = result with
            {
                LegislativeWinner = provisional ? null : new(null, winner.Id, winner.Name),
                Assembly = chamber,
                ElectionCycle = renewed,
                NextElection = renewed.OrdinaryPoll ?? ElectionCalendar.AddYears(date, years)
            };
            if (state.ElectionCycle?.SuspendedOn is { } suspension)
                events?.Add(new(ElectionCalendar.EventId(date, "legislature_replaced", state.Id),
                    "legislature_replaced", date, state.Id, null, "Replacement legislature elected",
                    "An election ended the suspension.", ElectionCalendar.EventId(suspension, "legislature_suspended", state.Id)));
            var cause = state.ElectionCycle?.RerunOrderedOn is { } rerun
                ? ElectionCalendar.EventId(rerun, "poll_annulled", state.Id)
                : state.ElectionCycle?.EarlyElectionCalledOn is { } called
                    ? ElectionCalendar.EventId(called, "early_election_called", state.Id) : null;
            events?.Add(new(ElectionCalendar.EventId(date, "constitutional_poll", state.Id),
                "constitutional_poll", date, state.Id, null,
                provisional ? "Provisional legislative result" : "Parliamentary election", "Election under the current constitution", cause));
        }
        return result with { Institutions = state.Institutions! with { Government = order } };
    }

    internal static CountryState Advance(CountryState state, CountryDefinition definition, RegimeState order,
        DateOnly date, ImmutableArray<WorldEvent>.Builder? events, int seed)
    {
        if (!order.PermitsElections() || date == DateOnly.MaxValue) return state;
        state = CivicContinuity.Review(state, definition, date, events);
        if (state.Assembly?.Formation?.Due == date)
            state = CabinetFormation.Advance(state, definition, date, seed, events);
        if (state.Assembly?.Pending is { } pending && pending.Date == date && state.NextElection != date &&
            (pending.Presidential == null || order.Presidency?.Next != date))
        {
            var term = state.GovernmentTerm;
            state = AssemblyCalendar.Appoint(state, definition, date, events);
            if (state.GovernmentTerm != term)
            {
                AssemblyCalendar.AnnounceConfidence(state, definition, date, events);
                if (order.Charter?.Executive != ExecutiveModel.Presidential)
                {
                    var id = pending.Caretaker ? null : pending.Nominee.PartyId;
                    order = order with { GoverningParty = id, PartyTerms = order.GoverningParty == id ? order.PartyTerms + 1 : 1 };
                    state = state with
                    {
                        NationalOffice = new(null, date, pending.Nominee.Party),
                        Institutions = state.Institutions! with { Government = order }
                    };
                }
            }
        }
        var review = date == state.NextElection && state.ElectionCycle is not
            ({ RerunOrderedOn: not null } or { SuspendedOn: not null }) &&
            CivicContinuity.ReviewPoll(state, definition, date, seed);
        var elected = Hold(state, order, date, events, review);
        return order.Charter?.Articles?.Ministry != null
            ? PresidentialMinistry.Reconsider(state, elected, definition, date, events)
            : PremierCalendar.Advance(elected, definition, date, events);
    }
}
