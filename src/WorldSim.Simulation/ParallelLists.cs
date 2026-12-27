using System.Collections.Frozen;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class ParallelLists
{
    internal static double CandidateAppeal(Constituency region, int index, PoliticalParty party, double bonus = 0)
    {
        var branch = region.Branches?.ElementAtOrDefault(index) ?? 0;
        var reputation = .004 * (party.Leader.Appeal - 50) + .002 * (party.Credibility - 50);
        return Math.Clamp(1 + reputation + .12 * Math.Clamp(branch / 100, 0, 1)
            + bonus + (party.Organization?.Home == region.Id ? .35 : 0), .6, 1.8);
    }

    internal static (FrozenDictionary<string, int>, IReadOnlyList<RegionalBallot>) Count(
        PoliticalLife life, DateOnly poll, ParallelDistricts plan)
    {
        var regions = life.Regions;
        var districts = RegionalVoting.Apportion(regions.ToDictionary(r => r.Id,
            r => Math.Pow(Math.Max(1, r.Eligible), plan.ApportionmentPower)), plan.Districts);
        var ballots = new List<RegionalBallot>(regions.Length);
        var seats = new Dictionary<string, int>();
        var candidates = life.Parties.Select((party, index) => (party, index)).Where(x => x.party.Admitted).ToArray();
        var parties = candidates.Select(x => x.party).ToArray();
        var pact = plan.Pact;
        if (pact != null && (!parties.Any(p => p.Id == pact.Main) || !parties.Any(p => p.Id == pact.Partner) ||
            (life.PartiesDetail?.Trust(pact.Main, pact.Partner) ?? 50) <= 25 ||
            PoliticalDirection.Incompatible(parties.First(p => p.Id == pact.Main), parties.First(p => p.Id == pact.Partner))))
            pact = null;
        foreach (var block in regions.GroupBy(r => plan.Blocks[r.Id]))
        {
            var lists = new Dictionary<string, double>();
            foreach (var region in block)
            {
                var turnout = (long)Math.Round(region.Eligible * region.Turnout / 100);
                var weights = PoliticalBallots.Weights(life, region);
                var votes = RegionalVoting.Apportion(weights, turnout);
                foreach (var (id, n) in votes) lists[id] = lists.GetValueOrDefault(id) + n;
                var rural = plan.RuralBonus > 0 ? Math.Clamp(1 - region.Eligible / (double)plan.VotersPerRegion, 0, 1) : 0;
                foreach (var (p, i) in candidates)
                    weights[p.Id] *= CandidateAppeal(region, i, p, p.Id == plan.RuralParty ? plan.RuralBonus * rural : 0);
                // Partners pool part of their candidate vote but compete on separate lists.
                if (pact != null)
                {
                    var local = pact.PartnerAreas.Contains(region.Id);
                    var nominee = local ? pact.Partner : pact.Main;
                    var partner = local ? pact.Main : pact.Partner;
                    var transfer = weights[partner] * (local ? pact.ToPartner : pact.ToMain);
                    weights[partner] -= transfer;
                    weights[nominee] += transfer;
                }
                var individual = RegionalVoting.Apportion(weights, turnout);
                var count = (int)districts.GetValueOrDefault(region.Id);
                var won = count > 0 && individual.Count == 0
                    ? new Dictionary<string, int> { ["vacant"] = count }
                    : PoliticalBallots.Districts("Plurality", weights, count, region.Id, poll);
                foreach (var (id, n) in won) seats[id] = seats.GetValueOrDefault(id) + n;
                ballots.Add(new(region.Id, region.Eligible, turnout, individual, won) { ListVotes = votes });
            }
            var entitled = plan.Magnitudes[block.Key];
            if (lists.Count == 0) seats["vacant"] = seats.GetValueOrDefault("vacant") + entitled;
            else foreach (var (id, n) in PoliticalBallots.Divide(lists, entitled, life.System.Threshold))
                seats[id] = seats.GetValueOrDefault(id) + n;
        }
        return (seats.ToFrozenDictionary(), ballots);
    }
}
