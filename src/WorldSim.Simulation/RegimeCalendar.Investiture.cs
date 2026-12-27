using WorldSim.Core;

namespace WorldSim.Simulation;

internal static partial class RegimeCalendar
{
    private sealed partial class ReviewMonth
    {
        private void Investiture()
        {
            var rules = g.Charter;
            if (rules == null || g.Suspended || g.Level == RegimeState.Closed ||
                g.NewConstitution && g.PartyTerms == 0) return;
            if (rules.Representation?.ByAgreement == true && !g.NewConstitution &&
                def.ElectionLaw == null && def.ExecutiveElectionLaw == null && result.ElectionCycle == null &&
                result.ExecutiveCycle == null)
            {
                InterimElections();
                return;
            }
            if (rules.Representation?.Presidency is { } joint && !g.NewConstitution)
            {
                // Both elections are settled by the daily calendar. Monthly
                // review may repair an old snapshot but cannot elect again.
                g = LinkedElectionCalendar.Align(result, def, g, joint, date);
                return;
            }
            var votes = result.Assembly;
            var parliamentary = rules.Head == HeadSelection.Parliament;
            // Supplement missing calendars only. Direct elections with a dedicated
            // cycle or a replacement charter are already counted on polling day.
            var direct = rules.Head == HeadSelection.Popular && result.ExecutiveCycle == null &&
                g.Presidency == null && !g.NewConstitution;
            if (!parliamentary && !direct || parliamentary && votes == null) return;
            var executive = rules.Executive is ExecutiveModel.AssemblyPresident or ExecutiveModel.Presidential;
            var term = rules.HeadTermYears(g, def.ParliamentaryProfile);
            var office = g.Indirect;
            var from = result.ParliamentaryOffices?.HeadOfState.InOfficeSince ??
                (executive ? result.NationalOffice?.InOfficeSince : null);
            var representation = rules.Representation ?? (g.NewConstitution ? null : def.Charter?.Representation);
            if (executive && parliamentary && representation?.MemberVotes == true && votes != null)
            {
                IndependentExecutive(votes, representation, from, term);
                return;
            }
            if (office == null && !g.NewConstitution)
            {
                var since = from ?? votes?.Election ?? date;
                var expires = executive && parliamentary && result.NextElection < DateOnly.MaxValue
                    ? result.NextElection : since.AddYears(term);
                while (expires < date && expires.Year < date.Year - 1) expires = expires.AddYears(term);
                var part = executive ? InstitutionalReview.Cabinet(result, g) : null;
                g = g with { Indirect = new(part, since, expires, 0, 0) };
                return;
            }
            var changed = executive && parliamentary && votes!.Election > office?.Since;
            if (office != null && !changed && office.Next > date && !(from > office.Since)) return;
            if (votes?.Pending != null || votes?.Provisional == true) return;
            var life = result.Politics!;
            var eligible = life.Parties.Where(p => p.Admitted && p.Id != g.SuppressedParty &&
                (direct || votes!.Seats.GetValueOrDefault(p.Id) > 0)).ToArray();
            if (eligible.Length == 0)
            {
                // In a nonpartisan assembly the members elect an unaffiliated holder.
                if (votes == null || PoliticalBallots.Occupied(votes) == 0) return;
                g = g with { Indirect = new(null, date, date.AddYears(term), PoliticalBallots.Occupied(votes), 1) };
                Record("Independent head of state elected", "constitutional_change");
                return;
            }
            var round = (office?.Acting == true ? office.Round : 0) + 1;
            var count = direct ? 0 : PoliticalBallots.Occupied(votes!);
            var total = 0;
            PoliticalParty holder;
            if (direct) holder = CharterBallot.ElectPresident(eligible);
            else
            {
                var shortlist = eligible.OrderByDescending(p => votes!.Seats[p.Id]).ThenBy(p => p.Id, StringComparer.Ordinal)
                    .Take(3).ToArray();
                var front = votes!.Cabinet is { Count: > 0 } coalition ? coalition[0] : null;
                var ballot = new int[shortlist.Length];
                foreach (var group in eligible)
                {
                    var best = double.NegativeInfinity;
                    var pick = 0;
                    for (int j = 0; j < shortlist.Length; j++)
                    {
                        var candidate = shortlist[j];
                        var caucus = candidate.Id == front && votes.Cabinet?.Contains(group.Id) == true;
                        var affinity = .24 * candidate.Credibility + .16 * candidate.Leader.Appeal -
                            candidate.Program.Distance(group.Program) +
                            .3 * (life.PartiesDetail?.Trust(group.Id, candidate.Id) ?? 50) +
                            (candidate == group ? 16d / round : 0) + (caucus ? 15 + round * 4 : 0) +
                            6 * Draw("investiture/" + group.Id + "/" + candidate.Id);
                        if (affinity > best) (best, pick) = (affinity, j);
                    }
                    ballot[pick] += votes.Seats[group.Id];
                }
                total = ballot.Max();
                holder = shortlist[Array.IndexOf(ballot, total)];
                if (total * 2 <= count && round < 3)
                {
                    g = g with { Indirect = new(office?.Party, office?.Since ?? date, date.AddMonths(1), total, round, true) };
                    Record("Parliament requested another ballot", "constitutional_change");
                    return;
                }
            }
            var next = executive && parliamentary && result.NextElection > date && result.NextElection < DateOnly.MaxValue
                ? result.NextElection : date.AddYears(term);
            g = g with { Indirect = new(holder.Id, date, next, total, round) };
            var elected = new ParliamentaryOfficeholder(null, date, holder.Name);
            if (result.ParliamentaryOffices is { } cabinet)
                result = result with { ParliamentaryOffices = cabinet with { HeadOfState = elected } };
            if (executive)
            {
                var newTerm = g.GoverningParty != holder.Id || !g.NewConstitution;
                g = g with { GoverningParty = holder.Id };
                result = result with
                {
                    NationalOffice = elected,
                    GovernmentTerm = result.GovernmentTerm + (newTerm ? 1 : 0)
                };
            }
            Record(direct ? "Direct presidential mandate renewed" : "Parliament elected head of state", "constitutional_change");
        }

        // Some legislatures renew the district seats more frequently than the
        // at-large seats from which the executive is selected. There is only
        // one investiture and one government term per successful ballot.
        private void IndependentExecutive(AssemblyState chamber, RepresentationRules representation,
            DateOnly? officeSince, int term)
        {
            if (chamber.Provisional || chamber.Pending != null || chamber.Constituent) return;
            var count = PoliticalBallots.Occupied(chamber);
            if (count < 1) return;
            var staggered = representation.Delegations > 0 && def.ElectionLaw != null;
            var interval = staggered ? term : result.ElectionCycle?.TermYears ?? term;
            var poll = chamber.Election;
            var old = g.Indirect;
            var electionDue = result.NextElection > date && result.NextElection < DateOnly.MaxValue;
            var lastRegular = staggered ? def.ElectionLaw!.PreviousElection : poll;
            if (old == null)
            {
                var since = officeSince ?? lastRegular;
                var expiry = !staggered && electionDue ? result.NextElection : lastRegular.AddYears(interval);
                while (expiry < date) expiry = expiry.AddYears(interval);
                g = g with { Indirect = new(null, since, expiry, 0, 0) { LastPoll = poll } };
                return;
            }
            var newPoll = poll > (old.LastPoll ?? old.Since);
            var unfit = power.Leader.Health < 8 || power.Leader.Age >= 95;
            if (newPoll && staggered && (poll.Year - lastRegular.Year) % interval != 0 && !unfit)
            {
                g = g with { Indirect = old with { LastPoll = poll, Next = electionDue ? result.NextElection : old.Next } };
                Record("Partial legislative renewal", "constitutional_change");
                return;
            }
            // An unfilled seat or delayed election does not by itself renew a mandate.
            if (old.Acting ? date < old.Next : !newPoll && !unfit) return;
            var eligible = !old.Acting && !unfit && power.Leader.Health >= 23 &&
                (representation.IndirectLimit == 0 || old.Terms < representation.IndirectLimit);
            var support = .55 * power.Loyalty + .45 * power.Approval;
            var yes = 0;
            if (eligible)
                for (var i = 0; i < count; i++)
                    if (Draw("nonpartisan mandate/" + i) * 100 < support) yes++;
            var renewed = yes * 2 > count;
            // Members elect a replacement in a runoff if the incumbent cannot
            // stand or lacks an absolute majority. A tied chamber votes again.
            var votes = renewed ? yes : 0;
            if (!renewed)
            {
                for (var i = 0; i < count; i++)
                    if (Draw("nonpartisan runoff/" + i) < .54) votes++;
                votes = Math.Max(votes, count - votes);
                if (votes * 2 <= count)
                {
                    g = g with
                    {
                        Indirect = old with
                        {
                            Acting = true,
                            Round = old.Acting ? old.Round + 1 : 2,
                            Votes = votes,
                            Next = date.AddMonths(1)
                        }
                    };
                    Record("Parliament requested another ballot", "constitutional_change");
                    return;
                }
            }
            var next = !staggered && electionDue ? result.NextElection :
                unfit && !newPoll && old.Next > date ? old.Next : poll.AddYears(interval);
            if (next <= date) next = date.AddYears(interval);
            var sinceDate = renewed ? old.Since : date;
            var round = old.Acting ? old.Round + 1 : renewed ? 1 : 2;
            g = g with
            {
                Indirect = new(null, sinceDate, next, votes, round)
                {
                    LastPoll = poll,
                    Terms = renewed ? old.Terms + 1 : 1
                },
                GoverningParty = null
            };
            var leader = renewed ? power.Leader : new Politician("Independent", 40 + (int)(Draw("at large age") * 26),
                80 + Draw("at large health") * 20, 50, 50, 50);
            var life = result.Politics!;
            result = result with
            {
                GovernmentTerm = result.GovernmentTerm + 1,
                NationalOffice = new(null, sinceDate, "Independent"),
                Politics = life with { Power = life.Power with { Leader = leader, Contest = null } }
            };
            Record(renewed ? "Independent executive re-elected" : "Independent executive elected", "constitutional_change");
        }
    }
}
