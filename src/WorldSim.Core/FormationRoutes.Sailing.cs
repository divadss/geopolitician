using System.Collections.Concurrent;

namespace WorldSim.Core;

public sealed partial class FormationRoutes
{
    private sealed record Passage(string[] Nodes, double[] Km);
    private readonly ConcurrentDictionary<(string From, string To), Passage> _voyages = new();
    private readonly ConcurrentDictionary<string, string> _anchorages = new();

    // An open beach has no port link. Join the nearest offshore cell, without
    // granting the shore any of the port's unloading or storage capabilities.
    private string Anchorage(string region) => _anchorages.GetOrAdd(region, id =>
    {
        if (_seaRegions.Contains(id)) return id;
        var berth = _links[id].FirstOrDefault(l => l.FleetOnly && _seaRegions.Contains(l.To));
        if (berth != null) return berth.To;
        return network.SeaRegions!.Value.Where(r => r.Basin == null)
            .MinBy(r => Distance(id, r.Id))?.Id ?? id;
    });

    private Passage Voyage(string from, string to) =>
        _voyages.GetOrAdd((from, to), key => PlanSailing(key.From, key.To));

    private Passage PlanSailing(string from, string to)
    {
        var direct = Distance(from, to);
        Passage Local() => new([from, to], [0, direct]);
        if (_seaRegions.Count == 0 || from == to) return Local();
        var start = Anchorage(from);
        var end = Anchorage(to);
        if (start == end || !_seaRegions.Contains(start) || !_seaRegions.Contains(end)) return Local();

        var cost = new Dictionary<string, double> { [start] = 0 };
        var previous = new Dictionary<string, string>();
        var queue = new PriorityQueue<string, double>();
        queue.Enqueue(start, 0);
        while (queue.TryDequeue(out var here, out var km))
        {
            if (km > cost[here]) continue;
            if (here == end) break;
            foreach (var link in _links[here])
            {
                if (!link.SeaCrossing || !_seaRegions.Contains(link.To)) continue;
                // The aggregate fleet grid also contains polar cells. Prefer
                // navigable temperate waters to an artificial shortcut over ice.
                var polar = Math.Max(Math.Abs(Latitude(here)), Math.Abs(Latitude(link.To)));
                var leg = Math.Max(Distance(here, link.To), link.SeaDistanceKm ?? 0);
                var next = km + leg * (1 + Math.Max(0, polar - 69) * .35);
                if (next >= cost.GetValueOrDefault(link.To, double.PositiveInfinity)) continue;
                cost[link.To] = next;
                previous[link.To] = here;
                queue.Enqueue(link.To, next);
            }
        }
        if (!previous.ContainsKey(end)) return Local(); // disconnected regional test networks
        var nodes = new List<string> { to };
        if (to != end) nodes.Add(end);
        for (var node = end; node != start;)
        {
            node = previous[node];
            nodes.Add(node);
        }
        if (from != start) nodes.Add(from);
        nodes.Reverse();
        // Nearby coasts in adjoining cells should not require a detour to
        // both cell centres. Longer voyages follow each ocean segment.
        if (nodes.Count <= 4 && direct < 450) return Local();
        var lengths = new double[nodes.Count];
        for (int i = 1; i < nodes.Count; i++)
        {
            var a = nodes[i - 1];
            var b = nodes[i];
            var link = _links[a].FirstOrDefault(l => l.SeaCrossing && l.To == b);
            lengths[i] = lengths[i - 1] + Math.Max(Distance(a, b), link?.SeaDistanceKm ?? 0);
        }
        return new([.. nodes], lengths);
    }

    public double SailingDistance(string from, string to) => Voyage(from, to).Km[^1];

    internal SeaPosition SailingLeg(SeaPosition location)
    {
        if (location.Progress is <= 0 or >= 1) return location;
        var route = Voyage(location.From, location.To);
        if (route.Nodes.Length == 2) return location;
        var km = route.Km[^1] * location.Progress;
        var i = Array.BinarySearch(route.Km, km);
        i = Math.Max(1, i < 0 ? ~i : i);
        return new(route.Nodes[i - 1], route.Nodes[i],
            (km - route.Km[i - 1]) / Math.Max(1e-9, route.Km[i] - route.Km[i - 1]));
    }
}
