using System.Collections.Frozen;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class RegionalLists
{
    internal static (FrozenDictionary<string, int>, IReadOnlyList<RegionalBallot>) Count(
        PoliticalLife life, IReadOnlyDictionary<string, int> districts)
    {
        var result = new Dictionary<string, int>(StringComparer.Ordinal);
        var ballots = new List<RegionalBallot>(life.Regions.Length);
        // Resolve reciprocal pacts once for the whole election. The partner
        // must still win votes in the same constituency.
        var parties = life.Parties.Where(p => p.Admitted).ToDictionary(p => p.Id, StringComparer.Ordinal);
        var partners = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (id, p) in parties)
            if (p.Organization?.ListPartner is { } partner && string.CompareOrdinal(partner, id) < 0 &&
                parties.GetValueOrDefault(partner)?.Organization?.ListPartner == id)
                partners[id] = partner;
        foreach (var region in life.Regions)
        {
            var turnout = (long)Math.Round(region.Eligible * region.Turnout / 100);
            var votes = RegionalVoting.Apportion(PoliticalBallots.Weights(life, region), turnout);
            var size = districts[region.Id];
            var won = Allocate(votes, size, partners);
            foreach (var (id, n) in won)
                if (n > 0) result[id] = result.GetValueOrDefault(id) + n;
            ballots.Add(new(region.Id, region.Eligible, turnout, votes, won.ToFrozenDictionary()));
        }
        return (result.ToFrozenDictionary(), ballots);
    }

    internal static Dictionary<string, int> Allocate(Dictionary<string, long> votes, int size,
        Dictionary<string, string> partners)
    {
        if (size <= 0) return new(StringComparer.Ordinal);
        var total = votes.Values.Sum();
        if (total <= 0) return new() { ["vacant"] = size };
        var quotient = Math.Max(1, Math.Ceiling(total / (double)size - .5));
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
        var allocation = lists.ToDictionary(v => v.Key, v => (int)(v.Value / quotient));
        var remaining = size - allocation.Values.Sum();
        // Very small electorates can have a rounded quota that would award
        // more seats than the district actually has.
        if (remaining < 0) allocation = PoliticalBallots.Divide(lists, size, 0);
        else if (remaining > 0)
        {
            var admitted = lists.Where(p => allocation[p.Key] > 0).ToDictionary();
            PoliticalBallots.Divide(admitted.Count > 0 ? admitted : lists, remaining, 0, initial: allocation);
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
