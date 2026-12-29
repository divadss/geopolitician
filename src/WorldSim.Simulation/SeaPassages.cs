using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

// Commercial corridors between sea basins. One normalized load is USD 10m of cargo.
// Cost, sailing time and throughput are game estimates, not charted navigation data.
internal sealed class SeaPassages
{
    internal enum Basin { Atlantic, Baltic, Mediterranean, Black, Red, Gulf, Indian, EastAsia, PacificAmerica, Caspian }
    internal sealed record Leg(Basin A, Basin B, string Name, double Days, double Capacity, double Fee);
    private static readonly Leg[] Links =
    [
        new(Basin.Mediterranean, Basin.Red, "Suez", 3, 1400, .12),
        new(Basin.Atlantic, Basin.PacificAmerica, "Panama", 5, 1100, .10),
        new(Basin.Indian, Basin.EastAsia, "Malacca", 6, 5400, 0),
        new(Basin.Gulf, Basin.Indian, "Hormuz", 2, 2600, 0),
        new(Basin.Black, Basin.Mediterranean, "Bosporus & Dardanelles", 2, 2300, 0),
        new(Basin.Atlantic, Basin.Mediterranean, "Gibraltar", 4, 4800, 0),
        new(Basin.Red, Basin.Indian, "Bab-el-Mandeb", 3, 3400, 0),
        new(Basin.Baltic, Basin.Atlantic, "Danish straits", 2, 2900, 0),
        new(Basin.Atlantic, Basin.Indian, "Cape of Good Hope", 21, 0, 0),
        new(Basin.Atlantic, Basin.PacificAmerica, "Cape Horn", 25, 0, 0),
        new(Basin.Indian, Basin.EastAsia, "Sunda", 10, 0, 0),
        new(Basin.EastAsia, Basin.PacificAmerica, "Pacific", 15, 0, 0)
    ];
    private static readonly Dictionary<(Basin, Basin), int[][]> Routes = BuildRoutes();
    private static readonly Dictionary<string, int> PassageIndex = Links.Index().ToDictionary(p => p.Item.Name, p => p.Index);
    private readonly double[] _available = new double[Links.Length];
    private readonly double[] _used = new double[Links.Length];

    private readonly double[] _premium = new double[Links.Length];

    internal SeaPassages(DateOnly month, IReadOnlyDictionary<string, double>? restrictions = null, int seed = 2000,
        InternationalMonth? international = null)
    {
        for (var i = 0; i < Links.Length; i++)
        {
            var link = Links[i];
            // Calendar-keyed draw is stable on replay and independent of request order.
            uint draw = unchecked((uint)(month.DayNumber * 397 + i + seed * 7919));
            draw = unchecked((draw ^ (draw >> 16)) * 0x7feb352du);
            draw = unchecked((draw ^ (draw >> 15)) * 0x846ca68bu);
            var lost = (draw % 10000) switch { < 4 => 1d, < 65 => .6, < 180 => .2, _ => 0 };
            if (restrictions != null) lost = Math.Clamp(restrictions.GetValueOrDefault(link.Name), 0, 1);
            if (international?.Shipping.FirstOrDefault(s => s.Passage == link.Name) is { } crisis)
            {
                var risk = crisis.Threat * (1 - .65 * crisis.Protection);
                lost = 1 - (1 - lost) * (1 - .6 * risk);
                _premium[i] = .12 * risk;
            }
            _available[i] = link.Capacity == 0 ? double.PositiveInfinity : link.Capacity * (1 - lost);
        }
    }

    internal SeaPassages(SeaPassages source)
    {
        source._available.CopyTo(_available, 0);
        source._used.CopyTo(_used, 0);
        source._premium.CopyTo(_premium, 0);
    }

    private static Dictionary<(Basin, Basin), int[][]> BuildRoutes()
    {
        var routes = new Dictionary<(Basin, Basin), int[][]>();
        foreach (var source in Enum.GetValues<Basin>())
        {
            var paths = Enum.GetValues<Basin>().ToDictionary(b => b, _ => new List<int[]>());
            void Visit(Basin at, int visited, int[] path)
            {
                paths[at].Add(path);
                visited |= 1 << (int)at;
                for (var i = 0; i < Links.Length; i++)
                {
                    var leg = Links[i];
                    if (at != leg.A && at != leg.B) continue;
                    var next = at == leg.A ? leg.B : leg.A;
                    if ((visited & (1 << (int)next)) == 0) Visit(next, visited, [.. path, i]);
                }
            }
            Visit(source, 0, []);
            foreach (var (target, options) in paths)
                routes[(source, target)] = [.. options.OrderBy(path => path.Sum(i => Links[i].Days + 10 * Links[i].Fee))];
        }
        return routes;
    }

    private double Wait(int i)
    {
        if (Links[i].Capacity == 0 || _available[i] <= 0) return 0;
        var load = _used[i] / _available[i];
        return 6 * Math.Pow(load, 4) + 10 * (1 - _available[i] / Links[i].Capacity);
    }

    internal readonly record struct Booking(double Slots, double Days, double Fees, double Insurance, bool Rerouted, ImmutableArray<string> Via);
    internal IEnumerable<Booking> Book(Basin from, Basin to, double requested)
    {
        var paths = Routes[(from, to)];
        foreach (var path in paths.OrderBy(p => p.Sum(i => Links[i].Days + Wait(i) + 10 * (Links[i].Fee + _premium[i]))))
        {
            if (requested <= 1e-12) yield break;
            var slots = requested;
            foreach (var i in path) slots = Math.Min(slots, _available[i] - _used[i]);
            if (slots <= 1e-12) continue;
            foreach (var i in path) _used[i] += slots;
            requested -= slots;
            yield return new(slots, 2 + path.Sum(i => Links[i].Days + Wait(i)), slots * path.Sum(i => Links[i].Fee),
                slots * path.Sum(i => _premium[i]),
                path != paths[0], [.. path.Select(i => Links[i].Name)]);
        }
    }

    // A prior booking already paid for its corridor. Only a new closure ahead
    // of the cargo can invalidate it. Never send a ship back to its origin.
    internal (Basin Area, int Passed, bool Blocked) Locate(Basin from, CargoBatch batch)
    {
        var at = from;
        var count = 0;
        var distance = 0d;
        foreach (var name in batch.Via) distance += Links[PassageIndex[name]].Days;
        var reached = distance * Math.Clamp((batch.Sailed - 1) / Math.Max(1, batch.Days - 2), 0, 1);
        var travelled = 0d;
        var blocked = false;
        foreach (var name in batch.Via)
        {
            var i = PassageIndex[name];
            var leg = Links[i];
            travelled += leg.Days;
            if (count < batch.Passed || travelled <= reached)
            {
                at = leg.A == at ? leg.B : leg.A;
                count++;
            }
            else if (_available[i] <= 0) blocked = true;
        }
        return (at, count, blocked);
    }

    internal ImmutableArray<PassageReport> Report() => [.. Links.Select((l, i) => (l, i))
        .Where(x => x.l.Capacity > 0).Select(x => new PassageReport(x.l.Name, x.l.Capacity,
            _available[x.i], _used[x.i], _used[x.i] * x.l.Fee, Wait(x.i), 1 - _available[x.i] / x.l.Capacity))];

    internal static Basin Area(string country, double lon, double lat)
    {
        if (country is "FIN" or "EST" or "LVA" or "LTU" or "POL" ||
            country is "SWE" or "DEU" && lon > 11 || country == "RUS" && lon is > 18 and < 32 && lat < 62) return Basin.Baltic;
        if (country is "UKR" or "BGR" or "ROU" or "GEO" || country is "RUS" or "TUR" && lon is > 29 and < 42 && lat is > 40 and < 48) return Basin.Black;
        if (country is "KWT" or "IRQ" or "QAT" or "BHR" || country is "SAU" or "IRN" or "ARE" && lon is > 45 and < 56.4) return Basin.Gulf;
        if (country is "SDN" or "ERI" or "JOR" || country == "SAU" && lon < 43 || country == "EGY" && lat < 30 ||
            country == "YEM" && lon < 43.5) return Basin.Red;
        if (country is "ITA" or "GRC" or "HRV" or "SVN" or "ISR" or "LBN" or "SYR" or "TUR" or "CYP" or "MLT" or "EGY" or "TUN" or "DZA" or "LBY" or "ALB" or "BIH" or "MNE" or "PSX" ||
            country == "ESP" && lon > -5.5 && lat < 42.6 || country == "FRA" && lat < 44 && lon > 2 || country == "MAR" && lon > -5.5) return Basin.Mediterranean;
        if (country is "PER" or "CHL" or "ECU" or "SLV" || country is "USA" or "CAN" or "MEX" && lon < -102 ||
            country == "COL" && lat < 8 || country is "PAN" or "CRI" && lat < 9) return Basin.PacificAmerica;
        if (lon > 100 && (country != "AUS" || lon > 125) || lon < -150) return Basin.EastAsia;
        if (lon >= 20 && lat < 32 || country is "IRN" or "PAK" or "IND" or "BGD" or "AUS") return Basin.Indian;
        return Basin.Atlantic;
    }
}
