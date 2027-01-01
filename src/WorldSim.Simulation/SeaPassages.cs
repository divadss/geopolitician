using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

// Port bookings use USD 10m lots. Passage capacity uses equivalent cargo
// tonnage, converted by vessel class separately from the value-based toll.
// Cost, sailing time and throughput are game estimates, not charted navigation data.
internal sealed partial class SeaPassages
{
    internal const double TonnesPerUnit = 20_000;
    internal enum Basin { Atlantic, Baltic, Mediterranean, Black, Red, Gulf, Indian, EastAsia, PacificAmerica, Caspian, NorthSea, SouthChina, JapanSea, Celebes, Arctic, Arafura }
    internal sealed record Leg(Basin A, Basin B, string Name, double Days, double Capacity, double Fee);
    private static readonly Leg[] Links =
    [
        new(Basin.Mediterranean, Basin.Red, "Suez", 3, 1400, .24),
        new(Basin.Atlantic, Basin.PacificAmerica, "Panama", 5, 1100, .075),
        new(Basin.Indian, Basin.SouthChina, "Malacca", 6, 5400, 0),
        new(Basin.Gulf, Basin.Indian, "Hormuz", 2, 4000, 0),
        new(Basin.Black, Basin.Mediterranean, "Bosporus & Dardanelles", 2, 2300, 0),
        new(Basin.Atlantic, Basin.Mediterranean, "Gibraltar", 4, 4800, 0),
        new(Basin.Red, Basin.Indian, "Bab-el-Mandeb", 3, 3400, 0),
        new(Basin.Baltic, Basin.NorthSea, "Danish straits", 2, 2900, 0),
        new(Basin.Atlantic, Basin.Indian, "Cape of Good Hope", 21, 0, 0),
        new(Basin.Atlantic, Basin.PacificAmerica, "Cape Horn", 25, 0, 0),
        new(Basin.Indian, Basin.SouthChina, "Sunda", 10, 950, 0),
        new(Basin.EastAsia, Basin.PacificAmerica, "Pacific", 15, 0, 0),
        new(Basin.NorthSea, Basin.Atlantic, "Dover", 1, 6200, 0),
        new(Basin.NorthSea, Basin.Atlantic, "North Scotland", 5, 0, 0),
        new(Basin.Baltic, Basin.NorthSea, "Kiel", 1, 520, .045),
        new(Basin.SouthChina, Basin.EastAsia, "Taiwan", 2, 6500, 0),
        new(Basin.SouthChina, Basin.EastAsia, "Philippine Sea", 4, 0, 0),
        new(Basin.JapanSea, Basin.EastAsia, "Korea", 1, 2900, 0),
        new(Basin.JapanSea, Basin.EastAsia, "Tsugaru", 3, 0, 0),
        new(Basin.Atlantic, Basin.Arctic, "Northern Sea Route", 15, 45, 0),
        new(Basin.Arctic, Basin.EastAsia, "Bering", 8, 390, 0),
        new(Basin.Indian, Basin.Celebes, "Lombok", 7, 1800, 0),
        new(Basin.Celebes, Basin.EastAsia, "Makassar", 4, 1800, 0),
        new(Basin.Indian, Basin.Arafura, "Torres", 6, 480, 0),
        new(Basin.Arafura, Basin.EastAsia, "Coral Sea", 12, 0, 0),
        new(Basin.Atlantic, Basin.PacificAmerica, "Magellan", 23, 410, 0)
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
        public readonly bool Seasonal;

        internal Route(int[] path)
        {
            Path = path;
            Via = [.. path.Select(i => Links[i].Name)];
            Track = new(Via);
            Days = 2 + path.Sum(i => Links[i].Days);
            Fee = path.Sum(i => Links[i].Fee);
            Seasonal = Via.Contains("Northern Sea Route");
        }
    }

    private static readonly Dictionary<(Basin, Basin), Route[]> Routes = BuildRoutes();
    private static readonly Dictionary<string, int> PassageIndex = Links.Index().ToDictionary(p => p.Item.Name, p => p.Index);
    private readonly double[] _capacity = [.. Links.Select(l => l.Capacity)];
    private readonly double[] _available = new double[Links.Length];
    private readonly double[] _used = new double[Links.Length];

    private readonly double[] _premium = new double[Links.Length];
    private readonly bool _hasClosure;

    private static double Ice(DateOnly month) => month.Month switch { 8 or 9 => 1d, 7 or 10 => .38, _ => 0 };

    internal SeaPassages(DateOnly month, IReadOnlyDictionary<string, double>? restrictions = null, int seed = 2000,
        InternationalMonth? international = null, Scenario? scenario = null, WorldState? world = null)
    {
        _month = month;
        for (var i = 0; i < Links.Length; i++)
        {
            var link = Links[i];
            // Calendar-keyed draw is stable on replay and independent of request order.
            uint draw = unchecked((uint)(month.DayNumber * 397 + i + seed * 7919));
            draw = unchecked((draw ^ (draw >> 16)) * 0x7feb352du);
            draw = unchecked((draw ^ (draw >> 15)) * 0x846ca68bu);
            var exposure = link.Fee > 0 ? 1.4 : link.Capacity > 3000 ? .8 : .45;
            var lost = ((draw % 10000) / exposure) switch { < 4 => 1d, < 65 => .6, < 180 => .2, _ => 0 };
            if (restrictions?.TryGetValue(link.Name, out var restriction) == true) lost = Math.Clamp(restriction, 0, 1);
            if (international?.Shipping.FirstOrDefault(s => s.Passage == link.Name) is { } crisis)
            {
                var risk = crisis.Threat * (1 - .65 * crisis.Protection);
                lost = 1 - (1 - lost) * (1 - .6 * risk);
                _premium[i] = .12 * risk;
            }
            _available[i] = link.Capacity == 0 ? double.PositiveInfinity : link.Capacity * (1 - lost);
            if (link.Name == "Northern Sea Route") _available[i] *= Ice(month);
        }
        if (world != null && scenario != null) Govern(scenario, world, restrictions);
        _hasClosure = _available.Contains(0d) || _status.Any(c => c?.TradeBans.Length > 0);
    }

    internal SeaPassages(SeaPassages source)
    {
        _month = source._month;
        _hasClosure = source._hasClosure;
        source._status.CopyTo(_status, 0);
        source._capacity.CopyTo(_capacity, 0);
        source._fees.CopyTo(_fees, 0);
        _diversions = new(source._diversions);
        _cargo = new(source._cargo);
        _through = new(source._through);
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
    internal readonly record struct Voyage(FreightCourse.Point From, FreightCourse.Point To, string Traffic,
        double UnitPrice = 0, FreightCourse.Point? Origin = null, double? SmallHullShare = null);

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
            // The normal corridor must be available all year. The ice route
            // competes for actual bookings during its navigation window.
            if (route.Seasonal && from != Basin.Arctic && to != Basin.Arctic || route.Days >= lowest) continue;
            var cost = Travel(route, trip) + 10 * route.Fee;
            if (cost < lowest) (lowest, normal) = (cost, route);
        }
        return normal.Via;
    }

    private double Wait(int i)
    {
        if (Links[i].Capacity == 0 || _available[i] <= 0) return 0;
        var load = _used[i] / _available[i];
        return 6 * Math.Pow(load, 4) + 10 * (1 - _available[i] / _capacity[i]);
    }

    internal readonly record struct Booking(double Slots, double Days, double Fees, double Insurance, bool Rerouted, ImmutableArray<string> Via, double Delay, double Tonnes, double? SmallHullShare = null);
    internal IEnumerable<Booking> Book(Basin from, Basin to, double requested, Voyage? trip = null, string? seller = null, string? buyer = null)
    {
        if (requested <= 1e-12) yield break;
        var paths = Routes[(from, to)];
        if (paths.Length == 0) yield break;
        var vessel = Vessel(trip?.Traffic, from, to, trip);
        if (from == to)
        {
            Record([], requested * 10, seller);
            if (buyer != seller) Record([], requested * 10, buyer);
            yield return new(requested, Travel(paths[0], trip), 0, 0, false, [], 0, requested * vessel.Weight * TonnesPerUnit);
            yield break;
        }
        // A bulk contract can use a mix of deep-draft and smaller
        // vessels. Each split exhausts a passage, a hull class or the load.
        var bulk = trip?.Traffic is "oil" or "crude" or "coal";
        var coastal = bulk && Regional(from, to, trip);
        var small = coastal ? new Hull(9.1, 28, vessel.Weight) : new Hull(11.8, 32.2, vessel.Weight);
        var allowance = bulk ? requested * (trip?.SmallHullShare ??
            (coastal ? .9 : trip?.Traffic == "coal" ? .75 : .45)) : 0;
        while (requested > 1e-12)
        {
            var basePrice = double.PositiveInfinity;
            var best = double.PositiveInfinity;
            Route? normal = null, selected = null;
            double slots = 0, days = 0, insurance = 0;
            foreach (var route in paths)
            {
                if (route.Days >= best && route.Days >= basePrice) continue;
                if (route.Seasonal && Ice(_month) == 0 && from != Basin.Arctic && to != Basin.Arctic) continue;
                var duration = Travel(route, trip);
                var price = duration;
                foreach (var i in route.Path) price += 10 * (_status[i]?.Fee ?? Links[i].Fee);
                if (price < basePrice && (!route.Seasonal || from == Basin.Arctic || to == Basin.Arctic))
                    (basePrice, normal) = (price, route);
                if (price >= best) continue;
                var space = requested;
                var risk = 0d;
                foreach (var i in route.Path)
                {
                    if (_status[i] is { } c)
                    {
                        if (Denied(c, seller, buyer)) { space = 0; break; }
                        if (!Fits(c, vessel))
                            space = Fits(c, small) ? Math.Min(space, allowance) : 0;
                    }
                    space = Math.Min(space, (_available[i] - _used[i]) / vessel.Weight);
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
            // Use deep-draft capacity first on unrestricted routes.
            var light = Math.Max(0, allowance - requested);
            if (bulk)
            {
                foreach (var i in selected.Path)
                    if (_status[i] is { } c && !Fits(c, vessel)) { light = slots; break; }
                light = Math.Min(light, slots);
                allowance = Math.Max(0, allowance - light);
            }
            var delay = 0d;
            var fees = 0d;
            if (normal != null && selected != normal)
                foreach (var i in normal.Path)
                    if (!selected.Path.Contains(i))
                        _diversions[(i, selected)] = _diversions.GetValueOrDefault((i, selected)) + slots * 10;
            Record(selected.Path, slots * 10, seller);
            if (buyer != seller) Record(selected.Path, slots * 10, buyer);
            foreach (var i in selected.Path)
            {
                _used[i] += slots * vessel.Weight;
                var charge = slots * (_status[i]?.Fee ?? Links[i].Fee);
                _fees[i] += charge;
                fees += charge;
                delay += Wait(i);
            }
            yield return new(slots, days + delay, fees, slots * insurance,
                selected != normal, selected.Via, delay, slots * vessel.Weight * TonnesPerUnit, bulk ? light / slots : null);
        }
    }

    // A prior booking already paid for its corridor. Only a new closure ahead
    // of the cargo can invalidate it. Never send a ship back to its origin.
    internal bool Affected(CargoBatch batch)
    {
        if (!_hasClosure) return false;
        for (var i = batch.Passed; i < batch.Via.Length; i++)
            if (Closed(batch.Via[i], batch.Order)) return true;
        return false;
    }

    private bool Closed(string name, CargoOrder order)
    {
        var i = PassageIndex[name];
        return _available[i] <= 0 || _status[i] is { } c && Denied(c, order.Seller, order.Buyer);
    }

    internal (Basin Area, bool Blocked) Locate(Basin from, ImmutableArray<string> via, int passed, CargoOrder order = default)
    {
        var at = from;
        for (var i = 0; i < via.Length; i++)
        {
            var index = PassageIndex[via[i]];
            var link = Links[index];
            if (i < passed) at = link.A == at ? link.B : link.A;
            else if (Closed(via[i], order)) return (at, true);
        }
        return (at, false);
    }

    internal ImmutableArray<PassageReport> Report() => [.. Links.Select((l, i) => (l, i))
        .Where(x => x.l.Capacity > 0).Select(x => new PassageReport(x.l.Name, _capacity[x.i],
            _available[x.i], _used[x.i], _fees[x.i], Wait(x.i), 1 - _available[x.i] / _capacity[x.i]) { Channel = Close(x.i) })];

    // Basin boundaries follow the coast and the two canal divides. A change
    // of sovereignty cannot move the same quay to a different sea. The
    // Caspian is a separate, explicitly landlocked terminal network.
    internal static Basin Area(double lon, double lat)
    {
        if (lat is > 53 and < 67 && lon < 32 && lon > (lat < 54.8 ? 10 : lat < 56.1 ? 9.5 : lat < 62 ? 13 : 16))
            return Basin.Baltic;
        if (lon is > -3 and < 13 && lat is > 50.95 and < 60) return Basin.NorthSea;
        if (lat > 68 && lon is > 45 and < 180) return Basin.Arctic;
        if (lon is >= 117 and < 125 && lat is >= -5 and < 5) return Basin.Celebes;
        if (lon is >= 100 and < 121.8 && lat is >= -8 and < 23.8) return Basin.SouthChina;
        if (lon is >= 128.5 and < 141 && lat > 34.4 && lat < 49 &&
            lon < (lat < 35.5 ? 130 + (lat - 34) * 1.15 : lat < 39 ? 135.5 + (lat - 35.5) * 1.6 : 141)) return Basin.JapanSea;
        if (lon is >= 142 and < 155 && lat is >= -27 and < -7) return Basin.Arafura;
        if (lon is > 26 and < 43 && lat is > 41.1 and < 49) return Basin.Black;
        if (lon is > 46 and < 56.4 && lat is > 23 and < 32) return Basin.Gulf;
        if (lon is > 31 and < 43.5 && lat is > 12.5 and < 30.6) return Basin.Red;
        if (lon is > -5.6 and < 37 && lat is >= 30.6 and < 46.5 && (lon > 1 || lat < 42.6))
            return Basin.Mediterranean;
        if (lon is < -65 and > -170)
        {
            // Trace the continental divide between the two coasts rather
            // than classifying an entire isthmus by the latitude of one port.
            var divide = lat switch
            {
                > 68 => -170,
                > 35 => -106,
                > 23 => -101,
                > 18 => -96 - (lat - 18),
                > 14 => -89 - 1.75 * (lat - 14),
                > 9.16 => -79.8 - 1.9 * (lat - 9.16),
                > 7 => -79.8 + (9.16 - lat) * 1.5,
                > -10 => -75,
                _ => -68
            };
            if (lon < divide && (lon > -140 || lat > 48)) return Basin.PacificAmerica;
        }
        if (lon > 100 && (lat > -10 || lon > 125) || lon < -140) return Basin.EastAsia;
        if (lon >= 20 && lat < 32) return Basin.Indian;
        return Basin.Atlantic;
    }
}
