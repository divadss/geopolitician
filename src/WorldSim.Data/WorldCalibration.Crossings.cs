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
        // Keep separate islands separate even if tourism statistics combine
        // them into a single reporting area (e.g. the Canary Islands).
        // The Manama–Muharraq causeways already carried road traffic in 2000.
        // The sea gap in the atlas does not require a separate freight landing.
        if (_land.ContainsKey("BH-15") && _land.TryGetValue("BH-13", out var manama))
            _land["BH-15"] = manama;
    }

    private bool Water(string from, string to) => _land.Count > 0 && _land[from] != _land[to];

    private readonly Dictionary<string, CivilTerminal> _gateways = [];
    private readonly Dictionary<string, CivilTerminal> _portsByRegion = [];

    private void IndexPorts()
    {
        if (_land.Count == 0) return;
        foreach (var terminal in _world.CivilTransport?.Terminals ?? [])
            if (terminal.Mode == "port") _portsByRegion.TryAdd(terminal.RegionId, terminal);
        var ports = _portsByRegion.Values.Where(t => !t.Caspian).ToLookup(t => _land[t.RegionId]);
        foreach (var r in _regions)
        {
            if (_portsByRegion.TryGetValue(r.Id, out var local) && !local.Caspian) { _gateways[r.Id] = local; continue; }
            // No crossing to get to the port. Landlocked markets use a foreign
            // port on their own land mass, with the same capacity as local users.
            var site = ports[_land[r.Id]].Where(t => !t.SmallLanding || _owners[r.Id].Id == _owners[t.RegionId].Id)
                .MinBy(t => (_owners[r.Id].Id == _owners[t.RegionId].Id ? 0 : 1,
                Distance(r.Latitude, r.Longitude, t.Latitude, t.Longitude)));
            if (site != null) _gateways[r.Id] = site;
        }
    }

    private (FoodMarketDefinition, CivilTransportDefinition) Crossings(FoodMarketDefinition market,
        TourismDefinition tourism, CivilTransportDefinition transport)
    {
        if (_land.Count == 0) return (market, transport);
        var sites = transport.Terminals.ToDictionary(t => t.Id);
        var connections = transport.Connections.ToBuilder();
        var existing = connections.Where(c => sites[c.FromTerminalId].Mode == "port").Select(c =>
            (c.Traffic, sites[c.FromTerminalId].RegionId, sites[c.ToTerminalId].RegionId)).ToHashSet();
        foreach (var link in tourism.Links.Where(l => l.Mode == "sea"))
        {
            var a = link.DepartureRegionId ?? link.FromRegionId;
            var b = link.GatewayRegionId ?? link.ToRegionId;
            if (existing.Add(("passengers", a, b))) connections.Add(new("passengers", Ferry(a), Ferry(b)));
        }

        string? Gateway(string region) => _gateways.GetValueOrDefault(region)?.Id;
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
        RegionalFoodTrade(market, routes);
        // Year-round supply contracts reserve additional capacity on existing
        // routes. Port congestion, weather and available food still bind.
        for (var j = 0; j < routes.Count; j++)
            if (routes[j].ToRegionId is "GRL" or "FRO" && routes[j].Shipping != null)
                routes[j] = routes[j] with { MonthlyCapacity = routes[j].MonthlyCapacity * 1.55 };
        CalibrateFoodImports(market, routes, sites, Gateway, (from, to) => existing.Contains(("food", from, to)));
        AlternativeFoodImports(market, routes, sites, (from, to) => existing.Contains(("food", from, to)));
        double Inland(string id, CivilTerminal port)
        {
            var region = _regionById[id];
            return port.RegionId == id ? 0 : Math.Max(1, Math.Round(1.2 *
                Distance(region.Latitude, region.Longitude, port.Latitude, port.Longitude)));
        }
        for (var i = 0; i < routes.Count; i++)
        {
            var link = routes[i];
            if (link.Shipping is not { FromPort: { } a, ToPort: { } b }) continue;
            routes[i] = link with
            {
                Shipping = link.Shipping with
                {
                    AccessKm = Inland(link.FromRegionId, sites[a]),
                    TransferKm = Inland(link.ToRegionId, sites[b])
                }
            };
        }
        // A shared land mass has one storm season, irrespective of political borders.
        // Exclude continental masses and disconnected inland areas without a port.
        var served = _portsByRegion.Keys.Select(r => _land[r]).ToHashSet();
        var islands = new Dictionary<string, IslandSupply>();
        foreach (var land in _regions.GroupBy(r => _land[r.Id]))
        {
            var area = land.Sum(r => r.AreaKm2);
            if (area >= 3_000_000 || !served.Contains(land.Key)) continue;
            var latitude = land.MaxBy(r => r.Population)!.Latitude;
            var tropical = Math.Abs(latitude) is >= 5 and <= 30;
            var peak = tropical ? (latitude >= 0 ? 9 : 2) : (latitude >= 0 ? 1 : 7);
            var exposure = (tropical ? 1 : .50) / (1 + Math.Sqrt(area / 500_000));
            islands.Add(land.Key, new(land.Key, peak, exposure));
        }
        return (market with
        {
            Links = routes.ToImmutable(),
            MaritimeGrants = [.. FoodGrants(routes.Where(l => !l.EmergencyImport))],
            ReliefProgrammes = [.. FoodReliefProgrammes(routes, (from, to) => existing.Contains(("food", from, to)))],
            Regions = [.. market.Regions.Select(r => r with { Island = islands.GetValueOrDefault(_land[r.RegionId]) })]
        }, transport with
        {
            Terminals = [.. sites.Values],
            TransitPorts = _nations.Where(n => n.TradePort == null && _gateways.TryGetValue(n.Hub.Id, out var via) &&
                _owners[via.RegionId].Id != n.Id).ToDictionary(n => n.Id, n => _gateways[n.Hub.Id].Id),
            Connections = connections.ToImmutable()
        });

        string Ferry(string region)
        {
            var id = _portsByRegion[region].Id;
            var port = sites[id];
            if (port.MonthlyCapacity.Passengers <= 0)
            {
                var seats = Count(.025 * _regionById[region].Population);
                sites[id] = port with
                {
                    MonthlyCapacity = port.MonthlyCapacity with
                    { Passengers = port.SmallLanding ? Math.Min(500, seats) : seats }
                };
            }
            return id;
        }
    }
}
