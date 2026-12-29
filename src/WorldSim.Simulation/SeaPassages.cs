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
    // Geography is immutable. Reuse the ordered passage names and
    // unimpeded cost instead of rebuilding them for each cargo.
    private sealed class Route
    {
        public readonly int[] Path;
        public readonly ImmutableArray<string> Via;
        public readonly FreightCourse.Track Track;
        public readonly double Days;
        public readonly double Fee;

        internal Route(int[] path)
        {
            Path = path;
            Via = [.. path.Select(i => Links[i].Name)];
            Track = new(Via);
            Days = 2 + path.Sum(i => Links[i].Days);
            Fee = path.Sum(i => Links[i].Fee);
        }
    }

    private static readonly Dictionary<(Basin, Basin), Route[]> Routes = BuildRoutes();
    private static readonly Dictionary<string, int> PassageIndex = Links.Index().ToDictionary(p => p.Item.Name, p => p.Index);
    private readonly double[] _available = new double[Links.Length];
    private readonly double[] _used = new double[Links.Length];

    private readonly double[] _premium = new double[Links.Length];
    private readonly bool _hasClosure;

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
            if (_available[i] == 0) _hasClosure = true;
        }
    }

    internal SeaPassages(SeaPassages source)
    {
        _hasClosure = source._hasClosure;
        source._available.CopyTo(_available, 0);
        source._used.CopyTo(_used, 0);
        source._premium.CopyTo(_premium, 0);
    }

    private static Dictionary<(Basin, Basin), Route[]> BuildRoutes()
    {
        var routes = new Dictionary<(Basin, Basin), Route[]>();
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
                routes[(source, target)] = [.. options.OrderBy(path => path.Sum(i => Links[i].Days + 10 * Links[i].Fee))
                    .Select(path => new Route(path))];
        }
        return routes;
    }

    // A ship's normal route depends on the ports, cargo and speed. Compare
    // routes before reserving any capacity, so an unavailable shortcut cannot
    // consume traffic or fees just because it had the shortest sailing time.
    internal readonly record struct Voyage(FreightCourse.Point From, FreightCourse.Point To, string Traffic);

    private static double Travel(Route route, Voyage? trip) => trip is { } voyage
        ? FreightCourse.Days(voyage.From, voyage.To, route.Days, route.Track, voyage.Traffic)
        : route.Days;

    internal static ImmutableArray<string> Corridor(Basin from, Basin to, Voyage? trip = null)
    {
        var routes = Routes[(from, to)];
        if (routes.Length == 0) return [];
        if (routes.Length == 1 || trip == null) return routes[0].Via;
        var lowest = double.PositiveInfinity;
        var normal = routes[0];
        foreach (var route in routes)
        {
            var cost = Travel(route, trip) + 10 * route.Fee;
            if (cost < lowest) (lowest, normal) = (cost, route);
        }
        return normal.Via;
    }

    private double Wait(int i)
    {
        if (Links[i].Capacity == 0 || _available[i] <= 0) return 0;
        var load = _used[i] / _available[i];
        return 6 * Math.Pow(load, 4) + 10 * (1 - _available[i] / Links[i].Capacity);
    }

    internal readonly record struct Booking(double Slots, double Days, double Fees, double Insurance, bool Rerouted, ImmutableArray<string> Via, double Delay);
    internal IEnumerable<Booking> Book(Basin from, Basin to, double requested, Voyage? trip = null)
    {
        if (requested <= 1e-12) yield break;
        var paths = Routes[(from, to)];
        if (paths.Length == 0) yield break;
        if (from == to)
        {
            yield return new(requested, Travel(paths[0], trip), 0, 0, false, [], 0);
            yield break;
        }
        // Each split exhausts a passage or finishes the load. A single scan
        // avoids sorting the alternatives and updates the cost of shared legs
        // after a partial booking. Equal prices preserve catalogue order.
        while (requested > 1e-12)
        {
            var basePrice = double.PositiveInfinity;
            var best = double.PositiveInfinity;
            Route? normal = null, selected = null;
            double slots = 0, days = 0, insurance = 0;
            foreach (var route in paths)
            {
                var duration = Travel(route, trip);
                var price = duration + 10 * route.Fee;
                if (price < basePrice) (basePrice, normal) = (price, route);
                if (price >= best) continue;
                var space = requested;
                var risk = 0d;
                foreach (var i in route.Path)
                {
                    space = Math.Min(space, _available[i] - _used[i]);
                    if (space <= 1e-12) break;
                    risk += _premium[i];
                    price += Wait(i);
                }
                price += 10 * risk;
                if (space <= 1e-12 || price >= best) continue;
                (best, selected, slots, days, insurance) = (price, route, space, duration, risk);
            }
            if (selected == null) yield break;
            requested -= slots;
            var delay = 0d;
            foreach (var i in selected.Path)
            {
                _used[i] += slots;
                delay += Wait(i);
            }
            yield return new(slots, days + delay, slots * selected.Fee, slots * insurance,
                selected != normal, selected.Via, delay);
        }
    }

    // A prior booking already paid for its corridor. Only a new closure ahead
    // of the cargo can invalidate it. Never send a ship back to its origin.
    internal bool Affected(CargoBatch batch)
    {
        if (!_hasClosure) return false;
        for (var i = batch.Passed; i < batch.Via.Length; i++)
            if (_available[PassageIndex[batch.Via[i]]] <= 0) return true;
        return false;
    }

    internal (Basin Area, bool Blocked) Locate(Basin from, ImmutableArray<string> via, int passed)
    {
        var at = from;
        for (var i = 0; i < via.Length; i++)
        {
            var index = PassageIndex[via[i]];
            var link = Links[index];
            if (i < passed) at = link.A == at ? link.B : link.A;
            else if (_available[index] <= 0) return (at, true);
        }
        return (at, false);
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
