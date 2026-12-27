using System.Collections.Frozen;
using WorldSim.Core;

namespace WorldSim.Simulation;

// The party tier has a fixed magnitude. A local win cannot consume a
// list mandate, even when the candidate belongs to no parliamentary group.
internal static class NationalTickets
{
    internal static (FrozenDictionary<string, int>, IReadOnlyList<RegionalBallot>) Count(
        AssemblyDefinition definition, AssemblyState previous, PoliticalLife life,
        PoliticalParty[] parties, NationalTier plan, DateOnly poll)
    {
        var regions = life.Regions;
        var territorial = TerritorialLists.Create(plan, regions);
        var unused = territorial == null ? null : new CandidateRemainders(parties);
        Dictionary<string, JointDistrict>? shared = null;
        var districts = territorial?.Districts ?? DistrictShares.National(regions, plan, out shared);
        var ballots = new List<RegionalBallot>(regions.Length);
        var seats = new Dictionary<string, int>(StringComparer.Ordinal);
        var lists = new Dictionary<string, double>(parties.Length, StringComparer.Ordinal);
        var preferences = plan.Runoff == null ? null : new DistrictPreferences(parties, false, plan.Runoff, plan.Independent);
        var independent = plan.Independent;
        var odds = Odds(plan, definition, previous, life.Trust);
        Dictionary<string, int> Local(string id, Dictionary<string, double> weights, double turnout, long count)
        {
            var magnitude = (int)districts.GetValueOrDefault(id);
            var won = magnitude > 0 && (count <= 0 || turnout < plan.Repeat?.DirectQuorum)
                ? new Dictionary<string, int> { ["vacant"] = magnitude } :
                preferences?.Count(weights, magnitude, id, poll, turnout, count, null, unused)
                    ?? PoliticalBallots.Districts("Parallel", weights, magnitude, id, poll);
            foreach (var (party, n) in won) seats[party] = seats.GetValueOrDefault(party) + n;
            return won;
        }
        long total = 0, eligible = 0;
        foreach (var region in regions)
        {
            var turnout = (long)Math.Round(region.Eligible * region.Turnout / 100);
            total += turnout;
            eligible += region.Eligible;
            var weights = PoliticalBallots.Weights(life, region);
            var ticket = plan.SingleVote ? null : RegionalVoting.Apportion(weights, turnout);
            CandidateWeights(weights, life, region, independent, odds);
            var votes = RegionalVoting.Apportion(weights, turnout);
            foreach (var (id, count) in ticket ?? votes)
                if (id != independent) lists[id] = lists.GetValueOrDefault(id) + count;
            var group = shared?.GetValueOrDefault(region.Id);
            var main = group != null && group.Main != region.Id ? group.Main : null;
            IReadOnlyDictionary<string, int>? won;
            if (group == null)
            {
                won = Local(region.Id, weights, region.Turnout, turnout);
                unused?.Close(votes);
            }
            else
            {
                group.Include(region.Eligible, turnout, votes);
                won = main == null ? group.Seats : null;
            }
            ballots.Add(new(region.Id, region.Eligible, turnout, votes, won)
            {
                DistrictRegion = main,
                Tier = territorial != null ? SeatTier.TerritorialCompensation :
                    plan.SingleVote ? SeatTier.SingleVote : SeatTier.ParallelNational,
                ListVotes = ticket
            });
        }
        if (shared != null)
            foreach (var (id, group) in shared)
            {
                if (id != group.Main) continue;
                var turnout = 100d * group.Turnout / Math.Max(1L, group.Eligible);
                foreach (var (party, n) in Local(id, group.Votes, turnout, group.Turnout)) group.Seats[party] = n;
            }
        if (districts.Count == 0) seats["vacant"] = plan.Districts;
        var partners = plan.JointThreshold == null ? null : RegionalLists.Partners(life);
        var proportional = plan.Repeat?.ValidList(total, eligible) == false ?
            new Dictionary<string, int> { ["vacant"] = plan.ListSeats } :
            territorial == null ? Allocate(lists, total, seats, plan, life.System.Threshold, partners) :
            territorial.Allocate(ballots, lists, total, life.System.Threshold, partners, unused!.Lost);
        foreach (var (id, n) in proportional) seats[id] = seats.GetValueOrDefault(id) + n;
        return (seats.ToFrozenDictionary(StringComparer.Ordinal), ballots);
    }

    internal static double Odds(NationalTier plan, AssemblyDefinition definition, AssemblyState previous, double trust) =>
        plan.Independent is not { } id ? 0 : LocalOdds(plan.Districts, definition.Opening.Seats.GetValueOrDefault(id),
            previous.Seats.GetValueOrDefault(id), trust);

    internal static void CandidateWeights(Dictionary<string, double> weights, PoliticalLife life,
        Constituency region, string? independent, double odds)
    {
        for (var i = 0; i < life.Parties.Length; i++)
        {
            var party = life.Parties[i];
            if (party.Admitted)
                weights[party.Id] *= ParallelLists.CandidateAppeal(region, i, party);
        }
        if (independent != null) weights[independent] = odds * weights.Values.Sum();
    }

    // Estimate a local challenger's relative weight from the preceding
    // returns. Party trust and district competition can change the outcome.
    internal static double LocalOdds(int districts, int opening, int recent, double trust)
    {
        var strength = Math.Clamp((opening + recent + 1d) / (2 * districts + 2), 0, .9);
        return strength / (1 - strength) * Math.Clamp(1 + .006 * (50 - trust), .7, 1.3);
    }

    internal static Dictionary<string, int> Allocate(Dictionary<string, double> votes, long voters,
        IReadOnlyDictionary<string, int> districtWins, NationalTier plan, double threshold,
        IReadOnlyDictionary<string, string>? partners = null)
    {
        var weights = new Dictionary<string, double>(votes, StringComparer.Ordinal);
        if (partners != null)
            foreach (var (first, second) in partners)
                if (weights.Remove(second, out var share))
                    weights[first] = weights.GetValueOrDefault(first) + share;
        var eligible = new Dictionary<string, double>(weights.Count, StringComparer.Ordinal);
        var result = new Dictionary<string, int>(StringComparer.Ordinal);
        var represented = 0d;
        foreach (var (id, n) in weights)
        {
            if (n <= 0) continue;
            var cutoff = partners?.ContainsKey(id) == true ? plan.JointThreshold ?? threshold : threshold;
            if (n * 100 >= voters * cutoff || plan.DistrictExemption <= districtWins.GetValueOrDefault(id))
            {
                eligible[id] = n;
                represented += n;
            }
        }
        // Some statutes add the strongest excluded lists until enough
        // voters are represented. Equal results cross this line together.
        var needed = (plan.Coverage ?? 0) * voters;
        var fallback = plan.FallbackThreshold != null;
        if (fallback && eligible.Count == 0) return new() { ["vacant"] = plan.ListSeats };
        if (100 * represented < needed || fallback && 100 * represented == needed || eligible.Count < plan.MinimumLists)
        {
            double? last = null;
            foreach (var (id, n) in weights.OrderByDescending(x => x.Value).ThenBy(x => x.Key, StringComparer.Ordinal))
            {
                if (eligible.ContainsKey(id)) continue;
                var covered = fallback ? 100 * represented > needed : 100 * represented >= needed;
                if (n <= 0 || last != n && covered && eligible.Count >= plan.MinimumLists) break;
                // A sole majority list must share with the runner-up even
                // below the fallback floor. An uncovered minority cannot.
                if (100 * n <= voters * plan.FallbackThreshold && (!covered || eligible.Count >= plan.MinimumLists)) break;
                eligible[id] = n;
                last = n;
                represented += n;
            }
        }
        if (fallback && 100 * represented < needed) return new() { ["vacant"] = plan.ListSeats };
        var remaining = plan.ListSeats;
        if (plan.EntrySeat is { } entry)
        {
            foreach (var (id, n) in weights.OrderByDescending(x => x.Value).ThenBy(x => x.Key, StringComparer.Ordinal))
            {
                if (remaining == 0 || n * 100 < voters * entry) break;
                if (n > 0 && !eligible.ContainsKey(id))
                {
                    result[id] = 1;
                    remaining--;
                }
            }
        }
        Distribute(eligible, represented, remaining, districtWins, plan, result);
        Split(result, votes, partners);
        return result;
    }

    internal static void Split(Dictionary<string, int> result, Dictionary<string, double> votes,
        IReadOnlyDictionary<string, string>? partners)
    {
        if (partners != null)
            foreach (var (first, second) in partners)
            {
                if (!result.Remove(first, out var joint)) continue;
                var division = RegionalVoting.Apportion(new()
                {
                    [first] = votes.GetValueOrDefault(first),
                    [second] = votes.GetValueOrDefault(second)
                }, joint);
                foreach (var (id, n) in division) result[id] = (int)n;
            }
    }

    private static void Distribute(Dictionary<string, double> eligible, double represented, int remaining,
        IReadOnlyDictionary<string, int> districts, NationalTier plan, Dictionary<string, int> result)
    {
        // Caps apply only to list awards. When one binds, freeze that
        // party's allocation and recompute the remaining places without it.
        while (remaining > 0 && eligible.Count > 0)
        {
            var quota = plan.RoundQuotaUp ? Math.Ceiling(eligible.Values.Sum() / remaining) : 0;
            var awards = quota > 1 ? RoundedQuota(eligible, remaining, quota, districts) :
                RegionalVoting.Apportion(eligible, remaining);
            var restart = false;
            if (plan.SeatPremium != null || plan.SeatLimit != null)
            {
                foreach (var (id, n) in awards)
                {
                    var limit = plan.SeatLimit ?? plan.Districts + plan.ListSeats;
                    if (plan.SeatPremium is { } margin)
                        limit = Math.Min(limit, (int)Math.Floor((plan.Districts + plan.ListSeats) *
                            (eligible[id] / represented + margin / 100) + 1e-10));
                    var available = Math.Max(0, limit - districts.GetValueOrDefault(id));
                    if (n <= available) continue;
                    if (available > 0) result[id] = available;
                    remaining -= available;
                    eligible.Remove(id);
                    restart = true;
                }
            }
            if (restart) continue;
            foreach (var (id, n) in awards) result[id] = (int)n;
            return;
        }
        if (remaining > 0) result["vacant"] = remaining;
    }

    private static Dictionary<string, long> RoundedQuota(Dictionary<string, double> votes, int seats,
        double quota, IReadOnlyDictionary<string, int> districts)
    {
        var result = new Dictionary<string, long>(votes.Count, StringComparer.Ordinal);
        foreach (var (id, n) in votes)
        {
            var whole = (int)(n / quota);
            if (whole > 0) result[id] = whole;
            seats -= whole;
        }
        if (seats <= 0) return result;
        var order = votes.OrderByDescending(p => p.Value % quota).ThenByDescending(p => p.Value)
            .ThenByDescending(p => districts.GetValueOrDefault(p.Key)).ThenBy(p => p.Key, StringComparer.Ordinal).ToArray();
        for (var i = 0; i < seats; i++)
        {
            var id = order[i % order.Length].Key;
            result[id] = result.GetValueOrDefault(id) + 1;
        }
        return result;
    }
}
