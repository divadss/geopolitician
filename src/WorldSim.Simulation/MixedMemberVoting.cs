using System.Collections.Frozen;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class MixedMemberVoting
{
    internal static (FrozenDictionary<string, int>, IReadOnlyList<RegionalBallot>) Count(PoliticalLife life,
        DateOnly poll, MixedDistricts plan)
    {
        var regions = life.Regions;
        var districts = plan.Districts == null
            ? RegionalVoting.Apportion(regions.ToDictionary(r => r.Id, r => (double)r.Eligible), plan.Direct)
            : null;
        var ballots = new List<RegionalBallot>(regions.Length);
        foreach (var r in regions)
        {
            var turnout = (long)Math.Round(r.Eligible * r.Turnout / 100);
            var weights = PoliticalBallots.Weights(life, r);
            var list = RegionalVoting.Apportion(weights, turnout);
            for (var i = 0; i < life.Parties.Length; i++)
            {
                var party = life.Parties[i];
                if (party.Admitted) weights[party.Id] *= ParallelLists.CandidateAppeal(r, i, party);
            }
            var candidates = RegionalVoting.Apportion(weights, turnout);
            var n = plan.Districts?[r.Id] ?? (int)districts!.GetValueOrDefault(r.Id);
            // A second vote lets small-party supporters back a competitive
            // local candidate. Apply the plurality cube rule within each
            // region, never to the list vote or to its entitlement.
            foreach (var id in weights.Keys) weights[id] = candidates.GetValueOrDefault(id);
            var direct = n == 0 ? new Dictionary<string, int>() :
                PoliticalBallots.Districts("Plurality", weights, n, r.Id, poll, concentration: 3);
            ballots.Add(new(r.Id, r.Eligible, turnout, candidates, direct)
            {
                ListVotes = list,
                Tier = plan.Distribution == MixedDistribution.NationalDivisors ? SeatTier.NationalList : SeatTier.RegionalList
            });
        }
        return (Distribute(plan, life.System.Threshold, ballots), ballots);
    }

    // Count once from the ballots. A party denied list seats keeps its
    // constituencies. Votes for a candidate are never added to list votes.
    internal static FrozenDictionary<string, int> Distribute(MixedDistricts plan, double threshold,
        List<RegionalBallot> ballots)
    {
        var direct = new Dictionary<string, int>(StringComparer.Ordinal);
        var votes = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (var r in ballots)
        {
            foreach (var (id, number) in r.Seats!) direct[id] = direct.GetValueOrDefault(id) + number;
            foreach (var (id, n) in r.ListVotes!) votes[id] = votes.GetValueOrDefault(id) + n;
        }
        var absent = plan.Direct - direct.Values.Sum();
        if (absent > 0) direct["vacant"] = direct.GetValueOrDefault("vacant") + absent;
        var cutoff = threshold * votes.Values.Sum();
        foreach (var (id, n) in votes)
            if (n <= 0 || (plan.Exemption == 0 || direct.GetValueOrDefault(id) < plan.Exemption) &&
                (plan.StrictThreshold ? 100 * n <= cutoff : 100 * n < cutoff))
                votes.Remove(id);

        if (plan.Distribution == MixedDistribution.RegionalDivisors)
        {
            // Award only the remaining places in each delegation. Starting
            // with existing district seats removes the lowest quotients
            // first whenever there are more local wins than entitlements.
            for (var i = 0; i < ballots.Count; i++)
            {
                var r = ballots[i];
                var members = new Dictionary<string, int>(r.Seats!, StringComparer.Ordinal);
                var local = r.ListVotes!.Where(p => votes.ContainsKey(p.Key)).ToDictionary(p => p.Key, p => (double)p.Value);
                var total = plan.Magnitudes![r.RegionId];
                PoliticalBallots.Divide(local, total - members.Values.Sum(), 0, initial: members);
                Fill(members, total);
                var list = new Dictionary<string, int>(StringComparer.Ordinal);
                foreach (var (id, n) in members)
                {
                    var extra = n - r.Seats!.GetValueOrDefault(id);
                    if (extra <= 0) continue;
                    list[id] = extra;
                    direct[id] = direct.GetValueOrDefault(id) + extra;
                }
                ballots[i] = r with { ListSeats = list };
            }
            return direct.ToFrozenDictionary(StringComparer.Ordinal);
        }

        // First set aside direct mandates outside the proportional pool.
        var pool = plan.Total;
        foreach (var (id, n) in direct)
            if (!votes.ContainsKey(id)) pool -= n;
        if (plan.Distribution == MixedDistribution.NationalDivisors)
        {
            var entitled = PoliticalBallots.Divide(votes, pool, 0, sainte: true);
            foreach (var (id, count) in entitled)
                if (count > direct.GetValueOrDefault(id)) direct[id] = count;
        }
        else
        {
            // Allocate a party's entitlement across regional lists before
            // checking for excess local seats. A surplus in one region
            // cannot be offset against an unused place in another.
            var shares = new Dictionary<string, double>(ballots.Count, StringComparer.Ordinal);
            var lists = new Dictionary<string, int>[ballots.Count];
            for (var i = 0; i < ballots.Count; i++) lists[i] = new(StringComparer.Ordinal);
            foreach (var (id, count) in RegionalVoting.Apportion(votes, pool))
            {
                shares.Clear();
                foreach (var r in ballots)
                    if (r.ListVotes!.TryGetValue(id, out var n) && n > 0) shares[r.RegionId] = n;
                var entitlements = RegionalVoting.Apportion(shares, count);
                for (var i = 0; i < ballots.Count; i++)
                {
                    var r = ballots[i];
                    var additional = (int)entitlements.GetValueOrDefault(r.RegionId) - r.Seats!.GetValueOrDefault(id);
                    if (additional <= 0) continue;
                    lists[i][id] = additional;
                    direct[id] = direct.GetValueOrDefault(id) + additional;
                }
            }
            for (var i = 0; i < ballots.Count; i++) ballots[i] = ballots[i] with { ListSeats = lists[i] };
        }
        Fill(direct, plan.Total);
        return direct.ToFrozenDictionary(StringComparer.Ordinal);
    }

    internal static void Fill(Dictionary<string, int> seats, int total)
    {
        var missing = total - seats.Values.Sum();
        if (missing > 0) seats["vacant"] = seats.GetValueOrDefault("vacant") + missing;
    }
}
