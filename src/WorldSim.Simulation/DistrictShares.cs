using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class DistrictShares
{
    // Reserve the floor only for units whose proportional entitlement
    // would be lower, then divide the remainder among the other units.
    internal static Dictionary<string, long> Allocate(Dictionary<string, double> weights, int seats, int minimum)
    {
        if (minimum <= 0 || (long)weights.Count * minimum > seats)
            return RegionalVoting.Apportion(weights, seats);
        var total = weights.Values.Sum();
        Dictionary<string, long>? reserved = null;
        foreach (var (id, value) in weights.OrderBy(item => item.Value))
        {
            if (value * seats >= minimum * total) break;
            (reserved ??= new(StringComparer.Ordinal)).Add(id, minimum);
            total -= value;
            seats -= minimum;
        }
        if (reserved == null) return RegionalVoting.Apportion(weights, seats);
        var other = new Dictionary<string, double>(weights.Count - reserved.Count, StringComparer.Ordinal);
        foreach (var (id, value) in weights)
            if (!reserved.ContainsKey(id)) other.Add(id, value);
        foreach (var (id, n) in RegionalVoting.Apportion(other, seats)) reserved.Add(id, n);
        return reserved;
    }

    internal static Dictionary<string, long> National(ImmutableArray<Constituency> regions, NationalTier plan,
        out Dictionary<string, JointDistrict>? shared)
    {
        shared = null;
        var weights = regions.ToDictionary(r => r.Id, r => (double)Math.Max(1L, r.Eligible));
        if (plan.Within != null)
            foreach (var (part, main) in plan.Within)
            {
                if (!weights.ContainsKey(main) || !weights.Remove(part, out var residents)) continue;
                weights[main] += residents;
                shared ??= new(StringComparer.Ordinal);
                if (!shared.TryGetValue(main, out var group)) shared.Add(main, group = new(main));
                shared.Add(part, group);
            }
        return Allocate(weights, plan.Districts, plan.MinimumDistricts);
    }
}

// Pool only the candidate ballot. Each region keeps its own published
// votes and its separate contribution to the national list tally.
internal sealed class JointDistrict(string main)
{
    internal string Main => main;
    internal Dictionary<string, double> Votes { get; } = new(StringComparer.Ordinal);
    internal Dictionary<string, int> Seats { get; } = new(StringComparer.Ordinal);
    internal long Eligible { get; private set; }
    internal long Turnout { get; private set; }

    internal void Include(long eligible, long cast, Dictionary<string, long> votes)
    {
        Eligible += eligible;
        Turnout += cast;
        foreach (var (id, n) in votes) Votes[id] = Votes.GetValueOrDefault(id) + n;
    }
}
