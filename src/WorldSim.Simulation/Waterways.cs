using WorldSim.Core;

namespace WorldSim.Simulation;

// Stations sharing a key meet on the water. A suffix separates basins or
// reaches on opposite sides of an impassable obstacle in the same region.
internal static class Waterways
{
    internal sealed record Station(string Key, string Region, bool Quay, bool Sea, bool Bulk);
    internal sealed record Reach(Station A, Station B, string Name, double Tonnes, string Regime, bool Lock);

    internal static readonly Reach[] Reaches;
    internal static readonly Dictionary<string, string> Names;
    internal static readonly Dictionary<(string, string), Reach[]> Crossings;

    static Waterways()
    {
        using var file = typeof(Waterways).Assembly.GetManifestResourceStream("waterways-2000.csv")!;
        using var reader = new StreamReader(file);
        reader.ReadLine();
        var rows = new List<Reach>();
        while (reader.ReadLine() is { } line)
        {
            var fields = line.Split(',');
            if (fields.Length != 4 || fields[0].Length == 0 || !fields[3].Contains(' '))
                throw new InvalidDataException(line);
            var capacity = 1000d * int.Parse(fields[1], System.Globalization.CultureInfo.InvariantCulture);
            var regime = fields[2];
            if (capacity <= 0 || regime is not ("cold" or "normal" or "seasonal" or "tropical" or "canal"))
                throw new InvalidDataException(line);
            Station? last = null;
            foreach (var token in fields[3].Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                var key = token.TrimEnd('!', '*', '^', '+');
                if (key.Length == 0 || key == last?.Key) throw new InvalidDataException(line);
                var sea = token.Contains('!');
                var bulk = token.Contains('+');
                var next = new Station(key, key.Split(':')[0], sea || bulk || token.Contains('*'), sea, bulk);
                if (last != null)
                    rows.Add(new(last, next, fields[0], capacity, regime, regime == "canal" || token.Contains('^')));
                last = next;
            }
        }
        Reaches = [.. rows];
        var directions = rows.SelectMany(r => new[] { (r.A, r.B, r), (r.B, r.A, r) }).ToArray();
        Names = directions.GroupBy(d => d.Item1.Region).ToDictionary(g => g.Key,
            g => string.Join(" · ", g.Select(d => d.Item3.Name).Distinct()));
        Crossings = directions.GroupBy(d => (d.Item1.Region, d.Item2.Region))
            .ToDictionary(g => g.Key, g => g.Select(d => d.Item3).Distinct().ToArray());
    }

    internal static double Season(string regime, int month, double latitude)
    {
        var local = latitude < 0 ? (month + 5) % 12 + 1 : month;
        return regime switch
        {
            "cold" when local is 12 or <= 3 => 0,
            "cold" when local is 4 or 11 => .35,
            "seasonal" => .75,
            "canal" => .93,
            _ => 1
        };
    }
}

// One monthly ledger for both directions, all products and transhipments.
// Civilian traffic cannot consume the 10% emergency reserve used by MarchBoard.
internal sealed class WaterwayMonth
{
    private sealed class Dock(int region, string country)
    {
        internal readonly int Region = region;
        internal readonly string Country = country;
        internal readonly List<(Dock To, Channel Via)> Links = [];
        internal bool Sea, Quay, Bulk;
        internal double Capacity, Handled, Through;
        internal double Room => Math.Max(0, Capacity - Handled);
        internal Dock? Basin;
        // Scratch space for a single search within this monthly ledger.
        internal long Search;
        internal int Depth;
        internal Dock? From;
        internal Channel? Via;
    }

    private sealed class Channel(double capacity, bool gate)
    {
        internal double Room = capacity;
        internal readonly bool Lock = gate;
    }

    private sealed record Route(Dock Start, Dock End, Channel[] Edges, Dock[] Stops)
    {
        internal int Locks => Edges.Count(c => c.Lock);
        internal double Room => Math.Min(Math.Min(Start.Room, End.Room), Edges.Min(e => e.Room));
        internal double Book(double demand)
        {
            var sent = Math.Min(Math.Max(0, demand), Room);
            Start.Handled += sent;
            End.Handled += sent;
            foreach (var c in Edges) c.Room -= sent;
            foreach (var port in Stops) port.Through += sent;
            return sent;
        }
    }

    private readonly Dictionary<int, Dock[]> docks;
    internal readonly Dictionary<int, double> IndustryTkm = [];
    private readonly Dictionary<string, Dock[]> byCountry;
    private readonly Dictionary<(string, string), Route?> corridors = [];
    private readonly Dictionary<int, Route> local = [];
    private readonly Dictionary<int, Route> gateways = [];
    private readonly Dictionary<int, (double Water, string? Reason, double Damage)> status = [];
    private readonly Dictionary<string, CountryState> countries;
    private readonly IReadOnlySet<string> wars;
    private readonly RegionDefinition[] regions;
    private readonly Dictionary<(string, string), double> access = [];
    private readonly Queue<Dock> pending = [];
    private long search;

    internal WaterwayMonth(Scenario scenario, WorldState world, DateOnly month, RegionDefinition[] regions,
        Dictionary<string, int> index, int[] owners, (double Temperature, double Runoff)[] weather)
    {
        this.regions = regions;
        countries = world.Countries.ToDictionary(c => c.Id);
        wars = WarCoalition.HostilePairs(world.Security);
        var closed = (world.Security?.BufferRegions ?? []).ToHashSet();
        foreach (var o in world.Security?.Occupations ?? [])
            if (o.CessionOn == null && o.WithdrawalOn == null && o.Controller != o.Sovereign) closed.Add(o.RegionId);
        foreach (var war in world.Security?.Disputes ?? [])
            if (war.WarSince != null && war.PeaceOn == null)
                foreach (var battle in war.Battles)
                    if (battle.ClosedOn == null && battle.CeasefireUntil == null) closed.Add(battle.RegionId);
        var damage = new Dictionary<string, double>();
        var portPressure = new Dictionary<string, double>();
        foreach (var force in world.Security?.Defense ?? [])
        {
            foreach (var site in force.Disruptions ?? [])
            {
                var hit = StrikeOperations.Damage(force, site.Region, month);
                damage[site.Region] = Math.Max(damage.GetValueOrDefault(site.Region), Math.Max(hit.Port, hit.Transit));
            }
            if (force.Approaches is { } risk)
                foreach (var t in scenario.CivilTransport?.Terminals ?? [])
                    if (t.Mode == "port" && index.TryGetValue(t.RegionId, out var i) && world.Countries[owners[i]].Id == force.CountryId)
                        portPressure[t.RegionId] = Math.Max(portPressure.GetValueOrDefault(t.RegionId), 1 - MaritimeTrade.PortAvailability(risk, t.Id));
        }
        var nodes = new Dictionary<string, Dock>();
        Dock Node(Waterways.Station s, int i)
        {
            if (!nodes.TryGetValue(s.Key, out var d)) nodes.Add(s.Key, d = new(i, world.Countries[owners[i]].Id));
            d.Sea |= s.Sea;
            d.Bulk |= s.Bulk;
            d.Quay |= s.Quay;
            return d;
        }

        double Water(int i, Waterways.Reach edge)
        {
            var r = regions[i];
            var w = weather[owners[i]];
            var (water, reason) = TransportMonth.Navigation(month.Month, r.Latitude, w.Temperature, w.Runoff,
                RandomEventCalendar.Sample(scenario.EventSeed, month, "water-level", edge.Name));
            var season = Waterways.Season(edge.Regime, month.Month, r.Latitude);
            var drought = world.Regions[i].Community?.DroughtStress ?? 0;
            if (edge.Regime == "seasonal") season *= Math.Clamp(w.Runoff, .15, 1.33);
            if (season == 0) reason = "ice";
            else if (reason == null && drought > .55) reason = "drought";
            var loss = Math.Clamp(Math.Max(damage.GetValueOrDefault(r.Id), InfrastructureLedger.Transport(world.Regions[i])), 0, 1);
            if (closed.Contains(r.Id)) { reason = "blockade"; water = 0; }
            else if (loss > .2 && reason == null) reason = "damage";
            var effective = water * season * Math.Clamp(1 - .68 * drought, .2, 1) * (1 - loss);
            if (!status.TryGetValue(i, out var prior) || prior.Water < effective) status[i] = (effective, reason, loss);
            return effective;
        }

        foreach (var edge in Waterways.Reaches)
        {
            if (!index.TryGetValue(edge.A.Region, out var a) || !index.TryGetValue(edge.B.Region, out var b)) continue;
            var first = Node(edge.A, a);
            var last = Node(edge.B, b);
            var water = Math.Min(Water(a, edge), Water(b, edge));
            var upgrade = ((world.Regions[a].Transport?.WaterwayImprovement ?? 0) +
                (world.Regions[b].Transport?.WaterwayImprovement ?? 0)) / 200;
            var cap = .9 * edge.Tonnes * water * (edge.Lock ? .72 : 1) * (1 + upgrade) * Access(first.Country, last.Country);
            var channel = new Channel(cap, edge.Lock);
            first.Links.Add((last, channel));
            last.Links.Add((first, channel));
            first.Capacity = Math.Max(first.Capacity, cap);
            last.Capacity = Math.Max(last.Capacity, cap);
        }
        foreach (var d in nodes.Values)
        {
            var n = world.Regions[d.Region].Transport;
            var rail = n == null ? 0 : TransportMonth.Rail(n);
            d.Capacity *= (d.Quay ? .8 : .24) + .18 * rail + (n?.WaterwayImprovement ?? 0) / 200;
            if (d.Sea) d.Capacity *= 1 - portPressure.GetValueOrDefault(regions[d.Region].Id);
        }
        docks = nodes.Values.GroupBy(d => d.Region).ToDictionary(g => g.Key, g => g.ToArray());
        byCountry = nodes.Values.GroupBy(d => d.Country).ToDictionary(g => g.Key, g => g.ToArray());
        // Channel capacity only falls as cargo is booked. Separate basins
        // cannot become connected during this settlement. In particular,
        // two unconnected docks in one region do not constitute a canal.
        foreach (var first in nodes.Values)
        {
            if (first.Basin != null) continue;
            first.Basin = first;
            pending.Enqueue(first);
            while (pending.TryDequeue(out var here))
                foreach (var (next, channel) in here.Links)
                {
                    if (channel.Room <= 0 || next.Basin != null) continue;
                    next.Basin = first;
                    pending.Enqueue(next);
                }
        }
        foreach (var (i, start) in docks)
        {
            // Several independent basins may serve one region. Never join
            // them by travelling across the region without an explicit canal.
            foreach (var dock in start)
            {
                if (dock.Room <= 0) continue;
                if (Find([dock], null) is { } outlet &&
                    (!gateways.TryGetValue(i, out var current) || current.Room < outlet.Room))
                    gateways[i] = outlet;
                foreach (var (other, edge) in dock.Links)
                {
                    if (edge.Room <= 0 || other.Room <= 0) continue;
                    var route = new Route(dock, other, [edge], []);
                    if (!local.TryGetValue(i, out var best) || best.Room < route.Room) local[i] = route;
                }
            }
        }
    }

    private double Access(string a, string b)
    {
        if (a == b) return 1;
        if (access.TryGetValue((a, b), out var value)) return value;
        return access[(a, b)] = wars.Contains(BilateralDiplomacy.Key(a, b)) ? 0 :
            Math.Min(CivilRelations.Access(countries[a], b), CivilRelations.Access(countries[b], a));
    }

    private static bool Connected(Dock[] starts, Dock[] ends)
    {
        foreach (var start in starts)
            foreach (var end in ends)
                if (start.Basin == end.Basin) return true;
        return false;
    }

    // Without a buyer, look for a sea outlet. Otherwise accept the requested
    // destination region, or any dock in the buying country for trade quotes.
    private Route? Find(Dock[] starts, string? buyer, int? destination = null, bool direct = false)
    {
        // A stamp separates visits even if the last search returned early.
        // Re-evaluate the remaining dock and channel room on every search.
        search++;
        pending.Clear();
        var owner = starts[0].Country;
        foreach (var start in starts)
        {
            if (start.Room <= 0) continue;
            start.Search = search;
            start.Depth = 0;
            start.From = null;
            start.Via = null;
            pending.Enqueue(start);
        }
        while (pending.TryDequeue(out var here))
        {
            foreach (var (next, channel) in here.Links)
            {
                if (direct && next.Country != owner && next.Country != buyer) continue;
                if (channel.Room <= 0 || next.Search == search || Access(owner, next.Country) <= 0 ||
                    buyer != null && Access(buyer, next.Country) <= 0) continue;
                next.Search = search;
                next.Depth = here.Depth + 1;
                next.From = here;
                next.Via = channel;
                if (next.Room > 0 && (buyer == null ? next.Sea : destination != null ? next.Region == destination : next.Country == buyer))
                {
                    var path = new Channel[next.Depth];
                    var stops = new Dock[next.Depth - 1];
                    var cursor = next;
                    for (int i = 0; i < path.Length; i++)
                    {
                        path[i] = cursor.Via!;
                        cursor = cursor.From!;
                        if (i < stops.Length) stops[i] = cursor;
                    }
                    return new(cursor, next, path, stops);
                }
                pending.Enqueue(next);
            }
        }
        return null;
    }

    private Route? Corridor(string from, string to)
    {
        if (from == to || !byCountry.TryGetValue(from, out var start) || !byCountry.TryGetValue(to, out var end) ||
            !Connected(start, end)) return null;
        if (!corridors.TryGetValue((from, to), out var route))
            corridors[(from, to)] = route = Find(start, to);
        return route;
    }

    internal double Discount(string from, string to) => Corridor(from, to) is { Room: > 0 } route
        ? .12 / (1 + .03 * route.Edges.Length + .08 * route.Locks) * Math.Min(1, route.Room / 250000) : 0;

    // Mixed road and river offers can price the barge leg only where a
    // navigable connection exists without an unpriced transit country. These
    // are quotes against spare room after actual loads, not extra bookings.
    internal Dictionary<(string From, string To), double> DirectFreightDiscounts(
        IEnumerable<(string From, string To, double Goods)> offers)
    {
        var requests = new List<(string From, string To, Route Route)>();
        var demand = new RouteLoads();
        foreach (var (from, to, goods) in offers)
        {
            if (goods <= 0 || from == to || !byCountry.TryGetValue(from, out var start) ||
                !byCountry.TryGetValue(to, out var end) || !Connected(start, end) ||
                Find(start, to, direct: true) is not { Room: > 0 } route) continue;
            requests.Add((from, to, route));
            demand.Add(route, BargeTonnes(goods));
        }
        demand.Allocate();
        var result = new Dictionary<(string, string), double>(requests.Count);
        foreach (var (from, to, route) in requests)
            result[(from, to)] = .21 * demand.Share(route) / (1 + .03 * route.Edges.Length + .08 * route.Locks);
        return result;
    }

    // One million USD of mixed industrial cargo represents 1,000 tonnes.
    private static double BargeTonnes(double value) => value * 1000 * .20;

    internal double Industry(string from, string to, double value)
    {
        if (Corridor(from, to) is not { } path) return 0;
        var tonnes = path.Book(BargeTonnes(value));
        // Regional access and egress are already in the industrial settlement.
        // Split each additional 80 km barge leg equally between its two ends.
        void Add(Dock d, double km) => IndustryTkm[d.Region] = IndustryTkm.GetValueOrDefault(d.Region) + km * tonnes;
        Add(path.Start, 40);
        Add(path.End, 40);
        foreach (var stop in path.Stops) Add(stop, 80);
        return tonnes / 1000;
    }

    internal double Haul(int from, int to, double tonnes)
    {
        if (from == to || !docks.TryGetValue(from, out var start) || !docks.TryGetValue(to, out var end)) return 0;
        return Connected(start, end) ? Find(start, end[0].Country, to)?.Book(tonnes) ?? 0 : 0;
    }

    internal (double Water, string? Reason) Condition(int i)
    {
        var (water, reason, _) = status.GetValueOrDefault(i);
        if (water > 0 && !local.ContainsKey(i)) return (0, "closed");
        return (water, reason);
    }

    internal double Share(int i, bool inland)
    {
        if (!local.TryGetValue(i, out var route)) return 0;
        var cap = route.Room;
        var potential = (inland ? .045 : .095) + .13 * Math.Min(1, cap / 2400000);
        if (route.Start.Sea || route.End.Sea) potential += .06;
        if (route.Start.Bulk || route.End.Bulk)
        {
            // High-volume ocean hubs can consolidate multiple bulk consignments.
            potential += .18;
            if (route.Start.Sea || route.End.Sea) potential += .22 * Math.Min(1, cap / 3000000);
        }
        return status[i].Water * potential * (gateways.ContainsKey(i) || route.Start.Sea ? 1 : .65)
            * Math.Min(1, cap / 135000);
    }

    // Nearby producers can use a domestic terminal by road or rail. Keep at
    // least a quarter of the original work on land and charge it at the origin.
    internal double[] Feed(int[] owners, double[] work, double[] demand, double[] rail)
    {
        var requests = new List<(int Source, int Port, double Work)>();
        var hubs = local.Where(p => p.Value.Start.Quay && p.Value.Room > 0)
            .ToLookup(p => owners[p.Key], p => p.Key);
        for (var i = 0; i < regions.Length; i++)
        {
            if (work[i] <= 0 || docks.ContainsKey(i)) continue;
            var best = 0d;
            var port = -1;
            foreach (var j in hubs[owners[i]])
            {
                var km = Distance(regions[i], regions[j]);
                var terminal = local[j].Start;
                var range = (terminal.Bulk ? 260 : 115) + 120 * Math.Min(rail[i], rail[j]);
                if (km >= range) continue;
                // Locks increase the cost of switching modes on short feeder routes.
                var score = (1 - km / range) * Math.Min(1, local[j].Room / 250000) *
                    (terminal.Bulk ? 1 : .55) / (1 + local[j].Locks);
                if (score <= best) continue;
                best = score;
                port = j;
            }
            if (port < 0) continue;
            var amount = work[i] * .55 * best;
            requests.Add((i, port, amount));
            demand[port] += amount;
        }
        // Unserved producers keep their original work on road and rail.
        var served = Allocate(demand);
        foreach (var (source, port, amount) in requests)
        {
            var transfer = amount * (served[port] / demand[port]);
            work[source] -= transfer;
            work[port] += transfer;
        }
        return served;
    }

    private static double Distance(RegionDefinition origin, RegionDefinition dest)
    {
        var x = (origin.Longitude - dest.Longitude) * Math.Cos((origin.Latitude + dest.Latitude) * Math.PI / 360);
        var y = origin.Latitude - dest.Latitude;
        return Math.Max(45, 135 * Math.Sqrt(x * x + y * y));
    }

    // Allocate simultaneous requests proportionally at every shared bottleneck.
    private sealed class RouteLoads
    {
        private readonly Dictionary<Dock, double> quays = [];
        private readonly Dictionary<Channel, double> loads = [];

        internal void Add(Route route, double tonnes)
        {
            quays[route.Start] = quays.GetValueOrDefault(route.Start) + tonnes;
            quays[route.End] = quays.GetValueOrDefault(route.End) + tonnes;
            foreach (var link in route.Edges) loads[link] = loads.GetValueOrDefault(link) + tonnes;
        }

        internal void Allocate()
        {
            foreach (var quay in quays.Keys) quays[quay] = Math.Min(1, quay.Room / quays[quay]);
            foreach (var edge in loads.Keys) loads[edge] = Math.Min(1, edge.Room / loads[edge]);
        }

        internal double Share(Route route)
        {
            var scale = Math.Min(quays[route.Start], quays[route.End]);
            foreach (var edge in route.Edges) scale = Math.Min(scale, loads[edge]);
            return scale;
        }
    }

    // Already booked through traffic has priority over flexible local production.
    internal double[] Allocate(double[] demand)
    {
        var requests = new List<(int Region, Route Route, double Km, double Tonnes)>();
        var loads = new RouteLoads();
        foreach (var (i, near) in local)
        {
            if (demand[i] <= 0) continue;
            var distant = gateways.GetValueOrDefault(i);
            var share = distant == null ? 0 : .35;
            Request(near, 1 - share);
            if (distant != null) Request(distant, share);

            void Request(Route route, double fraction)
            {
                // Approximate winding distance between regional centres, bounded
                // for merged districts, parallel banks and long deltas.
                var km = 0d;
                var origin = regions[route.Start.Region];
                for (var j = route.Stops.Length - 1; j >= -1; j--)
                {
                    var dest = regions[j < 0 ? route.End.Region : route.Stops[j].Region];
                    km += Math.Clamp(Distance(origin, dest), 65, 550);
                    origin = dest;
                }
                var tonnes = demand[i] * fraction / km;
                requests.Add((i, route, km, tonnes));
                loads.Add(route, tonnes);
            }
        }
        loads.Allocate();
        var result = new double[demand.Length];
        foreach (var (i, route, km, tonnes) in requests)
        {
            result[i] += km * route.Book(tonnes * loads.Share(route));
        }
        return result;
    }

    internal RiverTraffic? Report(int i)
    {
        if (!docks.TryGetValue(i, out var ports)) return null;
        var path = gateways.GetValueOrDefault(i);
        var gateway = path == null ? null : regions[path.End.Region].Name;
        return new(ports.Sum(d => d.Capacity), ports.Sum(d => d.Handled), status[i].Damage, gateway,
            path?.Locks ?? 0, status[i].Water, ports.Sum(d => d.Through));
    }
}
