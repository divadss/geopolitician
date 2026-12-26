namespace WorldSim.Simulation;

// Only geography is shared. Keep the original link order and all duplicate
// queue entries: even a discarded entry can affect a later equal-cost tie.
internal sealed class SupplyNetwork
{
    private readonly string[] names;
    private readonly Dictionary<string, int> ids;
    private readonly (int To, double Distance)[][] roads;

    internal SupplyNetwork(IEnumerable<string> regions, Func<string, IEnumerable<(string Region, double Distance)>> links)
    {
        names = [.. regions];
        ids = names.Index().ToDictionary(p => p.Item, p => p.Index, StringComparer.Ordinal);
        roads = names.Select(from => links(from).Select(edge => (ids[edge.Region], edge.Distance)).ToArray()).ToArray();
    }

    private struct Visit
    {
        internal double Speed;
        internal int Parent, Path, Search;
        internal bool Excluded;
    }

    // A coastal search often touches only a handful of the world's regions.
    // Stamp those cells instead of clearing the entire map for every column.
    [ThreadStatic] private static Workspace? spare;
    private sealed class Workspace(int size)
    {
        internal readonly Visit[] Visits = new Visit[size];
        internal readonly PriorityQueue<(int Region, int Parent), double> Queue = new();
        internal int Search;
    }

    // Route the main column first. Only credit a fallback that can still
    // deliver if the primary corridor (including its depot) is lost.
    internal (int Count, double Shortest) Corridors(string region, Func<string, bool> depot,
        Func<string, double> speed, List<string[]> paths)
    {
        if (!ids.TryGetValue(region, out var start)) return (0, 0);
        var work = spare;
        spare = null;
        if (work == null || work.Visits.Length < names.Length) work = new(names.Length);
        try
        {
            var visits = work.Visits;
            if (work.Search == int.MaxValue)
            {
                Array.Clear(visits);
                work.Search = 0;
            }
            int search = ++work.Search;
            visits[start] = new() { Search = search };
            var queue = work.Queue;
            double shortest = 0;
            const int maximum = 4;
            for (int path = 1; path <= maximum; path++)
            {
                queue.Clear();
                queue.Enqueue((start, start), 0);
                var reached = false;
                while (queue.TryDequeue(out var node, out var cost))
                {
                    ref var here = ref visits[node.Region];
                    if (here.Path == path) continue;
                    here.Path = path;
                    here.Parent = node.Parent;
                    if (node.Region != start && depot(names[node.Region]))
                    {
                        if (path == 1) shortest = cost;
                        int length = 0;
                        for (var r = node.Region; r != start; r = visits[r].Parent)
                        {
                            visits[r].Excluded = true;
                            length++;
                        }
                        var corridor = new string[length];
                        int index = 0;
                        for (var r = node.Region; r != start; r = visits[r].Parent) corridor[index++] = names[r];
                        paths.Add(corridor);
                        reached = true;
                        break;
                    }
                    foreach (var (to, km) in roads[node.Region])
                    {
                        ref var next = ref visits[to];
                        if (next.Search != search) next = new() { Search = search, Speed = speed(names[to]) };
                        else if (next.Excluded || next.Path == path) continue;
                        if (next.Speed > 0) queue.Enqueue((to, node.Region), cost + km / next.Speed);
                    }
                }
                if (!reached) return (path - 1, shortest);
            }
            return (maximum, shortest);
        }
        finally
        {
            if (work.Visits.Length <= 16384 && work.Queue.Capacity <= 65536) spare = work;
        }
    }
}
