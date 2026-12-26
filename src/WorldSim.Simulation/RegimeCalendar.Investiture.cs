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
            var votes = result.Assembly;
            var parliamentary = rules.Head == HeadSelection.Parliament;
            // Supplement missing calendars only. Direct elections with a dedicated
            // cycle or a replacement charter are already counted on polling day.
            var direct = rules.Head == HeadSelection.Popular && result.ExecutiveCycle == null &&
                g.Presidency == null && !g.NewConstitution;
            if (!parliamentary && !direct || parliamentary && votes == null) return;
            var executive = rules.Executive is ExecutiveModel.AssemblyPresident or ExecutiveModel.Presidential;
            var term = rules.Articles?.IndirectYears ?? (g.NewConstitution ? g.Elections?.HeadYears :
                def.ParliamentaryProfile?.HeadOfStateTermYears) ?? rules.Procedure.IndirectYears;
            var office = g.Indirect;
            var from = result.ParliamentaryOffices?.HeadOfState.InOfficeSince ??
                (executive ? result.NationalOffice?.InOfficeSince : null);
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
    }
}
