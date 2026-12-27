using WorldSim.Core;

namespace WorldSim.Simulation;

internal readonly record struct CabinetOffer(string[] Cabinet, ConfidenceAgreement? Confidence,
    int Delay, int Votes, int Abstentions, bool Tolerated)
{
    internal ConfidenceDivision Division { get; init; }
    internal InvestitureRule Rule { get; init; }
    internal bool SecondBallot => Rule == InvestitureRule.SecondBallot && !Division.Approves(Rule);

    internal InvestitureResult? Ballot(DateOnly date) => !Rule.RequiresVote() || Cabinet.Length == 0
        ? null : new(date, Rule, Division, SecondBallot);

    internal bool Supported(int majority, ConstitutionalRules? rules, bool replacing = false)
    {
        if (Cabinet.Length == 0) return false;
        if (Votes >= majority) return true;
        if (replacing && !LegislativeConsent.CanReplace(rules, false, Tolerated)) return false;
        var required = rules?.Procedure.Investiture ?? InvestitureRule.Absolute;
        return Tolerated && Division.Approves(required, SecondBallot);
    }

    internal static CabinetOffer Failed => new([], null, 42, 0, 0, false);
}

internal static partial class PoliticalBallots
{
    // An unaffiliated seat can vote on investiture without becoming a member
    // of the coalition or promising to back the entire programme.
    internal static int IndependentSeats(AssemblyDefinition? profile, AssemblyState house) =>
        profile == null ? 0 : house.Seats.Where(x => !Vacant(x.Key) &&
            profile.Parties.GetValueOrDefault(x.Key)?.Unaffiliated == true).Sum(x => x.Value);

    internal static CabinetOffer Negotiate(PoliticalLife life, AssemblyState chamber, string[] ranked, int majority,
        InvestitureRule rule = InvestitureRule.Absolute, int independents = 0, string? requiredLeader = null)
    {
        if (ranked.Length == 0) return CabinetOffer.Failed;
        var parties = life.Parties.ToDictionary(p => p.Id, StringComparer.Ordinal);
        var eligible = ranked.Where(id => parties.TryGetValue(id, out var p) && p.Admitted &&
            chamber.Seats.GetValueOrDefault(id) > 0).Distinct(StringComparer.Ordinal).ToArray();
        var count = eligible.Length;
        if (count == 0 || requiredLeader != null && !eligible.Contains(requiredLeader)) return CabinetOffer.Failed;
        var standard = chamber.Division(0);
        var total = standard.Present;
        var negative = rule is InvestitureRule.NoInitialVote or InvestitureRule.NoMajorityAgainst;
        var conventional = rule == InvestitureRule.Convention;
        CabinetOffer Offer(string[] cabinet, ConfidenceAgreement? pact, int delay, int yes, int abstain = 0, int absent = 0)
        {
            var extra = rule == InvestitureRule.SecondBallot && yes < majority ? 2 : 0;
            return new(cabinet, pact, delay + extra, yes, abstain, yes < majority)
            {
                Division = standard with { Yes = yes, Abstain = abstain, Absent = absent },
                Rule = rule
            };
        }
        var prior = chamber.Cabinet;
        var details = life.PartiesDetail;
        var election = chamber.Election.DayNumber >= life.AsOf.DayNumber - 1;
        var caretaker = chamber.Caretaker || chamber.ConfidenceLostOn != null;
        var disputes = caretaker ? 0 : details?.Pact.Disputes ?? 0;
        var majorityParty = eligible.FirstOrDefault(id => chamber.Seats[id] >= majority);
        if (majorityParty != null && requiredLeader != null && requiredLeader != majorityParty)
            return CabinetOffer.Failed;
        if (election && !chamber.Provisional && chamber.ConfidenceLostOn != chamber.Election &&
            Partners(life, chamber, eligible, parties, majorityParty, majority, caretaker, out var pledged) is { } ticket)
        {
            if (requiredLeader != null && requiredLeader != ticket[0])
            {
                var place = Array.IndexOf(ticket, requiredLeader);
                if (place < 0) return CabinetOffer.Failed;
                (ticket[place], ticket[0]) = (ticket[0], ticket[place]);
            }
            var continuing = !caretaker && prior != null && prior.Count == ticket.Length && ticket.All(prior.Contains);
            var prompt = life.System.Method is "Plurality" or "Alternative vote";
            var days = prompt ? (continuing ? 2 : 5) : (continuing ? 7 : 12) + 2 * ticket.Length +
                Math.Min(8, disputes * 2) + (int)Math.Round((100 - life.Trust) / 10);
            return Offer(ticket, null, days, pledged);
        }
        if (majorityParty != null)
        {
            var continuity = !caretaker && prior is { Count: 1 } && prior[0] == majorityParty;
            var swiftTransfer = life.System.Method is "Plurality" or "Alternative vote";
            var delay = swiftTransfer ? continuity ? 1 : 3 :
                (continuity ? 5 : 10) + Math.Min(12, count) + (int)Math.Round((100 - life.Trust) / 10);
            return Offer([majorityParty], null, delay, chamber.Seats[majorityParty]);
        }

        // Resolve each pair once. The repeated formateur trials below only
        // access compact local arrays, including after a long party history.
        var index = new Dictionary<string, int>(count, StringComparer.Ordinal);
        var caucus = new PoliticalParty[count];
        var seats = new int[count];
        var incumbent = new bool[count];
        var support = new int[count];
        int assigned = 0;
        double concentration = 0;
        for (var i = 0; i < count; i++)
        {
            var id = eligible[i];
            index.Add(id, i);
            caucus[i] = parties[id];
            seats[i] = chamber.Seats[id];
            assigned += seats[i];
            concentration += (double)seats[i] * seats[i];
            incumbent[i] = !caretaker && prior?.Contains(id) == true;
        }
        independents = Math.Clamp(independents, 0, Math.Max(0, total - assigned));
        var ties = new PartyTie?[count * count];
        foreach (var tie in details?.Relations ?? [])
            if (index.TryGetValue(tie.A, out var a) && index.TryGetValue(tie.B, out var b))
                ties[a * count + b] = ties[b * count + a] = tie;
        var gaps = new double[count * count];
        var obstruction = Math.Clamp(1 - life.Trust / 100, 0, 1);
        for (var i = 0; i < count; i++)
        {
            var p = caucus[i];
            support[i] = (int)Math.Round(independents * Math.Clamp(.24 + .003 * p.Credibility +
                .002 * life.Trust + .002 * p.Cohesion - .06 * obstruction, .25, .8));
            for (var j = i + 1; j < count; j++)
            {
                var other = caucus[j];
                var tie = ties[i * count + j];
                var trust = tie?.Trust ?? (details == null ? life.Trust : 50);
                var cooperation = incumbent[i] && incumbent[j] && trust >= 25;
                var allied = ElectoralAlliances.Allied(p, other);
                double distance;
                if (PoliticalDirection.Incompatible(p, other) ||
                    Math.Abs(p.Program.Liberties - other.Program.Liberties) > 42) distance = 100;
                else distance = Math.Max(0, p.Program.Distance(other.Program) + (50 - trust) / 4 +
                    (tie?.Rivalry ?? 0) * .24 - (allied ? 7 : 0) -
                    (cooperation ? Math.Clamp(7 - 2 * disputes, -6, 7) : 0));
                gaps[i * count + j] = gaps[j * count + i] = distance;
            }
        }

        // Search all lead/first partner pairs. Incompatible members can veto
        // one another. A failed trial must never install the plurality by default.
        var best = double.MaxValue;
        var answer = CabinetOffer.Failed;
        var active = new int[count];
        var nearest = new double[count];
        var options = new int[count - 1];
        var assurances = details == null || rule == InvestitureRule.Absolute ? null : new int[count];
        var burden = Math.Min(14, (count - 2) * 2);
        // The inverse Herfindahl index avoids treating the appearance
        // of a single deputy as a whole additional negotiating bloc.
        var fragmentation = Math.Max(0, (double)assigned * assigned / concentration - 3);
        var consultations = Math.Min(260, 3.5 * fragmentation * fragmentation);
        // Tolerance can still be viable, but repeating an arrangement
        // without votes for a pending budget has a cost. Keep this signal
        // through a caretaker interval, even when ministers have left office.
        var supplyRisk = details?.Pact is { Budget: "Provisional" } appropriation
            ? 5 + Math.Min(8, 2 * appropriation.Disputes) : 0;
        var tolerance = (negative ? 5 : conventional ? 9 : 15) + supplyRisk;
        var outsideCost = (negative ? 10 : conventional ? 13 : 18) + supplyRisk / 2;
        for (int lead = 0; lead < count; lead++)
        {
            if (requiredLeader != null && eligible[lead] != requiredLeader) continue;
            var n = 0;
            for (var i = 0; i < count; i++)
            {
                if (i == lead || requiredLeader == null && seats[i] > seats[lead]) continue;
                var gap = gaps[lead * count + i];
                if (gap > 33) continue;
                nearest[i] = gap - .025 * seats[i];
                var pos = n++;
                while (pos > 0 && nearest[options[pos - 1]] > nearest[i])
                {
                    options[pos] = options[pos - 1];
                    pos--;
                }
                options[pos] = i;
            }
            var electorate = seats[lead] + support[lead];
            if (electorate >= majority)
            {
                var score = 11 + 12d * (majority - seats[lead]) / majority;
                if (score < best)
                {
                    best = score;
                    answer = Offer([eligible[lead]], null, 18 + burden, electorate);
                }
                continue;
            }
            for (var first = 0; first < Math.Max(1, n); first++)
            {
                var members = 1;
                active[0] = lead;
                var votes = electorate;
                double cost = 0;
                for (var step = -1; step <= n; step++)
                {
                    if (step == first) continue;
                    if (rule != InvestitureRule.Absolute && (members > 1 || first == 0) &&
                        votes * 5 >= majority * 3 && votes < majority)
                    {
                        var abstentions = 0;
                        var absent = 0;
                        var committed = 0;
                        for (var i = 0; i < count; i++)
                        {
                            if (active.AsSpan(0, members).Contains(i)) continue;
                            var difference = 0d;
                            for (var j = 0; j < members; j++)
                                difference = Math.Max(difference, gaps[active[j] * count + i]);
                            if (difference > (negative ? 30 : 22)) continue;
                            // One abstention does not bind subsequent votes.
                            // A working relationship can support a longer pact.
                            if (assurances != null && ties[lead * count + i] is { Trust: >= 55, Rivalry: < 35 })
                                assurances[committed++] = i;
                            // In a vote of those present, some sympathetic
                            // opposition MPs can leave rather than endorse.
                            var leave = rule is InvestitureRule.Present or InvestitureRule.TwoFifths
                                ? (int)Math.Round(seats[i] * Math.Clamp(.22 - .009 * difference, 0, .22)) : 0;
                            absent += leave;
                            abstentions += seats[i] - leave;
                        }
                        var vote = standard with { Yes = votes, Abstain = abstentions, Absent = absent };
                        if (vote.Approves(rule, second: true))
                        {
                            var score = cost + tolerance + (12d + supplyRisk) * (majority - votes) / majority -
                                10d * seats[lead] / majority;
                            if (score < best)
                            {
                                best = score;
                                ConfidenceAgreement? pact = null;
                                if (committed > 0)
                                {
                                    var partners = new string[committed];
                                    for (var j = 0; j < committed; j++) partners[j] = eligible[assurances![j]];
                                    pact = new(partners, "Negotiated tolerance") { AbstainOnly = true };
                                }
                                answer = Offer(Names(members), pact, Days(members, cost, true), votes, abstentions, absent);
                            }
                        }
                    }
                    if (n == 0 || step == n) break;
                    var next = options[step < 0 ? first : step];
                    var gap = 0d;
                    for (int j = 0; j < members; j++) gap = Math.Max(gap, gaps[active[j] * count + next]);
                    if (gap > 33) continue;
                    if (gap > 29 && votes + seats[next] < majority) continue;
                    cost += gap + 3;
                    votes += seats[next];
                    if (votes < majority)
                    {
                        active[members++] = next;
                        continue;
                    }
                    var outside = gap > outsideCost && !ElectoralAlliances.Allied(caucus[lead], caucus[next]);
                    var price = cost + 10d * (votes - majority) / majority - 12d * seats[lead] / majority;
                    if (price < best)
                    {
                        best = price;
                        active[members] = next;
                        answer = Offer(Names(outside ? members : members + 1),
                            outside ? new([eligible[next]], "Negotiated parliamentary support") : null,
                            Days(members + 1, cost, outside), votes);
                    }
                    break;
                }
            }
        }
        return answer;

        string[] Names(int length)
        {
            var names = new string[length];
            for (var i = 0; i < length; i++) names[i] = eligible[active[i]];
            return names;
        }

        int Days(int members, double cost, bool outside)
        {
            var continuing = !caretaker && prior?.Count == members;
            for (int i = 0; continuing && i < members; i++) continuing &= incumbent[active[i]];
            // A named formateur can negotiate portfolios in parallel.
            // There is no contest over who leads the cabinet. A distant or
            // exceptionally wide coalition may still miss its legal deadline.
            if (requiredLeader != null)
            {
                var focused = 4 + 2 * members + .26 * cost + (outside ? 4 : 0) +
                    Math.Min(8, disputes * 2) + 6 * obstruction + Math.Min(6, fragmentation);
                return Math.Max(5, (int)Math.Round(focused * (continuing ? .76 : 1)));
            }
            var delay = 4 + 5 * members + burden + 1.15 * cost + (outside ? 7 : 0) +
                Math.Min(24, disputes * 4) + 10 * obstruction;
            // Contested leadership, previous failed pacts and fragmentation
            // can require several rounds of consultations after an election.
            // A continuing coalition usually needs only a programme update.
            if (election)
            {
                var disputedLead = count > 1 && Math.Abs(seats[0] - seats[1]) * 20 < assigned;
                delay += consultations * (continuing ? .33 : 1 + obstruction) +
                    (disputedLead && !continuing ? 6 : 0);
            }
            else delay *= .74;
            if (continuing) delay *= .75;
            return Math.Clamp((int)Math.Round(delay), 5, 540);
        }
    }
}
