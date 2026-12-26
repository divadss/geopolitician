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

    // A failed search is also a result. Do not retain it across changes
    // to the transport forecast, actual river loads or the column size.
    private Dictionary<(string, GroundMobility?, int), FormationRoute?>? diversions;
    private (long, long) forecast;
    internal FormationRoute? Detour(ArmyFormation group)
    {
        var current = (day.Marches?.BookingRevision ?? 0, day.Marches?.RiverRevision ?? 0);
        if (current != forecast)
        {
            diversions?.Clear();
            forecast = current;
        }
        diversions ??= [];
        var key = (group.RegionId, group.Mobility, group.Personnel);
        if (!diversions.TryGetValue(key, out var path))
            diversions[key] = path = Coordinate(group, null);
        return path;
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
                if (profile.Unit.Personnel == unit.Personnel && !day.Marches!.ChangedSince(from, to, profile.RiverRevision)) continue;
                var next = day.Marches!.PreferRiver(unit, from, to, legs[(edge.From, edge.To, mode)].Leg!.Value);
                if (next == prior) continue;
                profile.Crossings[edge] = next;
                if (!dirty.Contains(edge.To)) dirty.Add(edge.To);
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
    private readonly Dictionary<(int, int, GroundMobility), (JourneyLeg? Leg, bool River)> legs = new();
    private Dictionary<int, int[]>? customGraph;
    private readonly FormationRoutes.Graph map = routes.Network;
    private Dictionary<string, HashSet<string>?>? corridors;
    private ILookup<string, string>? clustersByOwner;
    private readonly Dictionary<int, bool> permitted = new();

    private bool Open(int id)
    {
        if (!permitted.TryGetValue(id, out var ok))
        {
            var r = map.Names[id];
            permitted[id] = ok = !day.Blocked(r) && (r == goal && mayEnter || transit(r));
        }
        return ok;
    }

    private int[] Adjacent(int r)
    {
        if (ReferenceEquals(owners, map.Owners)) return map.OwnedNeighbours[r];
        customGraph ??= [];
        if (customGraph.TryGetValue(r, out var result)) return result;
        result = map.Adjacent(r).ToArray();
        int length = 0;
        foreach (var n in result)
            if (owners.ContainsKey(map.Names[n])) result[length++] = n;
        if (length != result.Length) Array.Resize(ref result, length);
        return customGraph[r] = result;
    }

    private JourneyLeg? Leg(ArmyFormation group, int source, int destination)
    {
        var mode = group.Mobility ?? GroundMobility.Infantry;
        var key = (source, destination, mode);
        if (!legs.TryGetValue(key, out var value))
        {
            var from = map.Names[source];
            var to = map.Names[destination];
            if (Open(destination) && routes.Leg(group, source, destination, day.Date) is { } stage &&
                openLeg?.Invoke(from, to, stage.Mode) != false)
                value = (stage, stage.Mode is "Road" or "Rail" or "Foot" &&
                    Waterways.Crossings.ContainsKey((from, to)) && transit(to) && transit(from));
            legs[key] = value;
        }
        if (!value.River || day.Marches is not { } board) return value.Leg;
        var crossings = profiles[mode].Crossings;
        var edge = (key.Item1, key.Item2);
        if (!crossings.TryGetValue(edge, out var crossing))
            crossings[edge] = crossing = board.PreferRiver(group, map.Names[source], map.Names[destination], value.Leg!.Value);
        return crossing;
    }

    private double Weight(ArmyFormation group, int from, int to)
    {
        if (Leg(group, from, to) is not { } leg) return double.PositiveInfinity;
        return leg.Days / Math.Max(.15, day.SupplyCapacity(map.Names[to])) +
            Math.Min(4, day.Marches?.Congestion(map.Names[to], 1) ?? 0);
    }

    internal FormationRoute? Route(ArmyFormation group)
    {
        if (group.RegionId == goal) return new(0, [goal]);
        if (!Open(map.Ids[goal]) || !owners.ContainsKey(goal) || !owners.ContainsKey(group.RegionId)) return null;
        var profile = Select(group);
        var origin = map.Ids[group.RegionId];
        if (profile.Paths.TryGetValue(origin, out var cached))
        {
            SettlementTimer.Lookup("hit");
            return cached;
        }
        SettlementTimer.Lookup("search");
        var field = profile.Field ??= new(map.Ids[goal], Adjacent,
            (a, b) => Weight(profile.Unit, a, b));
        var path = field.Path(origin);
        return profile.Paths[origin] = path == null ? null : Describe(group, Array.ConvertAll(path, n => map.Names[n]));
    }

    internal void Changed(string region, bool bookingOnly = false)
    {
        if (!bookingOnly)
        {
            diversions?.Clear();
            permitted.Clear();
            profiles.Clear();
            legs.Clear();
            corridors?.Clear();
            return;
        }
        if (!map.Ids.TryGetValue(region, out var id)) return;
        foreach (var profile in profiles.Values)
        {
            if (profile.Field?.Seen(id) != true) continue;
            // Capacity bookings can only increase the cost of entering this
            // region. A path avoiding it remains optimal, including tie order.
            var stale = profile.Stale;
            stale.Clear();
            foreach (var (origin, path) in profile.Paths)
                if (path != null && path.Regions.Contains(region)) stale.Add(origin);
            foreach (var origin in stale) profile.Paths.Remove(origin);
            profile.Field.Changed(id);
        }
    }

    private FormationRoute Describe(ArmyFormation group, string[] path)
    {
        var times = new int[path.Length];
        double days = 0;
        for (int i = 1; i < path.Length; i++)
        {
            days += Leg(group, map.Ids[path[i - 1]], map.Ids[path[i]])!.Value.Days;
            times[i] = (int)Math.Ceiling(days);
        }
        return new(times[^1], [.. path], [.. times]);
    }

    [ThreadStatic] private static SearchBuffers? spare;
    private sealed class SearchBuffers
    {
        internal readonly PriorityQueue<(int Region, int Slot, double Elapsed), (double Score, int Tie)> Queue = new();
        internal const int Width = MarchBoard.Horizon + 2;
        internal struct Label
        {
            internal double Best;
            internal int Prior, Stamp;
        }
        internal Label[] Labels = [];
        internal (int Stamp, double Days)[] Weights = [];
        internal (int Stamp, double Estimate)[] Estimates = [];
        internal int Epoch;
        internal void Start(int count, int links)
        {
            if (Weights.Length < links) Weights = new (int, double)[links];
            if (Estimates.Length < count)
            {
                Labels = new Label[count * Width];
                Estimates = new (int, double)[count];
            }
            if (++Epoch == int.MaxValue)
            {
                Array.Clear(Weights);
                Array.Clear(Labels);
                Array.Clear(Estimates);
                Epoch = 1;
            }
        }
    }

    // Windowed cooperative A*. Time is part of the node key until the end of
    // the booking horizon. Delays beyond it are handled by daily admission.
    internal FormationRoute? Coordinate(ArmyFormation group, FormationRoute? original)
    {
        if (original is { Days: 0 }) return original;
        if (original != null && day.Marches != null && original.Days <= 7 && !original.Regions.Skip(1).Select((r, i) =>
            day.Marches.Congestion(r, original.LegArrivalDays?[i + 1] ?? i + 1)).Any(x => x > .55)) return original;
        if (!Open(map.Ids[goal])) return null;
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
                // Custom maps may be much bigger than the global scenario.
                if (work.Estimates.Length <= 16384 && work.Weights.Length <= 131072) spare = work;
            }
        }

        FormationRoute? Explore(HashSet<string>? allowed, SearchBuffers work)
        {
            var queue = work.Queue;
            work.Start(map.Names.Length, map.Targets.Length);
            var start = map.Ids[home];
            var epoch = work.Epoch;
            var labels = work.Labels;
            const int width = SearchBuffers.Width;
            labels[start * width] = new() { Stamp = epoch, Prior = -1 };
            var end = map.Ids[goal];
            var serial = 0;
            queue.Enqueue((start, 0, 0), (0, serial++));
            while (queue.TryDequeue(out var entry, out _))
            {
                var here = entry.Region * width + entry.Slot;
                var elapsed = labels[here].Best;
                if (entry.Elapsed != elapsed) continue;
                if (entry.Region == end)
                {
                    var path = new List<string> { goal };
                    while ((here = labels[here].Prior) >= 0) path.Add(map.Names[here / width]);
                    path.Reverse();
                    return Describe(group, [.. path]);
                }
                // Multiple time slots can expand the same edge. Only the
                // congestion penalty depends on the arrival time. Adjacency
                // has at most one neighbour per directional link.
                var offset = map.Start(entry.Region);
                foreach (var node in Adjacent(entry.Region))
                {
                    ref var edge = ref work.Weights[offset++];
                    var n = map.Names[node];
                    if (edge.Stamp != epoch)
                    {
                        var days = (allowed == null || allowed.Contains(owners[n])) && Leg(group, entry.Region, node) is { } leg
                            ? leg.Days / Math.Max(.15, day.SupplyCapacity(n)) : double.PositiveInfinity;
                        edge = (epoch, days);
                    }
                    if (!double.IsFinite(edge.Days)) continue;
                    var arrival = elapsed + edge.Days;
                    var dayIndex = (int)Math.Ceiling(arrival);
                    var score = arrival + Math.Min(4, day.Marches?.Congestion(n, dayIndex) ?? 0);
                    var slot = Math.Min(MarchBoard.Horizon + 1, (int)Math.Ceiling(score));
                    ref var next = ref labels[node * width + slot];
                    if (next.Stamp == epoch && score >= next.Best) continue;
                    // Deliberate loops to consume time are never useful for a convoy.
                    var ancestor = here;
                    while (ancestor >= 0 && ancestor / width != node) ancestor = labels[ancestor].Prior;
                    if (ancestor >= 0) continue;
                    next = new() { Stamp = epoch, Best = score, Prior = here };
                    ref var estimate = ref work.Estimates[node];
                    if (estimate.Stamp != epoch) estimate = (epoch, routes.Distance(n, goal) / 270);
                    queue.Enqueue((node, slot, score), (score + estimate.Estimate, serial++));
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
        var clusters = clustersByOwner ??= ReferenceEquals(owners, map.Owners)
            ? map.Clusters : owners.ToLookup(p => p.Value, p => p.Key);
        var queue = new Queue<string>();
        queue.Enqueue(start);
        while (queue.TryDequeue(out var country))
        {
            foreach (var r in clusters[country])
            {
                if (r != origin && !Open(map.Ids[r])) continue;
                foreach (var node in Adjacent(map.Ids[r]))
                {
                    var n = map.Names[node];
                    var neighbour = owners[n];
                    if (parent.ContainsKey(neighbour) || !Open(node)) continue;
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
