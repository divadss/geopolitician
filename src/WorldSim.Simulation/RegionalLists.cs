using System.Collections.Frozen;
using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class RegionalLists
{
    internal static bool SharedDistrict(PoliticalLife? previous, string first, string second, double threshold)
    {
        if (previous == null) return false;
        int a = -1, b = -1;
        for (var i = 0; i < previous.Parties.Length; i++)
        {
            if (previous.Parties[i].Id == first) a = i;
            if (previous.Parties[i].Id == second) b = i;
        }
        if (a < 0 || b < 0) return false;
        foreach (var r in previous.Regions)
        {
            if (r.Eligible == 0 || r.Support.Length <= Math.Max(a, b)) continue;
            var x = r.Support[a];
            var y = r.Support[b];
            if (Math.Min(x, y) >= .15 * threshold && Math.Min(x, y) < threshold &&
                Math.Max(x, y) < 1.6 * threshold && x + y >= threshold) return true;
        }
        return false;
    }

    internal static IReadOnlyDictionary<string, int> Redistribute(ProvincialDistricts plan,
        ImmutableArray<Constituency> provinces)
    {
        if (plan.Minimum == 0) return plan.Opening;
        // The franchise uses a common adult proportion within a country.
        // Changes in regional population affect the non-guaranteed seats.
        var districts = new Dictionary<string, int>(provinces.Length, StringComparer.Ordinal);
        var weights = new Dictionary<string, double>(provinces.Length, StringComparer.Ordinal);
        var remaining = plan.Opening.Values.Sum();
        double total = 0;
        foreach (var province in provinces)
        {
            var id = province.Id;
            var separate = plan.Fixed.Contains(id);
            var baseline = separate ? plan.Opening[id] : plan.Minimum;
            districts[id] = baseline;
            remaining -= baseline;
            if (separate) continue;
            total += weights[id] = province.Eligible;
        }
        if (total <= 0) return plan.Opening;
        foreach (var (id, seats) in RegionalVoting.Apportion(weights, remaining)) districts[id] += (int)seats;
        return districts;
    }

    internal static (FrozenDictionary<string, int>, IReadOnlyList<RegionalBallot>) Count(
        PoliticalLife life, IReadOnlyDictionary<string, int> districts, double? localThreshold = null)
    {
        var result = new Dictionary<string, int>(StringComparer.Ordinal);
        var ballots = new List<RegionalBallot>(life.Regions.Length);
        var partners = Partners(life);
        foreach (var region in life.Regions)
        {
            var turnout = (long)Math.Round(region.Eligible * region.Turnout / 100);
            var votes = RegionalVoting.Apportion(PoliticalBallots.Weights(life, region), turnout);
            var size = districts[region.Id];
            var won = Allocate(votes, size, partners, localThreshold);
            foreach (var (id, n) in won)
                if (n > 0) result[id] = result.GetValueOrDefault(id) + n;
            ballots.Add(new(region.Id, region.Eligible, turnout, votes, won.ToFrozenDictionary()));
        }
        return (result.ToFrozenDictionary(), ballots);
    }

    internal static Dictionary<string, string> Partners(PoliticalLife life)
    {
        // Resolve reciprocal pacts once for the whole election. The partner
        // must still win votes in the same constituency.
        var parties = life.Parties.Where(p => p.Admitted).ToDictionary(p => p.Id, StringComparer.Ordinal);
        var partners = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (id, p) in parties)
            if (p.Organization?.ListPartner is { } partner && string.CompareOrdinal(partner, id) < 0 &&
                parties.GetValueOrDefault(partner)?.Organization?.ListPartner == id)
                partners[id] = partner;
        return partners;
    }

    internal static Dictionary<string, int> Allocate(Dictionary<string, long> votes, int size,
        Dictionary<string, string> partners, double? localThreshold = null)
    {
        if (size <= 0) return new(StringComparer.Ordinal);
        var total = votes.Values.Sum();
        if (total <= 0) return new() { ["vacant"] = size };
        var lists = new Dictionary<string, double>(StringComparer.Ordinal);
        Dictionary<string, string>? split = null;
        foreach (var (party, n) in votes)
        {
            var list = party;
            if (partners.TryGetValue(party, out var partner) && votes.ContainsKey(partner))
            {
                list = partner;
                (split ??= new(StringComparer.Ordinal))[partner] = party;
            }
            lists[list] = lists.GetValueOrDefault(list) + n;
        }
        Dictionary<string, int> allocation;
        if (localThreshold is { } threshold)
            allocation = PoliticalBallots.Divide(lists, size, size == 1 ? 0 : threshold);
        else
        {
            var quotient = Math.Max(1, Math.Ceiling(total / (double)size - .5));
            allocation = lists.ToDictionary(v => v.Key, v => (int)(v.Value / quotient));
            var remaining = size - allocation.Values.Sum();
            // A rounded quota can award too many seats in a tiny electorate.
            if (remaining < 0) allocation = PoliticalBallots.Divide(lists, size, 0);
            else if (remaining > 0)
            {
                var admitted = lists.Where(p => allocation[p.Key] > 0).ToDictionary();
                PoliticalBallots.Divide(admitted.Count > 0 ? admitted : lists, remaining, 0, initial: allocation);
            }
        }
        if (split != null)
            foreach (var (first, second) in split)
            {
                var joint = allocation.GetValueOrDefault(first);
                if (joint == 0) continue;
                allocation.Remove(first);
                var weights = new Dictionary<string, double> { [first] = votes[first], [second] = votes[second] };
                foreach (var (id, n) in RegionalVoting.Apportion(weights, joint))
                    allocation[id] = (int)n;
            }
        foreach (var party in votes.Keys)
            if (allocation.GetValueOrDefault(party) == 0) allocation.Remove(party);
        return allocation;
    }
}
