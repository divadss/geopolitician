using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class CabinetSurvival
{
    internal static bool ParliamentChooses(CountryState c, ConstitutionalRules? rules) =>
        rules is { Executive: ExecutiveModel.Parliamentary or ExecutiveModel.Dual } &&
        rules.Representation?.Premier == null && c.Institutions?.Government is not
            ({ Suspended: true } or { Level: RegimeState.Closed } or { NewConstitution: true, PartyTerms: 0 }) &&
        c.Assembly is
        {
            Caretaker: false, Constituent: false, Provisional: false, Pending: null,
            Premier: null, ConfidenceLostOn: null, Cabinet.Count: > 0
        } &&
        c.ElectionCycle is { EarlyElectionCalledOn: null, ReviewOn: null, RerunOrderedOn: null, SuspendedOn: null };

    // The caucus can challenge a party leader between scheduled conventions.
    // Success is decided separately by the delegates and then by the chamber.
    internal static double Challenge(PoliticalParty party, double approval, double opposition, double reputation,
        double scandal, int disputes, int months, bool leadershipVote)
    {
        if (months < 6) return 0;
        var loss = Math.Clamp((party.Base - party.Poll) / Math.Max(5, party.Base), 0, 1);
        var fatigue = Math.Clamp((months - 12) / 36d, 0, 1);
        var support = Math.Max(0, 52 - approval) + Math.Max(0, 52 - reputation);
        var caucus = Math.Max(0, 72 - party.Cohesion) + Math.Max(0, opposition - 30);
        return Math.Clamp((.004 + .009 * fatigue + .024 * loss + .0007 * support + .0005 * caucus +
            .012 * Math.Min(4, disputes) + .11 * scandal) * (leadershipVote ? 1.6 : 1), 0, .35);
    }

    internal static PoliticalParty? Member(ImmutableArray<PoliticalParty> parties, string id)
    {
        foreach (var party in parties)
            if (party.Id == id) return party;
        return null;
    }

    private static int Months(DateOnly since, DateOnly date) =>
        Math.Max(0, (date.Year - since.Year) * 12 + date.Month - since.Month);

    // Time in this coalition, not the age of the largest partner's cabinet.
    // A change in the agreement alone does not reset seniority. Cabinet history
    // is bounded, so an uninterrupted membership can fall back to the term.
    internal static int MembershipMonths(PartySystem? history, LegislativeTerm pact, string party, DateOnly date)
    {
        if (history?.Cabinets is not { Count: > 0 } cabinets) return pact.Months;
        var since = date;
        for (var i = cabinets.Count - 1; i >= 0; i--)
        {
            var record = cabinets[i];
            if (record.Term != pact.Term) break;
            if (!record.Parties.Contains(party)) return Math.Min(pact.Months, 1 + Months(since, date));
            since = record.Since;
        }
        return pact.Months;
    }

    private static int MonthsOutside(PartySystem? history, int term, string party, DateOnly date)
    {
        if (history?.Cabinets is not { Count: > 0 } cabinets) return int.MaxValue;
        var since = date;
        for (var i = cabinets.Count - 1; i >= 0; i--)
        {
            var record = cabinets[i];
            if (record.Term != term) break;
            if (record.Parties.Contains(party)) return Months(since, date);
            since = record.Since;
            if (Months(since, date) >= 6) break;
        }
        return int.MaxValue;
    }

    internal static PoliticalParty? UnityPartner(AssemblyState chamber, ImmutableArray<PoliticalParty> parties,
        PartySystem? history, int term, DateOnly date, string? suppressed, double danger)
    {
        if (chamber.Cabinet is not { Count: > 0 } members ||
            Member(parties, members[0]) is not { Admitted: true } lead ||
            lead.Id == suppressed) return null;
        PoliticalParty? best = null;
        var score = 0d;
        foreach (var party in parties)
        {
            if (!party.Admitted || party.Id == suppressed || members.Contains(party.Id) ||
                chamber.Seats.GetValueOrDefault(party.Id) <= 0) continue;
            var outside = MonthsOutside(history, term, party.Id, date);
            if (outside < 2) continue;
            var trust = history?.Trust(lead.Id, party.Id) ?? 50;
            var affinity = trust - .8 * lead.Program.Distance(party.Program) +
                (ElectoralAlliances.Allied(lead, party) ? 10 : 0) + 22 * danger;
            // A recent withdrawal is a real obstacle to a renewed pact.
            var willingness = affinity - 30 - 7 * Math.Max(0, 6 - outside);
            if (trust < 25 || willingness <= 0) continue;
            var value = chamber.Seats[party.Id] * (1 + party.Cohesion / 100) * Math.Min(1, willingness / 25);
            if (value > score || value == score && string.CompareOrdinal(party.Id, best?.Id) < 0)
            {
                best = party;
                score = value;
            }
        }
        return best;
    }

    // A coalition partner can gain by distancing itself from a larger party,
    // even if the legislature regularly passes the agreed programme.
    internal static double Withdrawal(PoliticalParty member, PoliticalParty lead, int held, int total,
        double trust, double pressure, int months, int untilPoll, bool pivotal)
    {
        if (total <= 0) return 0;
        if (held <= 0 || !member.Admitted) return 1;
        if (months < 4) return 0;
        var voteLoss = Math.Clamp((member.Base - member.Poll) / Math.Max(4, member.Base), 0, 1);
        var competition = Math.Min(1, (member.Organization?.Opposition ?? 30) / 65);
        var constraint = .5 + .5 * (1 - member.Cohesion / 100);
        var gap = Math.Clamp(member.Program.Distance(lead.Program) / 30, 0, 1);
        var fatigue = Math.Clamp((months - 9) / 30d, 0, 1);
        var pressureRisk = Math.Max(0, pressure - 8) / 650;
        var ordinary = .0015 + .0045 * competition + .0035 * gap + .003 * fatigue +
            .008 * voteLoss + .0003 * Math.Max(0, 58 - trust);
        if (untilPoll <= 220) ordinary *= 1.45;
        if (pivotal) ordinary *= 1.2;
        if (ElectoralAlliances.Allied(member, lead)) ordinary *= .45;
        return Math.Clamp(ordinary * constraint + pressureRisk, 0, .35);
    }

    // Compare opinion polls with ballots cast, not the seat bonus of a
    // plurality system. Opening chambers can predate our regional returns.
    internal static double PollingGain(AssemblyState chamber, IReadOnlyList<string> caucus,
        ImmutableArray<PoliticalParty> parties, int contested, int seats, AssemblyDefinition? profile = null)
    {
        double support = 0;
        double baseline = 0;
        var observed = 0;
        foreach (var party in parties)
        {
            if (!caucus.Contains(party.Id)) continue;
            support += party.Poll;
            baseline += party.Base;
            observed++;
        }
        if (observed != caucus.Count) return 0;
        long cast = 0;
        long won = 0;
        foreach (var district in chamber.Ballots ?? [])
        {
            var votes = district.ListVotes is { Count: > 0 } list ? list : district.Votes;
            foreach (var (party, count) in votes)
            {
                // Polls cover party lists. Independents in the recorded
                // local first preferences are outside that denominator.
                // Keep votes for real parties that have since dissolved.
                if (profile?.Parties.GetValueOrDefault(party)?.Unaffiliated == true) continue;
                cast += count;
                if (caucus.Contains(party)) won += count;
            }
        }
        if (cast > 0 && won > 0) return support - 100d * won / cast;
        return support - (baseline > 0 ? baseline : 100d * seats / Math.Max(1, contested));
    }

    internal static bool CanAppoint(CountryState state, CountryDefinition definition, AssemblyState seats,
        CabinetAppointment proposal)
    {
        var order = state.Institutions?.Government;
        if (state.Politics is not { } life || proposal.Parties.Count == 0 || proposal.Parties[0] != proposal.Nominee.PartyId ||
            seats is { Provisional: true } or { Constituent: true } || order?.Suspended == true ||
            state.ElectionCycle is { ReviewOn: not null } or { RerunOrderedOn: not null } or { SuspendedOn: not null })
            return false;
        var rules = order?.Charter ?? (order?.NewConstitution == true ? null : definition.Charter);
        if (rules is { Confidence: false } ||
            proposal.LeadershipChange && rules?.Representation?.Premier != null) return false;

        var pledged = 0;
        var verified = new HashSet<string>(StringComparer.Ordinal);
        bool Admitted(string id, bool backs)
        {
            if (!verified.Add(id)) return false;
            if (id == order?.SuppressedParty || !seats.Seats.TryGetValue(id, out var count) || count <= 0) return false;
            foreach (var party in life.Parties)
            {
                if (party.Id != id) continue;
                if (!party.Admitted) return false;
                if (backs) pledged += count;
                return true;
            }
            return false;
        }
        foreach (var id in proposal.Parties)
            if (!Admitted(id, true)) return false;
        if (proposal.Confidence is { } pact)
            foreach (var id in pact.Parties)
                if (!Admitted(id, pact.Backs(id, proposal.Date))) return false;
        var required = rules?.Procedure.Investiture ?? InvestitureRule.Absolute;
        if (proposal.Division is not { } vote) return !required.RequiresVote();
        var expected = seats.Division(0);
        if (vote.On != proposal.Date || vote.Votes.Total != expected.Total || vote.Votes.Vacancies != expected.Vacancies ||
            vote.Votes.Yes > pledged + PoliticalBallots.IndependentSeats(definition.Assembly, seats)) return false;
        if (rules?.Procedure.Constructive == true && seats.ConfidenceLostOn > seats.Election && !seats.Caretaker)
            required = InvestitureRule.Absolute;
        return vote.Rule == required && vote.Votes.Approves(required, vote.SecondBallot);
    }

    internal static CabinetAppointment? Replacement(CountryState c, ConstitutionalRules? rules,
        ImmutableArray<PoliticalParty> parties, AssemblyState house, DateOnly date)
    {
        if (!ParliamentChooses(c, rules) || c.Politics == null || c.NextElection.DayNumber - date.DayNumber < 45 ||
            house.Cabinet is not { Count: > 0 } members || house.Pending != null || house.Caretaker || house.ConfidenceLostOn != null)
            return null;
        var nominee = parties.FirstOrDefault(p => p.Id == members[0]);
        if (nominee is not { Admitted: true, Organization.Congress: { } vote } ||
            vote.Held != date || vote.Winner == "Incumbent" || c.Institutions?.Government?.SuppressedParty == nominee.Id ||
            house.Seats.GetValueOrDefault(nominee.Id) == 0) return null;
        var support = 0;
        var abstain = 0;
        var rule = rules!.Procedure.Investiture;
        foreach (var p in parties)
        {
            if (!p.Admitted) continue;
            var count = house.Seats.GetValueOrDefault(p.Id);
            if (count == 0) continue;
            if (c.Institutions?.Government?.SuppressedParty == p.Id) continue;
            var trust = c.Politics.PartiesDetail?.Trust(nominee.Id, p.Id) ?? 50;
            var allied = members.Contains(p.Id) || house.Confidence?.Backs(p.Id, date) == true;
            if (p.Id == nominee.Id || allied && trust >= 35 && !PoliticalDirection.Incompatible(nominee, p))
                support += count;
            else if (rule != InvestitureRule.Absolute && (trust >= 50 && !PoliticalDirection.Incompatible(nominee, p) ||
                     house.Confidence is { AbstainOnly: true } agreement && agreement.Active(date) && agreement.Parties.Contains(p.Id)))
                abstain += count;
        }
        var division = house.Division(support, abstain);
        if (!division.Approves(rule, second: true)) return null;
        var second = rule == InvestitureRule.SecondBallot && !division.Approves(rule);
        var delay = rules.Representation?.LeadershipVote == true ? 3 : 5 + Math.Min(12, 2 * members.Count);
        var dateOfOffice = date.AddDays(delay + (second ? 2 : 0));
        return new(dateOfOffice, members, new(nominee.Leader.Name, nominee.Id, nominee.Name), house.Confidence)
        {
            LeadershipChange = true,
            Negotiated = true,
            Division = rule.RequiresVote() ? new(dateOfOffice, rule, division, second) : null
        };
    }
}
