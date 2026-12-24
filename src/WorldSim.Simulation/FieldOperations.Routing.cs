namespace WorldSim.Simulation;

internal sealed partial class FieldOperations
{
    // A depot can serve several fronts, but only through corridors already
    // validated for that specific country. Keep paths intact at intersections.
    internal static Dictionary<(string Battle, string Country), double> RouteColumns(
        List<Column> columns, Func<string, double> capacity, Func<string[], int> cost,
        Action<Column, string[], double> ship)
    {
        if (columns.All(c => c.Paths.Count <= 1)) return Deliver(columns, capacity, ship);
        var requests = columns.OrderBy(c => c.Battle, StringComparer.Ordinal)
            .ThenBy(c => c.Country, StringComparer.Ordinal).ToArray();
        var remaining = requests.SelectMany(c => c.Paths).SelectMany(p => p)
            .Distinct().ToDictionary(r => r, capacity);
        // A shared sink has residual edges. When two requests share a
        // corridor, even a distant augmentation can affect the tie order of
        // equal-cost alternatives. Keep one global price queue in that case.
        // Isolated requests have no competing withdrawals or rerouting.
        var owner = new Dictionary<string, int>(StringComparer.Ordinal);
        var costs = new Dictionary<string[], int>();
        var independent = true;
        for (int i = 0; i < requests.Length; i++)
            foreach (var path in requests[i].Paths)
            {
                if (path.Length == 0) continue;
                costs[path] = cost(path);
                if (!independent) continue;
                foreach (var region in path)
                    if (!owner.TryAdd(region, i) && owner[region] != i)
                    {
                        independent = false;
                        break;
                    }
            }
        var workers = independent ? SecuritySimulation.PlanningWorkers(requests.Length, costs.Count, Environment.ProcessorCount) : 1;
        int[][] islands = workers == 1 ? [Enumerable.Range(0, requests.Length).ToArray()] :
            Enumerable.Range(0, requests.Length).Select(i => new[] { i }).ToArray();
        var assignments = new MinCostFlow.Arc[requests.Length][];
        void Solve(int component)
        {
            var indices = islands[component];
            var depotIds = indices.SelectMany(i => requests[i].Paths).Where(p => p.Length != 0)
                .Select(p => p[0]).Distinct().Order(StringComparer.Ordinal)
                .Index().ToDictionary(x => x.Item, x => x.Index + 1);
            var offset = depotIds.Count + 1;
            var sink = offset + indices.Length;
            var flow = new MinCostFlow(sink + 1);
            foreach (var (region, node) in depotIds)
                flow.Add(0, node, remaining[region]);
            for (int i = 0; i < indices.Length; i++)
            {
                int global = indices[i];
                var request = requests[global];
                var edges = assignments[global] = new MinCostFlow.Arc[request.Paths.Count];
                for (int j = 0; j < edges.Length; j++)
                {
                    var path = request.Paths[j];
                    if (path.Length > 0) edges[j] = flow.Add(depotIds[path[0]], offset + i,
                        path.Min(r => remaining[r]), costs[path]);
                }
                flow.Add(offset + i, sink, .4 * request.Demand);
                flow.Add(offset + i, sink, .6 * request.Demand, 1000 - request.Priority);
            }
            flow.Solve(0, sink);
        }
        if (workers > 1)
            Parallel.For(0, islands.Length, new ParallelOptions { MaxDegreeOfParallelism = workers }, Solve);
        else for (int i = 0; i < islands.Length; i++) Solve(i);
        var arcs = new List<(Column Request, string[] Path, MinCostFlow.Arc Arc)>(costs.Count);
        for (int i = 0; i < requests.Length; i++)
            for (int j = 0; j < assignments[i].Length; j++)
                if (requests[i].Paths[j].Length > 0)
                    arcs.Add((requests[i], requests[i].Paths[j], assignments[i][j]));
        var totals = new Dictionary<string, double>();
        var sent = requests.ToDictionary(c => (c.Battle, c.Country), _ => 0d);
        foreach (var (_, path, arc) in arcs)
            foreach (var r in path) totals[r] = totals.GetValueOrDefault(r) + arc.Sent;
        var spare = new Dictionary<string, double>(remaining);
        foreach (var (c, path, arc) in arcs)
        {
            if (arc.Sent <= 0) continue;
            var volume = arc.Sent * Math.Min(1, path.Min(r => remaining[r] / totals[r]));
            if (volume <= 0) continue;
            sent[(c.Battle, c.Country)] += volume;
            ship(c, path, volume);
            foreach (var r in path) spare[r] = Math.Max(0, spare[r] - volume);
        }
        var rest = requests.Select(c => c with { Demand = Math.Max(0, c.Demand - sent[(c.Battle, c.Country)]) })
            .Where(c => c.Demand > 1e-6);
        foreach (var (key, extra) in Deliver(rest, r => spare[r], ship)) sent[key] += extra;
        return sent;
    }
}
