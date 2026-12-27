using System.Runtime.InteropServices;
using WorldSim.Core;

namespace WorldSim.Simulation;

// One force and one dated permit set. Land links are bidirectional. Terrain
// closures apply in both directions. A hostile destination can be entered
// from a permitted component but cannot become a transit shortcut.
internal sealed class GroundReachability(FormationRoutes routes, IReadOnlyDictionary<string, string> owners,
    MovementDay day, Func<string, bool> transit)
{
    // Keep permit decisions and component ids in one sparse table. A region
    // can be open before a passable leg to its component has been found.
    private const int Closed = -2, Unvisited = -1;
    private readonly Dictionary<int, int> regions = [];
    private readonly Dictionary<int, double> upper = [];
    // The spanning tree gives a conservative upper bound for any two
    // endpoints. Allow for the slowest mobility, river preference, minimum
    // supply and congestion. Near DateOnly.MaxValue ask the exact router.
    private static double Bound(JourneyLeg leg) => 4 + leg.Days * (270d / 55) * 1.15 / .15;
    private readonly FormationRoutes.Graph map = routes.Network;
    private readonly Queue<int> queue = new();

    private int Status(int id)
    {
        ref var state = ref CollectionsMarshal.GetValueRefOrAddDefault(regions, id, out var known);
        if (!known)
        {
            var name = map.Names[id];
            state = owners.ContainsKey(name) && !day.Blocked(name) && transit(name) ? Unvisited : Closed;
        }
        return state;
    }

    private int Component(int origin, ArmyFormation unit)
    {
        var result = regions[origin];
        if (result != Unvisited) return result;
        regions[origin] = origin;
        double cost = 0;
        queue.Enqueue(origin);
        while (queue.TryDequeue(out var here))
            foreach (var next in map.Adjacent(here))
            {
                if (Status(next) != Unvisited ||
                    routes.Leg(unit, here, next, day.Date) is not { } link) continue;
                cost += Bound(link);
                regions[next] = origin;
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
        if (day.Blocked(destination) || !enter && Status(end) == Closed) return false;
        // A unit leaving an exceptional staging location can start outside
        // the normal transit component. Delegate that case to the router.
        if (Status(start) == Closed) return null;
        // Start at the receiving side. A closed beach or an isolated border
        // then rejects every origin without scanning the entire home network.
        var remaining = DateOnly.MaxValue.DayNumber - day.Date.DayNumber;
        if (Status(end) != Closed)
        {
            var target = Component(end, unit);
            if (regions[start] != target) return false;
            return upper[target] < remaining ? true : null;
        }
        if (!approaches.TryGetValue((end, unit.Mobility), out var incoming))
        {
            approaches[(end, unit.Mobility)] = incoming = [];
            foreach (var next in map.Adjacent(end))
            {
                if (Status(next) == Closed || routes.Leg(unit, next, end, day.Date) is not { } last) continue;
                var adjacent = Component(next, unit);
                incoming.TryAdd(adjacent, upper[adjacent] + Bound(last));
            }
        }
        if (!incoming.TryGetValue(regions[start], out var bound)) return false;
        return bound < remaining ? true : null;
    }
}
