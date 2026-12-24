using WorldSim.Core;

namespace WorldSim.Simulation;

// One force and one dated permit set. Land links are bidirectional. Terrain
// closures apply in both directions. A hostile destination can be entered
// from a permitted component but cannot become a transit shortcut.
internal sealed class GroundReachability(FormationRoutes routes, IReadOnlyDictionary<string, string> owners,
    MovementDay day, Func<string, bool> transit)
{
    private readonly Dictionary<int, int> components = [];
    private readonly Dictionary<int, double> upper = [];
    // The spanning tree gives a conservative upper bound for any two
    // endpoints. Allow for the slowest mobility, river preference, minimum
    // supply and congestion. Near DateOnly.MaxValue ask the exact router.
    private static double Bound(JourneyLeg leg) => 4 + leg.Days * (270d / 55) * 1.15 / .15;
    private readonly Dictionary<int, bool> allowed = [];
    private readonly FormationRoutes.Graph map = routes.Network;
    private readonly Queue<int> queue = new();

    private bool Open(int id)
    {
        if (!allowed.TryGetValue(id, out var value))
        {
            var name = map.Names[id];
            allowed[id] = value = owners.ContainsKey(name) && !day.Blocked(name) && transit(name);
        }
        return value;
    }

    private int Component(int origin, ArmyFormation unit)
    {
        if (components.TryGetValue(origin, out var result)) return result;
        components.Add(origin, origin);
        double cost = 0;
        queue.Enqueue(origin);
        while (queue.TryDequeue(out var here))
            foreach (var next in map.Adjacent(here))
            {
                if (components.ContainsKey(next) || !Open(next) ||
                    routes.Leg(unit, map.Names[here], map.Names[next], day.Date) is not { } link) continue;
                cost += Bound(link);
                components[next] = origin;
                queue.Enqueue(next);
            }
        upper[origin] = cost;
        return origin;
    }

    // A hostile endpoint can border several separate networks. Build its
    // component list once in adjacency order, then reject whole components.
    private readonly Dictionary<(int, GroundMobility?), Dictionary<int, double>> approaches = [];

    internal bool? Connects(ArmyFormation unit, string destination, bool enter)
    {
        var start = map.Ids[unit.RegionId];
        var end = map.Ids[destination];
        if (day.Blocked(destination) || !enter && !Open(end)) return false;
        // A unit leaving an exceptional staging location can start outside
        // the normal transit component. Delegate that case to the router.
        if (!Open(start)) return null;
        // Start at the receiving side. A closed beach or an isolated border
        // then rejects every origin without scanning the entire home network.
        var remaining = DateOnly.MaxValue.DayNumber - day.Date.DayNumber;
        if (Open(end))
        {
            var target = Component(end, unit);
            if (!components.TryGetValue(start, out var from) || target != from) return false;
            return upper[target] < remaining ? true : null;
        }
        if (!approaches.TryGetValue((end, unit.Mobility), out var incoming))
        {
            approaches[(end, unit.Mobility)] = incoming = [];
            foreach (var next in map.Adjacent(end))
            {
                if (!Open(next) || routes.Leg(unit, map.Names[next], destination, day.Date) is not { } last) continue;
                var adjacent = Component(next, unit);
                incoming.TryAdd(adjacent, upper[adjacent] + Bound(last));
            }
        }
        if (!components.TryGetValue(start, out var home) || !incoming.TryGetValue(home, out var bound)) return false;
        return bound < remaining ? true : null;
    }
}
