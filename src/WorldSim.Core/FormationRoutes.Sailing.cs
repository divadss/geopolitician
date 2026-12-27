using System.Collections.Concurrent;

namespace WorldSim.Core;

public sealed partial class FormationRoutes
{
    internal sealed record Passage(string[] Nodes, double[] Km);
    internal readonly record struct SailingPlan(double Km, Passage? Course);
    internal readonly record struct Mooring(string Cell, double Outbound, double Inbound);
    internal readonly record struct SeaEdge(int Source, int Target, double Distance, double Cost);

    // Keep the search and each cached predecessor tree proportional to the
    // offshore network, independent of how many roads and ports share the map.
    internal sealed class SeaGraph(string[] cells, Dictionary<string, int> ids, int[] offsets, SeaEdge[] legs)
    {
        internal readonly string[] Cells = cells;
        internal readonly Dictionary<string, int> Ids = ids;
        internal readonly SeaEdge[] Legs = legs;
        private readonly RouteCache<int, int[]> trees = new(256);
        private Search? spare;

        internal int[] Tree(int start) => trees.Get(start, this, static (map, id) => map.BuildTree(id));

        private sealed class Search(int count)
        {
            internal readonly double[] Cost = new double[count];
            internal readonly PriorityQueue<int, double> Queue = new();
        }

        private int[] BuildTree(int start)
        {
            // Different roots can be requested concurrently. Share at most
            // one idle workspace. Only the completed tree escapes this call.
            var search = Interlocked.Exchange(ref spare, null) ?? new Search(Cells.Length);
            var cost = search.Cost;
            var queue = search.Queue;
            var previous = new int[cost.Length];
            Array.Fill(cost, double.PositiveInfinity);
            Array.Fill(previous, -1);
            cost[start] = 0;
            queue.Enqueue(start, 0);
            while (queue.TryDequeue(out var here, out var km))
            {
                if (km > cost[here]) continue;
                for (int i = offsets[here]; i < offsets[here + 1]; i++)
                {
                    ref readonly var leg = ref Legs[i];
                    var next = km + leg.Cost;
                    if (next >= cost[leg.Target]) continue;
                    cost[leg.Target] = next;
                    previous[leg.Target] = i;
                    queue.Enqueue(leg.Target, next);
                }
            }
            Volatile.Write(ref spare, search);
            return previous;
        }
    }

    // Patrols, transport and interception use the same immutable graph. Only
    // geometry is shared. Blockades, weather and access are evaluated by callers.
    internal sealed class SailingMap
    {
        private readonly Dictionary<(string From, string To), SailingPlan> voyages = [];
        private readonly Queue<(string From, string To)> order = [];
        internal readonly ConcurrentDictionary<string, Mooring> Anchorages = new();
        private SeaGraph? graph;

        // Most pairs are compared for reach or ETA and never sailed. Store
        // the length alone until a position along this course is requested.
        internal SailingPlan Voyage(FormationRoutes routes, string from, string to, bool course)
        {
            var key = (from, to);
            lock (voyages)
                if (voyages.TryGetValue(key, out var saved) && (!course || saved.Course != null)) return saved;

            var plan = routes.PlanSailing(from, to, course);
            lock (voyages)
            {
                if (voyages.TryGetValue(key, out var saved))
                {
                    // A concurrent request may already have added the course.
                    if (!course || saved.Course != null) return saved;
                }
                else
                {
                    if (voyages.Count == 65536) voyages.Remove(order.Dequeue());
                    order.Enqueue(key);
                }
                return voyages[key] = plan;
            }
        }

        internal SeaGraph Network(FormationRoutes routes) =>
            Volatile.Read(ref graph) ?? LazyInitializer.EnsureInitialized(ref graph, routes.SailingCosts);
    }

    // An open beach has no port link. Join the nearest offshore cell, without
    // granting the shore any of the port's unloading or storage capabilities.
    private Mooring Anchorage(string region) => _links.Sailing.Anchorages.GetOrAdd(region,
        static (id, routes) => routes.FindAnchorage(id), this);

    private Mooring FindAnchorage(string id)
    {
        if (_seaRegions.Contains(id)) return new(id, 0, 0);
        var berth = _links[id].FirstOrDefault(l => l.FleetOnly && _seaRegions.Contains(l.To));
        var cell = berth?.To ?? network.SeaRegions!.Value.Where(r => r.Basin == null)
            .MinBy(r => Distance(id, r.Id))?.Id ?? id;
        if (cell == id) return new(id, 0, 0);
        double Approach(string a, string b)
        {
            var link = _links[a].FirstOrDefault(l => l.SeaCrossing && l.To == b);
            var km = Distance(a, b);
            return link == null ? km : Math.Max(km, link.SeaDistanceKm ?? 0);
        }
        return new(cell, Approach(id, cell), Approach(cell, id));
    }

    private SailingPlan PlanSailing(string from, string to, bool course)
    {
        SailingPlan Local(double km) => new(km, course ? new([from, to], [0, km]) : null);
        if (_seaRegions.Count == 0 || from == to) return Local(Distance(from, to));
        var origin = Anchorage(from);
        var destination = Anchorage(to);
        var start = origin.Cell;
        var end = destination.Cell;
        if (start == end)
        {
            if (from == start) return Local(destination.Inbound);
            if (to == end) return Local(origin.Outbound);
            return Local(Distance(from, to));
        }
        if (!_seaRegions.Contains(start) || !_seaRegions.Contains(end)) return Local(Distance(from, to));

        var graph = _links.Sailing.Network(this);
        var source = graph.Ids[start];
        var target = graph.Ids[end];
        var previous = graph.Tree(source);
        if (previous[target] < 0) return Local(Distance(from, to)); // disconnected regional test networks
        var legs = graph.Legs;
        var count = 1 + (from == start ? 0 : 1) + (to == end ? 0 : 1);
        for (var node = target; node != source; node = legs[previous[node]].Source) count++;
        // Nearby coasts in adjoining cells should not require a detour to
        // both cell centres. A fleet already at sea follows the charted legs.
        if (from != start && to != end && count == 4)
        {
            var direct = Distance(from, to);
            if (direct < 450) return Local(direct);
        }
        var nodes = course ? new string[count] : null;
        var stored = course || count > 128 ? new double[count] : null;
        Span<double> lengths = stored != null ? stored : stackalloc double[count];
        lengths[0] = 0;
        int index = count - 1;
        if (to != end)
        {
            if (nodes != null) nodes[index] = to;
            lengths[index--] = destination.Inbound;
        }
        for (var node = target; node != source;)
        {
            var leg = legs[previous[node]];
            if (nodes != null) nodes[index] = graph.Cells[node];
            lengths[index--] = leg.Distance;
            node = leg.Source;
        }
        if (nodes != null) nodes[index] = start;
        if (from != start)
        {
            lengths[index] = origin.Outbound;
            if (nodes != null) nodes[0] = from;
        }
        // Accumulate in sailing order, including both harbour approaches.
        for (int i = 1; i < count; i++) lengths[i] = lengths[i - 1] + lengths[i];
        return new(lengths[^1], nodes == null ? null : new(nodes, stored!));
    }

    private sealed class RouteCache<TKey, TValue>(int limit) where TKey : notnull
    {
        private readonly Dictionary<TKey, Lazy<TValue>> entries = new();
        private readonly Queue<TKey> order = new();

        public TValue Get(TKey key, SeaGraph owner, Func<SeaGraph, TKey, TValue> build)
        {
            Lazy<TValue> entry;
            lock (entries)
            {
                if (!entries.TryGetValue(key, out entry!))
                {
                    if (entries.Count == limit) entries.Remove(order.Dequeue());
                    order.Enqueue(key);
                    entries.Add(key, entry = Create(owner, key, build));
                }
            }
            return entry.Value;
        }

        private static Lazy<TValue> Create(SeaGraph owner, TKey key, Func<SeaGraph, TKey, TValue> build)
            => new(() => build(owner, key));
    }

    private SeaGraph SailingCosts()
    {
        var cells = _seaRegions.ToArray();
        var ids = cells.Index().ToDictionary(x => x.Item, x => x.Index, StringComparer.Ordinal);
        var offsets = new int[cells.Length + 1];
        var legs = new List<SeaEdge>();
        for (int source = 0; source < cells.Length; source++)
        {
            var here = cells[source];
            var id = _links.Ids[here];
            for (int i = _links.Start(id); i < _links.End(id); i++)
            {
                var link = _links.Link(i);
                if (!link.SeaCrossing || !ids.TryGetValue(link.To, out var target)) continue;
                // The polar penalty affects routing only, never the physical distance.
                var polar = Math.Max(Math.Abs(Latitude(here)), Math.Abs(Latitude(link.To)));
                var km = Math.Max(Distance(here, link.To), link.SeaDistanceKm ?? 0);
                // The first crossing in catalogue order measures a physical
                // segment even when a parallel crossing costs less to sail.
                var distance = km;
                for (int j = offsets[source]; j < legs.Count; j++)
                    if (legs[j].Target == target)
                    {
                        distance = legs[j].Distance;
                        break;
                    }
                legs.Add(new(source, target, distance, km * (1 + Math.Max(0, polar - 69) * .35)));
            }
            offsets[source + 1] = legs.Count;
        }
        return new(cells, ids, offsets, legs.ToArray());
    }

    public double SailingDistance(string from, string to) => _links.Sailing.Voyage(this, from, to, false).Km;

    internal SeaPosition SailingLeg(SeaPosition location)
    {
        if (location.Progress is <= 0 or >= 1) return location;
        var route = _links.Sailing.Voyage(this, location.From, location.To, true).Course!;
        if (route.Nodes.Length == 2) return location;
        var km = route.Km[^1] * location.Progress;
        var i = Array.BinarySearch(route.Km, km);
        i = Math.Max(1, i < 0 ? ~i : i);
        return new(route.Nodes[i - 1], route.Nodes[i],
            (km - route.Km[i - 1]) / Math.Max(1e-9, route.Km[i] - route.Km[i - 1]));
    }
}
