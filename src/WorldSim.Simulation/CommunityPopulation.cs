using System.Collections.Immutable;
using System.Globalization;
using WorldSim.Core;
using static WorldSim.Core.PopulationGroups;

namespace WorldSim.Simulation;

internal static class CommunityPopulation
{
    private sealed record Baseline(ImmutableArray<string> Official, GroupShare[] Native, GroupShare[] Nationalities);
    private static IEnumerable<string[]> Rows(string file)
    {
        using var reader = new StreamReader(typeof(CommunityPopulation).Assembly.GetManifestResourceStream(file)!);
        while (reader.ReadLine() is { } line)
            if (line.Length > 0 && line[0] != '#') yield return line.Split('\t');
    }
    private static string Label(string key) => key.Replace('_', ' ');
    private static GroupShare[] Parse(string text, bool regional = false)
    {
        var groups = new List<GroupShare>();
        foreach (var pair in text.Split(' '))
        {
            var n = pair.AsSpan().IndexOfAnyInRange('0', '9');
            groups.Add(new(Label(pair[..n]), double.Parse(pair.AsSpan(n), CultureInfo.InvariantCulture) / 100));
        }
        var rest = 1 - groups.Sum(x => x.Share);
        if (regional)
        {
            if (Math.Abs(rest) > 1e-8 || groups.Any(x => !double.IsFinite(x.Share) || x.Share <= 0))
                throw new InvalidDataException(text);
            return [.. groups];
        }
        if (rest < -1e-10) throw new InvalidDataException(text);
        if (rest > 1e-10) groups.Add(new(Other, rest));
        return [.. groups];
    }
    private static readonly Dictionary<string, Baseline> Origins = Rows("communities-2000.tsv")
        .ToDictionary(r => r[0], r => new Baseline([.. r[1].Split(' ').Select(Label)], Parse(r[2]), Parse(r[3])));
    private static readonly Dictionary<string, (GroupShare[] Native, GroupShare[] Nations)> Districts = Rows("communities-regions.tsv")
        .ToDictionary(r => r[0], r => (Parse(r[1], true), Parse(r[2], true)));

    internal static ImmutableArray<string> Official(string id) => Origins.GetValueOrDefault(id)?.Official ?? [];

    // Iterative proportional fitting preserves both country totals and district
    // populations when the scenario adjusts the opening population weights.
    // The geographic overlay and initial fitting run offline only.
    private static ImmutableArray<GroupShare>[] Allocate(RegionDefinition[] areas, GroupShare[] target, bool native)
    {
        var total = areas.Sum(r => Math.Max(1L, r.Population));
        var matrix = new double[areas.Length][];
        for (var i = 0; i < areas.Length; i++)
        {
            var r = areas[i];
            var profile = Districts[r.Id];
            var prior = native ? profile.Native : profile.Nations;
            if (prior.Length != target.Length) throw new InvalidDataException(r.Id);
            var row = matrix[i] = new double[target.Length];
            for (var k = 0; k < row.Length; k++)
            {
                if (prior[k].Name != target[k].Name) throw new InvalidDataException(r.Id);
                row[k] = prior[k].Share;
            }
        }
        var totals = new double[target.Length];
        for (var step = 0; step < 1000; step++)
        {
            Array.Clear(totals);
            for (var j = 0; j < matrix.Length; j++)
            {
                var row = matrix[j];
                var weight = Math.Max(1L, areas[j].Population) / (double)total;
                var sum = row.Sum();
                for (var k = 0; k < row.Length; k++) totals[k] += weight * (row[k] /= sum);
            }
            if (totals.Select((x, k) => Math.Abs(x - target[k].Share)).Max() < 1e-10) break;
            foreach (var row in matrix)
                for (var k = 0; k < row.Length; k++) row[k] *= target[k].Share / totals[k];
        }
        return Array.ConvertAll(matrix, row =>
        {
            var sum = row.Sum();
            return target.Select((x, k) => x with { Share = row[k] / sum }).ToImmutableArray();
        });
    }

    internal static void Seed(CountryDefinition c, string origin, ImmutableArray<RegionState>.Builder districts,
        Dictionary<string, int> index)
    {
        foreach (var group in c.Regions.GroupBy(r => r.PopulationArea ?? origin))
        {
            var baseline = Origins[group.Key];
            var regions = group.ToArray();
            var native = Allocate(regions, baseline.Native, true);
            var nations = Allocate(regions, baseline.Nationalities, false);
            for (var i = 0; i < regions.Length; i++)
            {
                var j = index[regions[i].Id];
                if (districts[j].Communities == null)
                    districts[j] = districts[j] with { Communities = new(nations[i], native[i], [], c.Id) };
            }
        }
    }

    internal sealed class Pool
    {
        private readonly Dictionary<string, double> _nation = new(), _native = new(), _learned = new();
        internal double Count { get; private set; }
        internal double Recent { get; private set; }
        internal void Add(CommunityDistrict d, double n, bool foreign = false)
        {
            if (n <= 0) return;
            Count += n;
            Recent += n * (foreign ? 1 : d.Arrivals);
            void Combine(Dictionary<string, double> totals, ImmutableArray<GroupShare> groups)
            {
                foreach (var x in groups) totals[x.Name] = totals.GetValueOrDefault(x.Name) + x.Share * n;
            }
            Combine(_nation, d.Nationalities);
            Combine(_native, d.Native);
            Combine(_learned, d.Learned);
        }
        // Pool sub-person traces to keep migration chains sparse. Never count
        // unidentified residents as members of a different identified group.
        private ImmutableArray<GroupShare> Shares(Dictionary<string, double> totals, bool learned = false)
        {
            if (Count == 0) return learned ? [] : [new(Other, 1)];
            var rows = ImmutableArray.CreateBuilder<GroupShare>(totals.Count);
            double rest = 0;
            foreach (var (name, value) in totals)
                if (name == Other || value < Math.Min(.1, Count * 1e-7)) rest += value;
                else rows.Add(new(name, Math.Min(1, value / Count)));
            if (!learned && rest > 0) rows.Add(new(Other, Math.Min(1, rest / Count)));
            return rows.ToImmutable();
        }
        internal ImmutableArray<GroupShare> Nations => Shares(_nation);
        internal ImmutableArray<GroupShare> Native => Shares(_native);
        internal ImmutableArray<GroupShare> Learned => Shares(_learned, true);
        internal CommunityDistrict Settle(CommunityDistrict host, long population)
        {
            Add(host, population - Count);
            return host with
            {
                Nationalities = Nations,
                Native = Native,
                Learned = Learned,
                Arrivals = Math.Clamp(Recent / Math.Max(1, Count), 0, 1)
            };
        }
    }

    // A return is a selection from the host population, not a second
    // immigration draw. Reserve all ordinary departures first. The remaining
    // stock may include unclassified residents whose origin is now known.
    internal static (ImmutableArray<GroupShare> Leaving, ImmutableArray<GroupShare> Staying) ReturnMix(
        ImmutableArray<GroupShare> host, ImmutableArray<GroupShare> home, long count, long available)
    {
        if (count <= 0 || count >= available) return (host, host);
        var stock = host.ToDictionary(x => x.Name, x => x.Share * available);
        var leaving = new Dictionary<string, double>();
        double assigned = 0;
        foreach (var group in home)
        {
            if (group.Name == Other) continue;
            var target = .85 * count * group.Share;
            var known = Math.Min(target, stock.GetValueOrDefault(group.Name));
            if (known > 0) stock[group.Name] -= known;
            var unknown = Math.Min(target - known, stock.GetValueOrDefault(Other));
            if (unknown > 0) stock[Other] -= unknown;
            if (known + unknown <= 0) continue;
            leaving[group.Name] = known + unknown;
            assigned += known + unknown;
        }
        if (assigned == 0) return (host, host);
        var remaining = stock.Values.Sum();
        foreach (var (name, value) in stock)
            if (value > 0) leaving[name] = leaving.GetValueOrDefault(name) + value * (count - assigned) / remaining;
        return ([.. leaving.Select(x => new GroupShare(x.Key, Math.Min(1, x.Value / count)))],
            [.. stock.Where(x => x.Value > 0).Select(x => new GroupShare(x.Key, x.Value / remaining))]);
    }

    internal static void Transfer(Dictionary<string, int> index, CommunityDistrict[] local, long[] population,
        int[] owners, WorldState world)
    {
        // Simultaneous flows use the opening mix. Proportional departures leave
        // that mix unchanged. Final presence already excludes departures.
        var inbound = new Pool?[local.Length];
        var returns = new List<(int From, int To, long Count)>();
        var pending = new long[local.Length];
        var leaving = new long[local.Length];
        void Move(string a, string b, long count, bool returning)
        {
            if (count <= 0 || a == b) return;
            var from = index[a];
            var to = index[b];
            pending[to] += count;
            if (returning)
            {
                returns.Add((from, to, count));
                leaving[from] += count;
            }
            else (inbound[to] ??= new()).Add(local[from], count, owners[from] != owners[to]);
        }
        foreach (var f in world.Migration?.Flows ?? [])
            Move(f.FromRegionId, f.ToRegionId, f.Moved, f.Id.Contains("/refugee_return/", StringComparison.Ordinal)
                || f.Id.StartsWith("homeward-", StringComparison.Ordinal));
        foreach (var d in world.Security?.Displacement ?? [])
        {
            var net = d.LastMonthDisplaced - d.LastMonthReturned;
            if (net > 0) Move(d.OriginRegionId, d.HostRegionId, net, false);
            if (net < 0) Move(d.HostRegionId, d.OriginRegionId, -net, true);
        }
        if (returns.Count != 0)
        {
            var before = (CommunityDistrict[])local.Clone();
            foreach (var (from, to, n) in returns)
            {
                var host = local[from];
                var home = before[to];
                var available = Math.Max(0, population[from] - pending[from]) + leaving[from];
                var nations = ReturnMix(host.Nationalities, home.Nationalities, n, available);
                var native = ReturnMix(host.Native, home.Native, n, available);
                var returnees = host with { Native = native.Leaving, Nationalities = nations.Leaving, Arrivals = 0 };
                (inbound[to] ??= new()).Add(returnees, n);
                local[from] = host with
                {
                    Native = native.Staying,
                    Nationalities = nations.Staying,
                    Arrivals = Math.Max(0, host.Arrivals * available - n) / Math.Max(1L, available - n)
                };
                leaving[from] -= n;
            }
        }
        for (var i = 0; i < local.Length; i++)
            if (inbound[i] is { } pool && population[i] > 0) local[i] = pool.Settle(local[i], population[i]);
    }

    // Only a fraction of a new cohort can shift its primary affiliation.
    // Local transmission is stronger in concentrated or protected communities.
    internal static ImmutableArray<GroupShare> Cohort(ImmutableArray<GroupShare> rows, string target, double rate)
    {
        if (rate <= 0 || target == Other) return rows;
        var result = rows.ToBuilder();
        var index = -1;
        double gain = 0;
        for (var i = 0; i < rows.Length; i++)
        {
            var x = rows[i];
            if (x.Name == target) { index = i; continue; }
            if (x.Name == Other) continue;
            var shift = x.Share * Math.Clamp(rate, 0, .01) * (1 - x.Share);
            result[i] = x with { Share = x.Share - shift };
            gain += shift;
        }
        if (gain <= 0) return rows;
        if (index < 0) result.Add(new(target, gain));
        else result[index] = new(target, rows[index].Share + gain);
        return result.ToImmutable();
    }
}
