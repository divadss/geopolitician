using WorldSim.Core;

namespace WorldSim.Simulation;

// Scope: a single movement order, its permissions, date and destination.
internal sealed class MarchRouter(FormationRoutes routes, IReadOnlyDictionary<string, string> owners,
    MovementDay day, string goal, Func<string, bool> transit, bool mayEnter, Func<string, string, string, bool>? openLeg = null)
{
    private readonly Dictionary<GroundMobility, MarchField> fields = new();
    private readonly Dictionary<(string, string, GroundMobility), JourneyLeg?> legs = new();
    private readonly Dictionary<int, int[]> graph = new();
    private readonly FormationRoutes.Graph map = routes.Network;
    private readonly Dictionary<(int Origin, GroundMobility Mode), FormationRoute?> paths = [];
    private Dictionary<string, HashSet<string>?>? corridors;
    private ILookup<string, string>? clustersByOwner;
    private readonly Dictionary<string, bool> permitted = new();

    private bool Open(string r)
    {
        if (!permitted.TryGetValue(r, out var ok))
            permitted[r] = ok = !day.Blocked(r) && (r == goal && mayEnter || transit(r));
        return ok;
    }

    private int[] Adjacent(int r)
    {
        if (graph.TryGetValue(r, out var result)) return result;
        result = map.Adjacent(r).ToArray();
        int length = 0;
        foreach (var n in result)
            if (owners.ContainsKey(map.Names[n])) result[length++] = n;
        if (length != result.Length) Array.Resize(ref result, length);
        return graph[r] = result;
    }

    private JourneyLeg? Leg(ArmyFormation group, string from, string to)
    {
        var key = (from, to, group.Mobility ?? GroundMobility.Infantry);
        if (!legs.TryGetValue(key, out var value))
            legs[key] = value = Open(to) && routes.Leg(group, from, to, day.Date) is { } stage &&
                openLeg?.Invoke(from, to, stage.Mode) != false
                ? day.Marches != null && transit(to) && transit(from) ? day.Marches.PreferRiver(group, from, to, stage) : stage
                : null;
        return value;
    }

    private double Weight(ArmyFormation group, string from, string to)
    {
        if (Leg(group, from, to) is not { } leg) return double.PositiveInfinity;
        return leg.Days / Math.Max(.15, day.SupplyCapacity(to)) +
            Math.Min(4, day.Marches?.Congestion(to, 1) ?? 0);
    }

    internal FormationRoute? Route(ArmyFormation group)
    {
        if (group.RegionId == goal) return new(0, [goal]);
        if (!Open(goal) || !owners.ContainsKey(group.RegionId)) return null;
        var mode = group.Mobility ?? GroundMobility.Infantry;
        var origin = map.Ids[group.RegionId];
        if (paths.TryGetValue((origin, mode), out var cached)) return cached;
        if (!fields.TryGetValue(mode, out var field))
            fields[mode] = field = new(map.Ids[goal], Adjacent, (a, b) => Weight(group, map.Names[a], map.Names[b]));
        var path = field.Path(origin);
        return paths[(origin, mode)] = path == null ? null : Describe(group, Array.ConvertAll(path, n => map.Names[n]));
    }

    internal void Changed(string region)
    {
        if (!map.Ids.TryGetValue(region, out var id) || !graph.ContainsKey(id) && region != goal) return;
        paths.Clear();
        foreach (var field in fields.Values) field.Changed(id);
    }

    private FormationRoute Describe(ArmyFormation group, string[] path)
    {
        var times = new int[path.Length];
        double days = 0;
        for (int i = 1; i < path.Length; i++)
        {
            days += Leg(group, path[i - 1], path[i])!.Value.Days;
            times[i] = (int)Math.Ceiling(days);
        }
        return new(times[^1], [.. path], [.. times]);
    }

    [ThreadStatic] private static SearchBuffers? spare;
    private sealed class SearchBuffers
    {
        internal readonly PriorityQueue<(int Region, int Slot, double Elapsed), (double Score, int Tie)> Queue = new();
        internal readonly Dictionary<(int, int), (int Region, int Slot)> Prior = [];
        internal readonly Dictionary<(int, int), double> Best = [];
    }

    // Windowed cooperative A*. Time is part of the node key until the end of
    // the booking horizon. Delays beyond it are handled by daily admission.
    internal FormationRoute? Coordinate(ArmyFormation group, FormationRoute? original)
    {
        if (original is { Days: 0 }) return original;
        if (original != null && day.Marches != null && original.Days <= 7 && !original.Regions.Skip(1).Select((r, i) =>
            day.Marches.Congestion(r, original.LegArrivalDays?[i + 1] ?? i + 1)).Any(x => x > .55)) return original;
        if (!Open(goal)) return null;
        var home = group.RegionId;
        if (home == goal) return new(0, [goal]);
        if (!(corridors ??= []).TryGetValue(home, out var clusters))
            corridors[home] = clusters = owners[home] != owners[goal] && routes.Distance(home, goal) > 800
                ? Corridor(home) : null;
        return Search(clusters) ?? (clusters == null ? original : Search(null) ?? original);

        FormationRoute? Search(HashSet<string>? allowed)
        {
            var work = spare ?? new SearchBuffers();
            spare = null;
            try
            {
                return Explore(allowed, work);
            }
            finally
            {
                work.Queue.Clear();
                work.Best.Clear();
                work.Prior.Clear();
                spare = work;
            }
        }

        FormationRoute? Explore(HashSet<string>? allowed, SearchBuffers work)
        {
            var queue = work.Queue;
            var start = (Region: map.Ids[home], Slot: 0);
            var prior = work.Prior;
            var best = work.Best;
            best[start] = 0;
            var end = map.Ids[goal];
            var serial = 0;
            queue.Enqueue((start.Region, 0, 0), (0, serial++));
            while (queue.TryDequeue(out var entry, out _))
            {
                var here = (entry.Region, entry.Slot);
                var elapsed = best[here];
                var current = map.Names[here.Region];
                if (entry.Elapsed != elapsed) continue;
                if (here.Region == end)
                {
                    var path = new List<string> { goal };
                    while (prior.TryGetValue(here, out here)) path.Add(map.Names[here.Region]);
                    path.Reverse();
                    return Describe(group, [.. path]);
                }
                foreach (var node in Adjacent(here.Region))
                {
                    var n = map.Names[node];
                    if (allowed != null && !allowed.Contains(owners[n]) || Leg(group, current, n) is not { } leg) continue;
                    var arrival = elapsed + leg.Days / Math.Max(.15, day.SupplyCapacity(n));
                    var dayIndex = (int)Math.Ceiling(arrival);
                    var score = arrival + Math.Min(4, day.Marches?.Congestion(n, dayIndex) ?? 0);
                    var next = (node, Math.Min(MarchBoard.Horizon + 1, (int)Math.Ceiling(score)));
                    if (score >= best.GetValueOrDefault(next, double.PositiveInfinity)) continue;
                    // Deliberate loops to consume time are never useful for a convoy.
                    var ancestor = here;
                    while (ancestor.Region != node && prior.TryGetValue(ancestor, out var parent)) ancestor = parent;
                    if (ancestor.Region == node) continue;
                    best[next] = score;
                    prior[next] = here;
                    queue.Enqueue((node, next.Item2, score), (score + routes.Distance(n, goal) / 270, serial++));
                }
            }
            return null;
        }
    }

    // HPA* abstraction: collapse administrative clusters to border gateways.
    // Refine on the original graph and relax the corridor if a gateway is cut.
    private HashSet<string>? Corridor(string origin)
    {
        var start = owners[origin];
        var target = owners[goal];
        var parent = new Dictionary<string, string> { [start] = start };
        var clusters = clustersByOwner ??= owners.ToLookup(p => p.Value, p => p.Key);
        var queue = new Queue<string>();
        queue.Enqueue(start);
        while (queue.TryDequeue(out var country))
        {
            foreach (var r in clusters[country])
            {
                if (r != origin && !Open(r)) continue;
                foreach (var node in Adjacent(map.Ids[r]))
                {
                    var n = map.Names[node];
                    var neighbour = owners[n];
                    if (parent.ContainsKey(neighbour) || !Open(n)) continue;
                    parent.Add(neighbour, country);
                    if (neighbour == target)
                    {
                        var result = new HashSet<string> { start };
                        for (var c = target; c != start; c = parent[c]) result.Add(c);
                        return result;
                    }
                    queue.Enqueue(neighbour);
                }
            }
        }
        return null;
    }
}
