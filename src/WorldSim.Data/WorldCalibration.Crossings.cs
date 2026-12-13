using WorldSim.Core;

namespace WorldSim.Data;

internal sealed partial class WorldCalibration
{
    private readonly Dictionary<string, string> _land = [];

    // A connected component answers only whether the journey needs a water
    // crossing. No route-by-route road or rail network is created.
    private void MapLand()
    {
        if (_world.Security?.FormationNetwork is not { } network) return;
        foreach (var region in _regions) _land[region.Id] = region.Id;
        string Root(string r)
        {
            while (r != _land[r]) r = _land[r];
            return r;
        }
        foreach (var edge in network.Links)
            if (!edge.SeaCrossing && !edge.FleetOnly && _land.ContainsKey(edge.From) && _land.ContainsKey(edge.To))
                _land[Root(edge.From)] = Root(edge.To);
        foreach (var region in _regions) _land[region.Id] = Root(region.Id);
    }

    private bool Water(string from, string to) => _land.Count > 0 && _land[from] != _land[to];

    private (FoodMarketDefinition, CivilTransportDefinition) Crossings(FoodMarketDefinition market,
        TourismDefinition tourism, CivilTransportDefinition transport)
    {
        if (_land.Count == 0) return (market, transport);
        var sites = transport.Terminals.ToDictionary(t => t.Id);
        var connections = transport.Connections.ToBuilder();
        var existing = connections.Select(c =>
            (c.Traffic, sites[c.FromTerminalId].RegionId, sites[c.ToTerminalId].RegionId)).ToHashSet();
        foreach (var link in tourism.Links.Where(l => l.Mode == "sea" &&
            !existing.Contains(("passengers", l.FromRegionId, l.ToRegionId))))
            connections.Add(new("passengers", Ferry(link.FromRegionId), Ferry(link.ToRegionId)));

        // A hinterland buyer or supplier uses a gateway on the same land mass.
        // Small detached islands without an atlas port share one estimated landing.
        (string Country, string Land) Key(string region) => (_owners[region].Id, _land[region]);
        var ports = sites.Values.Where(t => t.Mode == "port" && t.MonthlyCapacity.Food > 0)
            .GroupBy(t => Key(t.RegionId)).ToDictionary(g => g.Key, g => g.MaxBy(t => t.MonthlyCapacity.Food)!.Id);
        var landing = _regions.GroupBy(r => Key(r.Id)).ToDictionary(g => g.Key, g => g.MaxBy(r => r.Population)!);
        var routes = market.Links.ToBuilder();
        foreach (var (index, link) in market.Links.Index())
        {
            var a = link.FromRegionId;
            var b = link.ToRegionId;
            if (!Water(a, b) || existing.Contains(("food", a, b))) continue;
            var from = Gateway(a);
            var to = Gateway(b);
            routes[index] = link with { Shipping = new(from, to) };
        }
        return (market with { Links = routes.ToImmutable() }, transport with
        {
            Terminals = [.. sites.Values],
            Connections = connections.ToImmutable()
        });

        string Ferry(string region)
        {
            var r = _regionById[region];
            var id = "estimated-ferry-" + region;
            sites.TryAdd(id, new(id, r.Name + " ferry terminal", "port", region, r.Longitude, r.Latitude,
                new(Count(.025 * r.Population), 0, 0), Estimated: true));
            return id;
        }

        string? Gateway(string region)
        {
            var key = Key(region);
            if (ports.TryGetValue(key, out var port)) return port;
            if (_owners[region].Port == null && _land[region] == _land[_owners[region].Hub.Id]) return null;
            var r = landing[key];
            var id = "estimated-landing-" + r.Id;
            sites.Add(id, new(id, r.Name + " freight landing", "port", r.Id, r.Longitude, r.Latitude,
                new(0, 0, Math.Max(.02, r.Population / 40_000d)), Estimated: true));
            ports.Add(key, id);
            return id;
        }
    }
}
