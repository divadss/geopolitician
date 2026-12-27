using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal static partial class PresidentialMinistry
{
    internal static bool Active(CountryState c, DateOnly on) =>
        c.Institutions is { HasState: true, Government: { Suspended: false, Level: not RegimeState.Closed } } &&
        c.Assembly is { Provisional: false, Constituent: false, Premier: null, Nomination: null, Formation: null } &&
        c.ElectionCycle is { ReviewOn: null, RerunOrderedOn: null, SuspendedOn: null, EarlyElectionCalledOn: null } &&
        c.NextElection > on && on != DateOnly.MaxValue;

    internal static CountryState Reconsider(CountryState previous, CountryState c, CountryDefinition definition,
        DateOnly on, ImmutableArray<WorldEvent>.Builder? events)
    {
        if (c.Institutions?.Government?.Charter?.Articles?.Ministry is not { } law ||
            c.Politics is not { } life || !Active(c, on)) return c;
        var chamber = c.Assembly!;
        var order = c.Institutions!.Government!;
        var inauguration = order is { NewConstitution: true, Presidency: { Acting: false } elected }
                && previous.Institutions?.Government?.Presidency != elected ||
            c.ExecutiveCycle?.Officeholder is { Acting: false } holder &&
            (holder.TermStarted == on && previous.ExecutiveCycle?.Officeholder != holder ||
             previous.ExecutiveCycle?.PendingTransition?.Inauguration == on && c.ExecutiveCycle.PendingTransition == null);
        var poll = chamber.Election == on && previous.Assembly?.Election != on ||
            previous.Assembly is { Provisional: true } provisional && provisional.Election == chamber.Election &&
            !chamber.Provisional;
        var first = order.NewConstitution && previous.Institutions?.Government?.PartyTerms == 0;
        var changed = law.Dismissible && InstitutionalReview.President(previous, previous.Institutions?.Government) !=
            InstitutionalReview.President(c, order);
        var pending = previous.Assembly?.Pending?.Presidential;
        if (!(inauguration && (law.OnPresidency || changed || chamber.Pending?.Presidential != null) ||
            poll && (first || law.OnLegislature || pending != null || chamber.Caretaker ||
                previous.Assembly == null || PoliticalBallots.Occupied(previous.Assembly) == 0))) return c;

        var cause = events?.LastOrDefault(e => e.CountryId == c.Id && e.Date == on && e.Type is
            "executive_inauguration" or "constitutional_presidency" or "constitutional_poll" or "general_election"
                or "poll_confirmed" or "legislature_confirmed")?.Id;
        return c with
        {
            Assembly = Propose(c, definition, life, chamber, law, on, cause, events)
        };
    }

    private static AssemblyState ApprovingChamber(AssemblyState chamber, PoliticalLife life, MinistryLaw law) =>
        law.Chambers == MinistryChambers.Upper && life.Senate != null
            ? chamber with { Seats = life.Senate } : chamber;

    private static bool Eligible(CountryState c, CountryDefinition definition, AssemblyState seats,
        PoliticalParty party) => party.Admitted && party.Id != c.Institutions?.Government?.SuppressedParty &&
        seats.Seats.GetValueOrDefault(party.Id) > 0 && !AssemblyState.Vacant(party.Id) &&
        definition.Assembly?.Parties.GetValueOrDefault(party.Id)?.Unaffiliated != true;

    private static PoliticalParty? Candidate(CountryState c, CountryDefinition definition,
        PoliticalLife life, AssemblyState seats, MinistryLaw law, string? sponsor, string? prior, bool opposition)
    {
        seats = ApprovingChamber(seats, life, law);
        var head = sponsor == null ? null : CabinetSurvival.Member(life.Parties, sponsor);
        var size = Math.Max(1, PoliticalBallots.Occupied(seats));
        PoliticalParty? best = null;
        var highest = double.MinValue;
        foreach (var party in life.Parties)
        {
            if (!Eligible(c, definition, seats, party) ||
                opposition && (seats.Cabinet?.Contains(party.Id) == true || party.Id == sponsor)) continue;
            var strength = seats.Seats[party.Id] / (double)size;
            if (law.MajorityNominee && strength > .5) return party;
            var affinity = head == null || opposition ? 0 :
                head.Id == party.Id ? 34 :
                (life.PartiesDetail?.Trust(head.Id, party.Id) ?? 50) * .28 - head.Program.Distance(party.Program);
            // After a rejection the next consultation puts more weight on
            // a viable parliamentary majority than on presidential affinity.
            var score = (law.MajorityNominee || prior != null ? 100 : 55) * strength +
                .12 * party.Credibility + .06 * party.Cohesion + (prior == null ? affinity : .25 * affinity) -
                (prior == party.Id ? 46 : 0);
            if (score > highest || score == highest && string.CompareOrdinal(party.Id, best?.Id) < 0)
            {
                highest = score;
                best = party;
            }
        }
        return best;
    }

    internal static AssemblyState Propose(CountryState c, CountryDefinition definition, PoliticalLife life,
        AssemblyState chamber, MinistryLaw law, DateOnly on, string? cause, ImmutableArray<WorldEvent>.Builder? events,
        int refusals = 0, string? prior = null, PoliticalParty? successor = null)
    {
        var sponsor = InstitutionalReview.President(c, c.Institutions!.Government);
        var candidate = successor ?? Candidate(c, definition, life, chamber, law, sponsor, prior, false);
        if (refusals > 0 && candidate != null && law.Chambers != MinistryChambers.Upper && successor == null &&
            !(law.MajorityNominee && 2 * chamber.Seats[candidate.Id] > PoliticalBallots.Occupied(chamber)))
        {
            // Search the current chamber for a credible counterproposal. The
            // parties still have to secure its votes on the day of appointment.
            var rules = c.Institutions.Government!.Charter!;
            var majority = PoliticalBallots.Occupied(chamber) / 2 + 1;
            var alternative = PoliticalBallots.Negotiate(life, chamber, Ranked(c, definition, life, chamber),
                majority, rules.Procedure.Investiture, PoliticalBallots.IndependentSeats(definition.Assembly, chamber));
            if (alternative.Supported(majority, rules) && alternative.Cabinet[0] != prior)
                candidate = CabinetSurvival.Member(life.Parties, alternative.Cabinet[0]) ?? candidate;
        }
        var outgoing = CaretakerMandate.Continue(chamber, on) with
        {
            Pending = null,
            Caretaker = true,
            Confidence = null
        };
        if (candidate == null || on == DateOnly.MaxValue) return outgoing;
        var wait = successor != null ? 1 : refusals < 3 || law.Refusals > 0 && refusals < law.Refusals
            ? law.NominationDays : Math.Max(law.NominationDays, 42);
        var due = on.AddDays(Math.Min(wait, DateOnly.MaxValue.DayNumber - on.DayNumber));
        if (due >= c.NextElection) return outgoing;
        var key = ElectionCalendar.EventId(on, "cabinet_nomination", c.Id);
        events?.Add(new(key, "cabinet_nomination", on, c.Id, null, "Cabinet nomination",
            successor == null ? "The president nominated a candidate to form the government." :
            "The chamber designated a successor in a constructive vote.", cause));
        return outgoing with
        {
            Pending = new(due, [candidate.Id], new(null, candidate.Id, candidate.Name), CauseId: key)
            {
                Presidential = new(on, sponsor, refusals, successor != null)
            }
        };
    }

    internal static CountryState Decide(CountryState c, CountryDefinition definition, DateOnly on,
        CabinetAppointment proposal, PresidentialNomination nomination, ImmutableArray<WorldEvent>.Builder? events)
    {
        var chamber = c.Assembly! with { Pending = null };
        c = c with { Assembly = chamber };
        var order = c.Institutions?.Government;
        if (order?.Charter is not { Articles.Ministry: { } law } rules || c.Politics is not { } life ||
            !Active(c, on)) return c;
        var requirement = rules.Procedure.Investiture;
        var upperOnly = law.Chambers == MinistryChambers.Upper;
        var upper = upperOnly || law.Chambers == MinistryChambers.Both && (order.NewConstitution ||
            rules.Representation?.Reform?.PreviousUpper != 0 || chamber.Election != definition.Assembly?.Opening.Date);
        if (upper && (life.AsOf < chamber.Election || !Ready(life.Senate)))
        {
            // An unconstituted chamber cannot record either assent or a refusal.
            var review = on.AddDays(Math.Min(31, DateOnly.MaxValue.DayNumber - on.DayNumber));
            return review >= c.NextElection ? c : c with
            {
                Assembly = chamber with { Pending = proposal with { Date = review } }
            };
        }
        var voting = ApprovingChamber(chamber, life, law);
        var leader = CabinetSurvival.Member(life.Parties, proposal.Nominee.PartyId);
        if (leader == null || !Eligible(c, definition, voting, leader) ||
            !nomination.Substitute && nomination.Sponsor != InstitutionalReview.President(c, order))
            return c with
            {
                Assembly = Propose(c, definition, life, chamber, law, on, proposal.CauseId, events,
                nomination.Refusals, proposal.Nominee.PartyId)
            };
        if (nomination.Substitute || !requirement.RequiresVote())
            return Install(c, definition, on, proposal, events);
        var majority = PoliticalBallots.Occupied(voting) / 2 + 1;
        var offer = PoliticalBallots.Negotiate(life, voting, Ranked(c, definition, life, voting),
            majority, requirement, PoliticalBallots.IndependentSeats(definition.Assembly, voting), leader.Id);
        var lower = offer.Supported(majority, rules);
        var other = lower && upper && !upperOnly ? SenateVote(life.Senate!, offer) : (ConfidenceDivision?)null;
        if (lower && (other == null || other.Value.Approves(requirement)))
        {
            var pact = offer.Confidence is { } deal ? deal with { EffectiveOn = on } : null;
            return Install(c, definition, on, proposal with
            {
                Parties = offer.Cabinet,
                Confidence = pact,
                Division = upperOnly ? null : offer.Ballot(on)
            }, events, upperOnly ? offer.Ballot(on) :
                other is { } votes ? new(on, requirement, votes, false) : null);
        }
        var id = ElectionCalendar.EventId(on, "cabinet_formation_failed", c.Id);
        events?.Add(new(id, "cabinet_formation_failed", on, c.Id, null, "Government formation failed",
            "The proposed government could not secure the support of parliament.", proposal.CauseId));
        var rejected = nomination.Refusals + 1;
        if (law.Refusals > 0 && rejected >= law.Refusals &&
            LegislativeConsent.AfterPresidentialRefusals(c, on, rejected))
        {
            var poll = LegislativeConsent.ElectionDate(on, rules);
            if (law.AppointOnRefusal)
                c = Install(c, definition, on, proposal with { CauseId = id }, events);
            else if (law.ActingOnRefusal)
                c = Install(c, definition, on, proposal with { CauseId = id, Caretaker = true }, events);
            events?.Add(new(ElectionCalendar.EventId(on, "early_election_called", c.Id), "early_election_called",
                on, c.Id, null, "Early legislative election called",
                "The constitutional procedure for forming a government was exhausted.", id));
            return c with { NextElection = poll, ElectionCycle = c.ElectionCycle!.Call(on, c.NextElection, rules) };
        }
        return c with
        {
            Assembly = Propose(c, definition, life, chamber, law, on, id, events,
            rejected, leader.Id)
        };
    }

    private static string[] Ranked(CountryState c, CountryDefinition definition, PoliticalLife life,
        AssemblyState chamber) => life.Parties.Where(p => Eligible(c, definition, chamber, p))
            .OrderByDescending(p => chamber.Seats[p.Id]).ThenBy(p => p.Id, StringComparer.Ordinal)
            .Select(p => p.Id).ToArray();

    private static bool Ready(IReadOnlyDictionary<string, int>? senate) =>
        senate?.Any(x => x.Value > 0 && !AssemblyState.Vacant(x.Key)) == true;

    private static ConfidenceDivision SenateVote(IReadOnlyDictionary<string, int> senate, CabinetOffer offer)
    {
        var total = 0;
        var supporters = 0;
        foreach (var (id, seats) in senate)
        {
            if (AssemblyState.Vacant(id)) continue;
            total += seats;
            if (offer.Cabinet.Contains(id) || offer.Confidence?.Parties.Contains(id) == true &&
                !offer.Confidence.AbstainOnly) supporters += seats;
        }
        return new(total, supporters);
    }

    private static CountryState Install(CountryState c, CountryDefinition definition, DateOnly on,
        CabinetAppointment appointment, ImmutableArray<WorldEvent>.Builder? events, InvestitureResult? upper = null)
    {
        var approved = appointment with { Presidential = null };
        var chamber = c.Assembly! with { Pending = approved, AppointedOn = on, UpperInvestiture = upper };
        return AssemblyCalendar.Appoint(c with { Assembly = chamber }, definition, on, events);
    }
}
