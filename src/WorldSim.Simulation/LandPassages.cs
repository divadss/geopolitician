using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

// Freight connecting two industrial hubs through a single transit market.
// Read only actual land links. Adjacent but disconnected regions (islands,
// enclaves) cannot connect a pair of borders. Distances are km.
internal sealed class LandPassages
{
    private readonly record struct Journey(int Via, double Km, ImmutableArray<string> Regions);
    private const double RangeKm = 1800;
    private const double TransitShare = .05;
    private readonly Dictionary<(int From, int To), List<Journey>> _paths = [];
    private readonly HashSet<(int From, int To)> _adjacent = [];
    private readonly int[] _owners;
    private readonly Scenario _scenario;
    private LandPassages? _last;

    internal LandPassages(Scenario scenario, int[]? owners = null)
    {
        _scenario = scenario;
        var regions = scenario.Countries.SelectMany(c => c.Regions).ToArray();
        _owners = owners ?? [.. scenario.Countries.Index().SelectMany(r => r.Item.Regions.Select(_ => r.Index))];
        var index = regions.Index().ToDictionary(r => r.Item.Id, r => r.Index);
        var links = regions.Select(_ => new List<(int To, double Km)>()).ToArray();
        var crossings = new List<(int From, int To, double Km)>();
        void Link(int from, int to, double km)
        {
            links[from].Add((to, km));
            if (_owners[from] == _owners[to]) return;
            _adjacent.Add((_owners[from], _owners[to]));
            crossings.Add((from, to, km));
        }
        foreach (var (a, b) in Exposure.LandCrossings(scenario))
        {
            if (!index.TryGetValue(a, out var i) || !index.TryGetValue(b, out var j)) continue;
            var km = FreightCourse.Distance(new(regions[i].Longitude, regions[i].Latitude), new(regions[j].Longitude, regions[j].Latitude));
            Link(i, j, km);
            Link(j, i, km);
        }
        var pending = new PriorityQueue<int, double>();
        var home = Enumerable.Repeat(double.PositiveInfinity, regions.Length).ToArray();
        var distance = new double[regions.Length];
        var towardHub = new int[regions.Length];
        var towardOrigin = new int[regions.Length];
        void Visit(int place, int previous, double km, double[] costs, int[] back)
        {
            if (km >= costs[place] || km > RangeKm) return;
            costs[place] = km;
            back[place] = previous;
            pending.Enqueue(place, km);
        }

        // First pass measures the domestic approaches from each industrial hub.
        foreach (var country in Enumerable.Range(0, regions.Length).GroupBy(i => _owners[i]))
        {
            var hub = country.OrderByDescending(i => regions[i].MonthlyOutputMillions * regions[i].IndustrialShare)
                .ThenByDescending(i => regions[i].MonthlyOutputMillions).First();
            Visit(hub, -1, 0, home, towardHub);
        }
        while (pending.TryDequeue(out var i, out var km))
        {
            if (km > home[i]) continue;
            foreach (var (to, leg) in links[i])
                if (_owners[i] == _owners[to]) Visit(to, i, km + leg, home, towardHub);
        }

        // For each origin, seed every reachable first border. The inner
        // search remains inside its transit market until the exit crossing.
        var best = new Dictionary<(int End, int Via), (double Km, int Exit, int Entry)>();
        foreach (var group in crossings.GroupBy(c => _owners[c.From]))
        {
            var start = group.Key;
            Array.Fill(distance, double.PositiveInfinity);
            best.Clear();
            foreach (var (from, to, leg) in group) Visit(to, from, home[from] + leg, distance, towardOrigin);
            while (pending.TryDequeue(out var i, out var km))
            {
                if (km > distance[i]) continue;
                var via = _owners[i];
                foreach (var (j, leg) in links[i])
                {
                    var end = _owners[j];
                    if (end == via)
                    {
                        Visit(j, i, km + leg, distance, towardOrigin);
                        continue;
                    }
                    if (end == start || _adjacent.Contains((start, end))) continue;
                    var route = km + leg + home[j];
                    if (route <= RangeKm && (!best.TryGetValue((end, via), out var old) || route < old.Km))
                        best[(end, via)] = (route, i, j);
                }
            }
            foreach (var ((end, via), (km, exit, entry)) in best)
            {
                // Keep the regions which established this route. Joining the
                // national centroids may draw it through a fourth country.
                var chain = new List<string>();
                for (var i = exit; i >= 0; i = _owners[i] == via ? towardOrigin[i] : towardHub[i])
                    chain.Add(regions[i].Id);
                chain.Reverse();
                for (var i = entry; i >= 0; i = towardHub[i]) chain.Add(regions[i].Id);
                if (!_paths.TryGetValue((start, end), out var list)) _paths.Add((start, end), list = []);
                list.Add(new(via, km, [.. chain]));
            }
        }
    }

    // The topology depends on the accounting map, not the current day or
    // prices. Retain at most the initial and the most recent partition.
    internal LandPassages ForOwners(int[] owners)
    {
        if (_owners.AsSpan().SequenceEqual(owners)) return this;
        var latest = Volatile.Read(ref _last);
        if (latest != null && latest._owners.AsSpan().SequenceEqual(owners)) return latest;
        latest = new(_scenario, owners);
        Volatile.Write(ref _last, latest);
        return latest;
    }

    internal bool Adjacent(int from, int to) => _adjacent.Contains((from, to));

    internal sealed class Month(LandPassages map, WorldState world, double[]? costs, IReadOnlySet<string> wars)
    {
        private readonly HashSet<string>? _embargoes = TransitRoutes.Bilateral(world, "embargo");
        private readonly HashSet<string>? _transit = TransitRoutes.Bilateral(world, "transit");
        private readonly Dictionary<int, double> _remaining = [];
        private readonly int _days = DateTime.DaysInMonth(world.Date.Year, world.Date.Month);

        private double Access(CountryState a, CountryState b)
        {
            var key = BilateralDiplomacy.Key(a.Id, b.Id);
            if (wars.Contains(key) || _embargoes?.Contains(key) == true) return 0;
            var border = Math.Min(CivilRelations.Access(a, b.Id), CivilRelations.Access(b, a.Id));
            return Math.Min(1, border * (_transit?.Contains(key) == true ? 1.15 : 1));
        }

        // A pre-contracted food corridor uses its own handling capacity.
        // The road leg from the port still needs every intervening border.
        internal double GatewayAccess(int from, int to)
        {
            if (from == to) return 1;
            var a = world.Countries[from];
            var b = world.Countries[to];
            var pair = BilateralDiplomacy.Key(a.Id, b.Id);
            if (wars.Contains(pair) || _embargoes?.Contains(pair) == true) return 0;
            if (map.Adjacent(from, to)) return Access(a, b);
            if (!map._paths.TryGetValue((from, to), out var paths)) return 0;
            var best = 0d;
            foreach (var path in paths)
            {
                var via = world.Countries[path.Via];
                if (via.Institutions?.HasState != true || via.Institutions.UsesMoney == false) continue;
                var both = Math.Min(Access(a, via), Access(via, b));
                best = Math.Max(best, both * (1 - (via.Access?.Isolation ?? 0)));
            }
            return best;
        }

        internal TransitDelivery? Book(int from, int to, double value)
        {
            if (value <= 0 || !map._paths.TryGetValue((from, to), out var paths)) return default;
            var best = 0d;
            Journey? selected = null;
            var duration = 0d;
            var a = world.Countries[from];
            var b = world.Countries[to];
            var contract = BilateralDiplomacy.Key(a.Id, b.Id);
            if (wars.Contains(contract) || _embargoes?.Contains(contract) == true) return default;
            foreach (var path in paths)
            {
                var suitability = Math.Clamp(1 - path.Km / RangeKm, 0, 1);
                if (suitability <= 0) continue;
                var i = path.Via;
                var via = world.Countries[i];
                if (via.Institutions?.HasState != true || via.Institutions.UsesMoney == false) continue;
                var entry = Access(a, via);
                var exit = Access(via, b);
                var access = Math.Min(entry, exit) * (1 - (via.Access?.Isolation ?? 0));
                if (access <= 0) continue;
                var factor = Math.Clamp(2 - (costs?[i] ?? 1), .5, 1.1);
                if (!_remaining.TryGetValue(i, out var capacity))
                {
                    // Divert only a small fraction of observed monthly trade.
                    // Neither an order nor a closed border establishes capacity.
                    var account = via.EconomyReport?.External;
                    capacity = TransitShare * ((account?.ImportsUsd ?? 0) + (account?.ExportsUsd ?? 0)) * factor;
                    _remaining[i] = capacity;
                }
                // A day for handling, road and rail line haul, and customs
                // at both crossings. Offer the early loading slots first.
                // Anything too late for same-month delivery keeps its normal
                // modes of transport, including the scheduled sea service.
                var days = 1 + path.Km / (350 * factor) + .5 / entry + .5 / exit;
                var window = Math.Clamp((_days - days) / FreightManifest.IndustrialWindow, 0, .9);
                var moved = Math.Min(capacity, value * Math.Min(window, access * factor * suitability));
                if (moved > best) (best, selected, duration) = (moved, path, days);
            }
            if (selected is not { } booked) return null;
            _remaining[booked.Via] -= best;
            return new(world.Countries[booked.Via].Id, best, new(booked.Regions, booked.Km, duration));
        }
    }
}
