using System.Collections.Immutable;
using System.Text.Json;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class FaithPopulation
{
    private sealed record Baseline(double Trend, double[] Shares);
    private sealed record Geography(JsonElement[][] Weights, Dictionary<string, string> Sites, Dictionary<string, string> Establishment);
    private static T Read<T>(string name)
    {
        using var stream = typeof(FaithPopulation).Assembly.GetManifestResourceStream(name)!;
        return JsonSerializer.Deserialize<T>(stream)!;
    }
    private static readonly Dictionary<string, Baseline> Opening = Read<Dictionary<string, Baseline>>("faith-2000.json");
    private static readonly Geography Atlas = Read<Geography>("faith-regions.json");
    private static readonly Dictionary<string, string> Laws = Atlas.Establishment
        .SelectMany(row => row.Value.Split(' ').Select(key => (key, row.Key))).ToDictionary();
    internal static string? Established(string country) => Laws.GetValueOrDefault(country);
    internal static string? Shrine(string region) => Atlas.Sites.GetValueOrDefault(region);
    private static readonly ILookup<string, (int Group, double Factor)> Weights = Atlas.Weights.SelectMany(row =>
        row[2].GetString()!.Split(' ').Select(key => (key, Group: Beliefs.Names.IndexOf(row[0].GetString()!), Factor: row[1].GetDouble())))
        .ToLookup(x => x.key, x => (x.Group, x.Factor));

    internal static ImmutableArray<double> Normalize(double[] shares)
    {
        var sum = shares.Sum();
        if (sum <= 0) shares[Beliefs.Unknown] = sum = 1;
        for (var k = 0; k < shares.Length; k++) shares[k] /= sum;
        return [.. shares];
    }

    // Rake local odds to both published national shares and district populations.
    // Unknown affiliation is retained. Urbanisation is a weak prior where no local
    // geography is recorded. No political effects depend on a country's code.
    internal static void Seed(CountryDefinition country, ImmutableArray<RegionState>.Builder districts,
        Dictionary<string, int> index, PoliticalAxes? axes, string origin)
    {
        if (!Opening.TryGetValue(origin, out var baseline)) return;
        var target = Normalize((double[])baseline.Shares.Clone());
        var areas = country.Regions;
        var population = areas.Sum(r => Math.Max(1L, r.Population));
        var rows = new double[areas.Length][];
        var urban = new double[areas.Length];
        for (var i = 0; i < areas.Length; i++)
        {
            var r = areas[i];
            rows[i] = target.ToArray();
            urban[i] = Math.Clamp(r.OpeningUrban ?? Math.Log10(1 + r.Population / Math.Max(1, r.AreaKm2)) / 4, 0, 1);
            rows[i][Beliefs.None] *= Math.Exp(.65 * (urban[i] - .5));
            for (var k = 0; k < Beliefs.None; k++)
                rows[i][k] *= 1 + .18 * urban[i] * (1 - target[k]);
            foreach (var (group, factor) in Weights[r.Id]) rows[i][group] *= factor;
        }
        var totals = new double[target.Length];
        for (var step = 0; step < 300; step++)
        {
            Array.Clear(totals);
            for (var i = 0; i < rows.Length; i++)
            {
                var sum = rows[i].Sum();
                var weight = Math.Max(1L, areas[i].Population) / (double)population;
                for (var k = 0; k < totals.Length; k++) totals[k] += weight * (rows[i][k] /= sum);
            }
            if (totals.Select((x, k) => Math.Abs(x - target[k])).Max() < 1e-10) break;
            foreach (var row in rows)
                for (var k = 0; k < totals.Length; k++)
                    if (totals[k] > 0) row[k] *= target[k] / totals[k];
        }
        for (var i = 0; i < areas.Length; i++)
        {
            var j = index[areas[i].Id];
            if (districts[j].Faith != null) continue;
            var shares = Normalize(rows[i]);
            var practice = Math.Clamp(72 - 39 * shares[Beliefs.None] - .27 * (axes?.SocialProgress ?? 50)
                - 12 * urban[i] - baseline.Trend * 75, 4, 95);
            districts[j] = districts[j] with { Faith = new(shares, practice, baseline.Trend) };
        }
    }

    internal static double Discrimination(int group, int established, double freedom, int protection)
    {
        if (group == Beliefs.Unknown || Beliefs.Covered(group, established)) return 0;
        var unequal = established >= 0 ? .35 : 0;
        return Math.Clamp((1 - freedom / 100) * (.65 + unequal) * (1 - .009 * protection), 0, 1);
    }

    // All transfers use the same pre-move composition. A bias on asylum departures
    // may use only the stock still available after other emigrants are reserved.
    internal static void Transfer(Dictionary<string, int> index, FaithDistrict[] local, long[] population,
        FaithLaw[] laws, int[] owners, WorldState world, long[] refugees)
    {
        var delta = new double[local.Length][];
        var incoming = new long[local.Length];
        var pressure = new long[local.Length];
        var flows = world.Migration?.Flows ?? [];
        foreach (var f in flows)
        {
            if (f.Moved <= 0) continue;
            incoming[index[f.ToRegionId]] += f.Moved;
            if (f.Id.StartsWith("faith-", StringComparison.Ordinal)) pressure[index[f.FromRegionId]] += f.Moved;
        }
        void Move(int from, int to, long count, bool asylum)
        {
            if (count <= 0 || from == to) return;
            var src = local[from].Shares;
            var dst = local[to].Shares;
            var gain = delta[to] ??= new double[src.Length];
            var loss = delta[from] ??= new double[src.Length];
            var law = laws[owners[from]];
            var official = Beliefs.Official(law.Established);
            var bias = asylum ? Math.Min(2, Math.Max(0, population[from] - incoming[from]) / (double)Math.Max(1, pressure[from])) : 0;
            var mean = 0d;
            if (bias > 0)
                for (var k = 0; k < src.Length; k++)
                    mean += src[k] * Discrimination(k, official, law.Freedom, law.Protection);
            for (var k = 0; k < src.Length; k++)
            {
                var relative = bias == 0 ? 1 : (1 + bias * Discrimination(k, official, law.Freedom, law.Protection)) / (1 + bias * mean);
                gain[k] += count * (relative * src[k] - dst[k]);
                loss[k] -= count * (relative - 1) * src[k];
            }
        }
        foreach (var f in flows)
        {
            if (f.Moved <= 0) continue;
            var asylum = f.Id.StartsWith("faith-", StringComparison.Ordinal);
            var from = index[f.FromRegionId];
            Move(from, index[f.ToRegionId], f.Moved, asylum);
            if (asylum) refugees[owners[from]] += f.Moved;
        }
        foreach (var d in world.Security?.Displacement ?? [])
        {
            var net = d.LastMonthDisplaced - d.LastMonthReturned;
            if (net > 0) Move(index[d.OriginRegionId], index[d.HostRegionId], net, false);
            if (net < 0) Move(index[d.HostRegionId], index[d.OriginRegionId], -net, false);
        }
        for (var i = 0; i < local.Length; i++)
        {
            if (delta[i] is not { } movement || population[i] <= 0) continue;
            for (var k = 0; k < movement.Length; k++)
                movement[k] = Math.Max(0, local[i].Shares[k] + movement[k] / population[i]);
            local[i] = local[i] with { Shares = Normalize(movement) };
        }
    }

    internal static FaithDistrict Generation(FaithDistrict district, RegionState r, PoliticalAxes? axes,
        double schoolInfluence, double youth, double freedom, double shock)
    {
        var shares = district.Shares.ToArray();
        var secular = shares[Beliefs.None];
        var members = Math.Max(0, 1 - secular - shares[Beliefs.Unknown]);
        var change = .022 * (axes?.SocialProgress ?? 50) - 1.1 + .65 * ((r.Community?.Urban ?? .5) - .5)
            + .35 * (r.EducationCoverage - .7) - .008 * (schoolInfluence - 35)
            + 6 * district.Trend + shock;
        var practice = Math.Clamp(district.Practice - .43 * change + .012 * (48 - district.Practice), 0, 100);
        // Weak freedom suppresses public switching in either direction.
        var drift = (.0013 * change + .014 * district.Trend + .000022 * (48 - practice)) *
            (.55 + .0045 * freedom) *
            Math.Clamp(.74 + youth, .75, 1.25);
        var shift = Math.Clamp(drift, -.009 * secular, .009 * members);
        if (members > 1e-10)
        {
            for (var k = 0; k < Beliefs.None; k++) shares[k] *= 1 - shift / members;
            shares[Beliefs.None] += shift;
        }
        return district with { Shares = Normalize(shares), Practice = practice, Trend = .9 * district.Trend };
    }
}
