using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class PreferenceBoundaries
{
    // A transfer of territory changes the electorate, not the voting
    // statute. Preserve the set of legal district magnitudes. Newly
    // acquired regions can vote even when they are smaller than a district.
    internal static CandidateDistricts? For(CountryDefinition country, PoliticalLife life,
        CandidateDistricts plan, int size)
    {
        if (life.Regions.IsDefaultOrEmpty || country.Assembly?.Map?.Candidates(life.System.Method) != plan ||
            life.System.Act is { Method: not null } or { Districts: not null }) return null;
        if (plan.Applies(life.System, life.Regions, size)) return plan;

        var sizes = plan.Magnitudes.Values.SelectMany(n => n).OrderDescending().ToArray();
        if (sizes.Length == 0 || sizes.Sum() != size) return null;
        var weights = life.Regions.ToDictionary(r => r.Id, r => (double)Math.Max(1L, r.Eligible), StringComparer.Ordinal);
        var within = new Dictionary<string, string>(StringComparer.Ordinal);
        if (plan.Within != null)
            foreach (var (part, main) in plan.Within)
            {
                if (!weights.ContainsKey(main) || !weights.Remove(part, out var eligible)) continue;
                weights[main] += eligible;
                within.Add(part, main);
            }

        var counts = RegionalVoting.Apportion(weights, sizes.Length);
        if (counts.Count < weights.Count)
        {
            var geography = country.Regions.ToDictionary(r => r.Id, StringComparer.Ordinal);
            var anchors = counts.Keys.Order(StringComparer.Ordinal).ToArray();
            foreach (var id in weights.Keys.Except(anchors, StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray())
            {
                var main = anchors.MaxBy(key => Proximity(geography.GetValueOrDefault(id), geography.GetValueOrDefault(key)))!;
                weights[main] += weights[id];
                weights.Remove(id);
                within.Add(id, main);
                foreach (var part in within.Where(kv => kv.Value == id).Select(kv => kv.Key).ToArray())
                    within[part] = main;
            }
            counts = DistrictShares.Allocate(weights, sizes.Length, 1);
        }

        // Allocate large districts where most seats per remaining district
        // are still missing. Ordinal tie-breaks are independent of map order.
        var total = weights.Values.Sum();
        var groups = weights.Keys.Order(StringComparer.Ordinal).Select(id =>
            new Group(id, (int)counts[id], size * weights[id] / total)).ToArray();
        foreach (var n in sizes)
        {
            var next = groups.MaxBy(group => group.Need)!;
            next.Add(n);
        }
        return plan with
        {
            Within = within.Count == 0 ? null : within,
            Magnitudes = groups.ToDictionary(g => g.Id, g => g.Sizes, StringComparer.Ordinal)
        };
    }

    private static double Proximity(RegionDefinition? a, RegionDefinition? b)
    {
        if (a == null || b == null) return double.NegativeInfinity;
        const double rad = Math.PI / 180;
        return Math.Sin(a.Latitude * rad) * Math.Sin(b.Latitude * rad) +
            Math.Cos(a.Latitude * rad) * Math.Cos(b.Latitude * rad) * Math.Cos((a.Longitude - b.Longitude) * rad);
    }

    private sealed class Group(string id, int count, double target)
    {
        private int filled;
        private int assigned;
        internal string Id => id;
        internal int[] Sizes { get; } = new int[count];
        internal double Need => filled == Sizes.Length ? double.NegativeInfinity : (target - assigned) / (Sizes.Length - filled);
        internal void Add(int n)
        {
            Sizes[filled++] = n;
            assigned += n;
        }
    }
}
