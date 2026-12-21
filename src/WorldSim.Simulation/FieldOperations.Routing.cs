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
        var depotIds = requests.SelectMany(c => c.Paths).Where(p => p.Length != 0)
            .Select(p => p[0]).Distinct().Order(StringComparer.Ordinal)
            .Index().ToDictionary(x => x.Item, x => x.Index + 1);
        var offset = depotIds.Count + 1;
        var sink = offset + requests.Length;
        var flow = new MinCostFlow(sink + 1);
        var arcs = new List<(Column Request, string[] Path, MinCostFlow.Arc Arc)>();
        foreach (var (region, node) in depotIds)
            flow.Add(0, node, remaining[region]);
        foreach (var (i, request) in requests.Index())
        {
            foreach (var path in request.Paths.Where(p => p.Length > 0))
            {
                var arc = flow.Add(depotIds[path[0]], offset + i, path.Min(r => remaining[r]), cost(path));
                arcs.Add((request, path, arc));
            }
            // Protect a basic maintenance allocation before discretionary deliveries.
            flow.Add(offset + i, sink, .4 * request.Demand);
            flow.Add(offset + i, sink, .6 * request.Demand, 1000 - request.Priority);
        }
        flow.Solve(0, sink);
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
