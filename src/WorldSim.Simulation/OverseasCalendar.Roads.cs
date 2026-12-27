using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class OverseasCalendar
{
    private readonly record struct Road(string Region, ImmutableArray<string> Path, double Cost);
    private sealed class Reach
    {
        internal Road[] Terminals { get; private set; } = [];
        private ArraySegment<(int Region, double Speed)> access = ArraySegment<(int, double)>.Empty;
        private ArraySegment<(int Region, int Days, double Delay)> delays = ArraySegment<(int, int, double)>.Empty;

        // Only terminals can escape the corridor lock. Refresh dependencies
        // in place when replacing one of a front's four saved routes.
        internal void Save(List<Road> paths, List<(int, double)> inspected, List<(int, int, double)> waits)
        {
            Terminals = paths.ToArray();
            access = Store(access, inspected);
            delays = Store(delays, waits);
            snapshot = null;
        }
        private static ArraySegment<T> Store<T>(ArraySegment<T> previous, List<T> rows) where T : struct
        {
            var buffer = previous.Array!;
            if (buffer.Length < rows.Count) return rows.ToArray();
            rows.CopyTo(buffer);
            return new(buffer, 0, rows.Count);
        }

        private object? snapshot;
        private readonly Dictionary<string, bool> permits = [];
        private bool possible;
        private long revision;
        private bool unchanged;

        // A guest can change permission for an entire host, never the
        // physical speed of an individual road. Collect both the required
        // grants and the required refusals once per movement board.
        private bool Inspect(RoadSearch roads, MovementDay day)
        {
            permits.Clear();
            foreach (var (region, speed) in access)
            {
                var (host, physical) = roads.Surface(day, region);
                if (speed != 0 && physical != speed) return false;
                if (physical == 0) continue;
                if (!permits.TryAdd(host, speed != 0) && permits[host] != (speed != 0)) return false;
            }
            return true;
        }

        internal bool Valid(RoadSearch roads, MovementDay day, MovementDay.Passage passage)
        {
            if (snapshot != day.RoadSnapshot)
            {
                possible = Inspect(roads, day);
                snapshot = day.RoadSnapshot;
                revision = -1;
            }
            if (!possible) return false;
            foreach (var (host, granted) in permits)
                if (granted != passage.Allowed(host)) return false;
            var current = day.Marches?.BookingRevision ?? 0;
            if (revision == current) return unchanged;
            revision = current;
            foreach (var (region, days, delay) in delays)
                if (roads.Wait(day, region, days) != delay) return unchanged = false;
            return unchanged = true;
        }
    }

    private readonly Dictionary<string, List<Reach>> corridors = new();
    private readonly HashSet<string> activeRoads = [];
    private RoadSearch? roads;

    // Share only the road part. Terminal capacity, reservations, hosts and
    // permission to unload are evaluated against the current movement board.
    private Road[] Roads(MovementDay.Passage passage, FormationFront front, MovementDay day)
    {
        lock (corridors)
        {
            var timing = SettlementTimer.Detailed();
            roads ??= new(this, _routes!.Network);
            if (roads.Prepare(day))
            {
                // Retain the last board's active fronts, even when there are
                // hundreds. A fixed region limit evicts corridors still being
                // queried by every other member of the same coalition.
                foreach (var region in corridors.Keys)
                    if (!activeRoads.Contains(region)) corridors.Remove(region);
                activeRoads.Clear();
            }
            activeRoads.Add(front.RegionId);
            if (!corridors.TryGetValue(front.RegionId, out var saved)) corridors[front.RegionId] = saved = [];
            foreach (var old in saved)
                if (old.Valid(roads, day, passage))
                {
                    SettlementTimer.Lookup("road.hit");
                    timing.Next("route.validate");
                    return old.Terminals;
                }
            timing.Next("route.validate");
            SettlementTimer.Lookup("road.build");
            var result = saved.Count == 4 ? saved[0] : new Reach();
            if (saved.Count == 4) saved.RemoveAt(0);
            roads.Search(passage, front, day, result);
            saved.Add(result);
            timing.Next("route.rebuild");
            return result.Terminals;
        }
    }

    // Only used under the corridor lock. Search scratch is reused, while
    // paths and their dependencies are copied before leaving the lock.
    private sealed class RoadSearch(OverseasCalendar calendar, FormationRoutes.Graph graph)
    {
        private struct Visit
        {
            internal int Search, Parent, Days, Delays;
            internal bool Seen;
            internal double Speed;
        }

        private int search;
        private readonly Visit[] visits = new Visit[graph.Names.Length];
        private readonly (int To, double Km)[][] links = new (int, double)[graph.Names.Length][];
        private readonly (string Host, double Speed)[] surfaces = new (string, double)[graph.Names.Length];
        private readonly MarchBoard.Schedule?[] traffic = new MarchBoard.Schedule?[graph.Names.Length];
        private readonly PriorityQueue<(int Region, int Parent, int Days, int Length), double> queue = new();
        private readonly List<Road> paths = [];
        private readonly List<(int, double)> access = [];
        private readonly List<(int, int, double)> delays = [];
        private object? snapshot;

        internal bool Prepare(MovementDay day)
        {
            if (snapshot == day.RoadSnapshot) return false;
            Array.Clear(surfaces);
            Array.Clear(traffic);
            snapshot = day.RoadSnapshot;
            return true;
        }

        internal (string Host, double Speed) Surface(MovementDay day, int id)
        {
            ref var entry = ref surfaces[id];
            if (entry.Host != null) return entry;
            var region = graph.Names[id];
            var host = day.Controllers.GetValueOrDefault(region, calendar._owners[region]);
            return entry = (host, calendar.OpenRear(region, host, day)
                ? Math.Max(.15, day.Surface(region) * day.SupplyCapacity(region)) : 0);
        }

        // Preserve parallel edges and the original visit order for equal costs.
        private (int, double)[] Links(string region) => calendar._links[region]
            .Where(calendar._owners.ContainsKey)
            .Select(r => (graph.Ids[r], calendar._routes!.Distance(r, region))).ToArray();

        internal double Wait(MovementDay day, int region, int days)
        {
            if (days > MarchBoard.Horizon || day.Marches is not { } board) return 0;
            var schedule = traffic[region] ??= board.Traffic(graph.Names[region]);
            return Math.Min(6, schedule.Congestion(days));
        }

        internal void Search(MovementDay.Passage passage, FormationFront front, MovementDay day, Reach result)
        {
            // The eighteen-day horizon usually reaches only a small fraction
            // of the map. Reset a cell when first inspected by this search.
            if (search == int.MaxValue)
            {
                Array.Clear(visits);
                search = 0;
            }
            search++;
            paths.Clear();
            access.Clear();
            delays.Clear();
            queue.Clear();
            var start = graph.Ids[front.RegionId];
            visits[start] = new() { Search = search };
            queue.Enqueue((start, -1, 0, 0), 0);
            while (queue.TryDequeue(out var node, out var cost))
            {
                var (id, parent, days, length) = node;
                ref var here = ref visits[id];
                if (here.Seen) continue;
                here.Seen = true;
                here.Parent = parent;
                here.Days = days;
                var region = graph.Names[id];
                if (calendar.receiving.Contains(region))
                {
                    var path = ImmutableArray.CreateBuilder<string>(length);
                    for (int k = id; visits[k].Parent != -1; k = visits[k].Parent)
                        for (int j = 0; j < visits[k].Days; j++) path.Add(graph.Names[k]);
                    paths.Add(new(region, path.MoveToImmutable(), cost));
                }
                if (length >= 18) continue;
                foreach (var (to, km) in links[id] ??= Links(region))
                {
                    ref var next = ref visits[to];
                    if (next.Search != search)
                    {
                        var (host, speed) = Surface(day, to);
                        next = new() { Search = search, Speed = speed == 0 || passage.Allowed(host) ? speed : 0 };
                        // A previously denied region opening up can yield a better path.
                        access.Add((to, next.Speed));
                    }
                    if (next.Seen || next.Speed == 0) continue;
                    var duration = Math.Max(1, (int)Math.Ceiling(km / (180 * next.Speed)));
                    if (duration + length > 18) continue;
                    var delay = Wait(day, to, duration);
                    if (duration <= MarchBoard.Horizon && (next.Delays & (1 << duration)) == 0)
                    {
                        next.Delays |= 1 << duration;
                        delays.Add((to, duration, delay));
                    }
                    queue.Enqueue((to, id, duration, length + duration), cost + duration + delay);
                }
            }
            result.Save(paths, access, delays);
        }
    }
}
