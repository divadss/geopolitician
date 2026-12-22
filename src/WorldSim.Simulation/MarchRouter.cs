using WorldSim.Core;

namespace WorldSim.Simulation;

// Scope: a single movement order, its permissions, date and destination.
internal sealed class MarchRouter(FormationRoutes routes, IReadOnlyDictionary<string, string> owners,
    MovementDay day, string goal, Func<string, bool> transit, bool mayEnter, Func<string, string, string, bool>? openLeg = null)
{
    private readonly Dictionary<GroundMobility, MarchField> fields = new();
    private readonly Dictionary<(string, string, GroundMobility), JourneyLeg?> legs = new();
    private readonly Dictionary<string, string[]> graph = new();
    private readonly Dictionary<string, bool> permitted = new();

    private bool Open(string r)
    {
        if (!permitted.TryGetValue(r, out var ok))
            permitted[r] = ok = !day.Blocked(r) && (r == goal && mayEnter || transit(r));
        return ok;
    }

    private string[] Adjacent(string r)
    {
        if (!graph.TryGetValue(r, out var result))
            graph[r] = result = [.. routes.Neighbours(r).Where(owners.ContainsKey).Order(StringComparer.Ordinal)];
        return result;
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
        if (!fields.TryGetValue(mode, out var field))
            fields[mode] = field = new(goal, Adjacent, (a, b) => Weight(group, a, b));
        var path = field.Path(group.RegionId);
        return path == null ? null : Describe(group, path);
    }

    internal void Changed(string region)
    {
        foreach (var field in fields.Values) field.Changed(region);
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
        var clusters = owners[home] != owners[goal] && routes.Distance(home, goal) > 800
            ? Corridor(home) : null;
        return Search(clusters) ?? (clusters == null ? original : Search(null) ?? original);

        FormationRoute? Search(HashSet<string>? allowed)
        {
            var queue = new PriorityQueue<(string Region, int Slot), (double Score, int Tie)>();
            var start = (Region: home, Slot: 0);
            var prior = new Dictionary<(string, int), (string Region, int Slot)>();
            var best = new Dictionary<(string, int), double> { [start] = 0 };
            var serial = 0;
            queue.Enqueue(start, (0, serial++));
            while (queue.TryDequeue(out var here, out _))
            {
                if (here.Region == goal)
                {
                    var path = new List<string> { goal };
                    while (prior.TryGetValue(here, out here)) path.Add(here.Region);
                    path.Reverse();
                    return Describe(group, [.. path]);
                }
                foreach (var n in Adjacent(here.Region))
                {
                    if (allowed != null && !allowed.Contains(owners[n]) || Leg(group, here.Region, n) is not { } leg) continue;
                    var arrival = best[here] + leg.Days / Math.Max(.15, day.SupplyCapacity(n));
                    var dayIndex = (int)Math.Ceiling(arrival);
                    var score = arrival + Math.Min(4, day.Marches?.Congestion(n, dayIndex) ?? 0);
                    var next = (n, Math.Min(MarchBoard.Horizon + 1, (int)Math.Ceiling(score)));
                    if (score >= best.GetValueOrDefault(next, double.PositiveInfinity)) continue;
                    // Deliberate loops to consume time are never useful for a convoy.
                    var ancestor = here;
                    while (ancestor.Region != n && prior.TryGetValue(ancestor, out var parent)) ancestor = parent;
                    if (ancestor.Region == n) continue;
                    best[next] = score;
                    prior[next] = here;
                    queue.Enqueue(next, (score + routes.Distance(n, goal) / 270, serial++));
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
        var clusters = owners.ToLookup(p => p.Value, p => p.Key);
        var queue = new Queue<string>();
        queue.Enqueue(start);
        while (queue.TryDequeue(out var country))
        {
            foreach (var r in clusters[country])
            {
                if (r != origin && !Open(r)) continue;
                foreach (var n in Adjacent(r))
                {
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
