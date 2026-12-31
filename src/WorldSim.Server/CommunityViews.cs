using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Server;

internal static class CommunityViews
{
    internal static object? Profile(WorldState world, string id)
    {
        if (world.Countries.FirstOrDefault(c => c.Id == id)?.Communities is { } report) return report;
        if (world.Regions.FirstOrDefault(r => r.Id == id)?.Communities is { } district)
            return new
            {
                district.Nationalities,
                district.Native,
                district.Learned,
                district.Integration,
                district.Autonomy,
                district.Barrier,
                district.Exclusion,
                district.Grievance,
                district.HiringPenalty,
                Law = world.Countries.FirstOrDefault(c => c.Id == district.Authority)?.Communities?.Law
            };
        return null;
    }

    private static ImmutableArray<GroupShare> Combine(WorldState world, Federation union,
        Func<CommunityReport, ImmutableArray<GroupShare>> pick)
    {
        var pool = new Dictionary<string, double>();
        double total = 0;
        foreach (var c in world.Countries)
        {
            if (!union.Members.Contains(c.Id) || c.Communities is not { } report) continue;
            var n = c.Development?.Observation.Population ?? 0;
            total += n;
            foreach (var row in pick(report)) pool[row.Name] = pool.GetValueOrDefault(row.Name) + row.Share * n;
        }
        return [.. pool.Select(x => new GroupShare(x.Key, x.Value / Math.Max(1, total)))];
    }

    internal static object? Federal(WorldState world, Federation union) =>
        world.Countries[0].Communities == null ? null : new
        {
            Nationalities = Combine(world, union, x => x.Nationalities),
            Native = Combine(world, union, x => x.Native),
            Learned = Combine(world, union, x => x.Learned)
        };

    // Return just the requested layer. Small indices replace repeated names
    // and values are in basis points. A residual bucket is never a plurality.
    internal static object? Layer(WorldState world, bool language, string? group)
    {
        ImmutableArray<GroupShare> Pick(CommunityReport x) => language ? x.Native : x.Nationalities;
        var names = new Dictionary<string, int>(StringComparer.Ordinal);
        int[] Value(ImmutableArray<GroupShare> rows)
        {
            foreach (var item in rows) names.TryAdd(item.Name, names.Count);
            var first = rows.Leading();
            var value = group == null ? first.Share : rows.Share(group);
            return [names.GetValueOrDefault(first.Name, -1), (int)Math.Round(value * 10000)];
        }
        var national = world.Countries.Where(c => c.Communities != null).ToDictionary(c => c.Id, c => Value(Pick(c.Communities!)));
        var local = world.Regions.Where(r => r.Communities != null).ToDictionary(r => r.Id,
            r => Value(language ? r.Communities!.Native : r.Communities!.Nationalities));
        foreach (var union in world.Constitution?.Federations ?? [])
        {
            var value = Value(Combine(world, union, Pick));
            national[union.Id] = value;
            foreach (var id in union.Members) national[id] = value;
        }
        if (group != null && !names.ContainsKey(group)) return null;
        return new { world.Date, Names = names.Keys.ToArray(), National = national, Local = local };
    }
}
