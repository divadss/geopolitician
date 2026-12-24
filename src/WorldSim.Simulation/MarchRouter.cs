using WorldSim.Core;

namespace WorldSim.Simulation;

// Scope: a single movement order, its permissions, date and destination.
internal sealed class MarchRouter(FormationRoutes routes, IReadOnlyDictionary<string, string> owners,
    MovementDay day, string goal, Func<string, bool> transit, bool mayEnter, Func<string, string, string, bool>? openLeg = null)
{
    // A land-only search can share its tree across column sizes. Once a
    // river is evaluated even a rejected crossing can win for a lighter load.
    private sealed class Profile(ArmyFormation unit)
    {
        internal ArmyFormation Unit = unit;
        internal MarchField? Field;
        internal readonly Dictionary<int, FormationRoute?> Paths = [];
        internal readonly Dictionary<(int From, int To), JourneyLeg> Crossings = [];
        internal long RiverRevision;
        internal readonly List<int> ChangedEndpoints = [];
        internal readonly List<int> Stale = [];
    }

    private readonly Dictionary<GroundMobility, Profile> profiles = [];
    private Profile Select(ArmyFormation unit)
    {
        var mode = unit.Mobility ?? GroundMobility.Infantry;
        if (!profiles.TryGetValue(mode, out var profile)) profiles[mode] = profile = new(unit);
        var revision = day.Marches?.RiverRevision ?? 0;
        if (profile.Crossings.Count != 0 && (profile.Unit.Personnel != unit.Personnel || revision != profile.RiverRevision))
        {
            var dirty = profile.ChangedEndpoints;
            dirty.Clear();
            foreach (var (edge, prior) in profile.Crossings)
            {
                var from = map.Names[edge.From];
                var to = map.Names[edge.To];
                var next = day.Marches!.PreferRiver(unit, from, to, legs[(edge.From, edge.To, mode)]!.Value);
                if (next == prior) continue;
                profile.Crossings[edge] = next;
                dirty.Add(edge.To);
            }
            profile.Unit = unit;
            if (dirty.Count != 0)
            {
                profile.Paths.Clear();
                foreach (var endpoint in dirty) profile.Field?.Changed(endpoint);
            }
        }
        profile.Unit = unit;
        profile.RiverRevision = revision;
        return profile;
    }
    private readonly Dictionary<(int, int, GroundMobility), JourneyLeg?> legs = new();
    private readonly Dictionary<int, int[]> graph = new();
    private readonly FormationRoutes.Graph map = routes.Network;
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
        var mode = group.Mobility ?? GroundMobility.Infantry;
        var key = (map.Ids[from], map.Ids[to], mode);
        if (!legs.TryGetValue(key, out var value))
            legs[key] = value = Open(to) && routes.Leg(group, from, to, day.Date) is { } stage &&
                openLeg?.Invoke(from, to, stage.Mode) != false ? stage : null;
        if (value is not { Mode: "Road" or "Rail" or "Foot" } land || day.Marches is not { } board ||
            !Waterways.Crossings.ContainsKey((from, to)) || !transit(to) || !transit(from)) return value;
        var crossings = profiles[mode].Crossings;
        var edge = (key.Item1, key.Item2);
        if (!crossings.TryGetValue(edge, out var crossing))
            crossings[edge] = crossing = board.PreferRiver(group, from, to, land);
        return crossing;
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
        var profile = Select(group);
        var origin = map.Ids[group.RegionId];
        if (profile.Paths.TryGetValue(origin, out var cached))
        {
            SettlementTimer.Lookup("hit");
            return cached;
        }
        SettlementTimer.Lookup("search");
        var field = profile.Field ??= new(map.Ids[goal], Adjacent,
            (a, b) => Weight(profile.Unit, map.Names[a], map.Names[b]));
        var path = field.Path(origin);
        return profile.Paths[origin] = path == null ? null : Describe(group, Array.ConvertAll(path, n => map.Names[n]));
    }

    internal void Changed(string region, bool bookingOnly = false)
    {
        if (!bookingOnly)
        {
            permitted.Clear();
            profiles.Clear();
            legs.Clear();
            corridors?.Clear();
            return;
        }
        if (!map.Ids.TryGetValue(region, out var id) || !graph.ContainsKey(id) && region != goal) return;
        foreach (var profile in profiles.Values)
        {
            // Capacity bookings can only increase the cost of entering this
            // region. A path avoiding it remains optimal, including tie order.
            var stale = profile.Stale;
            stale.Clear();
            foreach (var (origin, path) in profile.Paths)
                if (path != null && path.Regions.Contains(region)) stale.Add(origin);
            foreach (var origin in stale) profile.Paths.Remove(origin);
            profile.Field?.Changed(id);
        }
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
        Select(group);
        SettlementTimer.Lookup("temporal");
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
