using WorldSim.Core;

namespace WorldSim.Simulation;

// Cross-border trade within a land corridor does not require the overseas leg.
internal sealed class InlandTrade
{
    private readonly Dictionary<string, (string Country, string Id, string Name, double Capacity)[]> ports = [];
    private readonly HashSet<(string, string)> borders = [];
    private readonly TransitRoutes _successors;
    internal readonly LandPassages Land;
    private readonly (int Index, string From, string To)[] _overseasFood;

    internal InlandTrade(Scenario scenario)
    {
        _successors = new(scenario);
        Land = new(scenario);
        var regions = scenario.Countries.SelectMany(c => c.Regions.Select(r => (r.Id, Country: c.Id))).ToArray();
        var byId = regions.ToDictionary(r => r.Id, r => r.Country);
        foreach (var (a, b) in Exposure.LandCrossings(scenario))
        {
            if (!byId.TryGetValue(a, out var from) || !byId.TryGetValue(b, out var to)) continue;
            borders.Add((from, to));
            borders.Add((to, from));
        }
        var sites = (scenario.CivilTransport?.Terminals ?? []).Where(t => t.Mode == "port" && t.MonthlyCapacity.Food > 0)
            .GroupBy(t => byId[t.RegionId]).ToDictionary(g => g.Key, g => g.FirstOrDefault(t => t.Id == "port-kolkata") ?? g.MaxBy(t => t.MonthlyCapacity.Food)!);
        foreach (var c in scenario.Countries)
        {
            string? corridor = c.Id switch
            {
                "UGA" or "RWA" or "SSD" => "KEN TZA",
                "BDI" => "TZA KEN",
                "ETH" => "DJI KEN",
                "MWI" or "ZWE" or "ZMB" => "MOZ TZA ZAF",
                "LSO" or "SWZ" or "BWA" => "ZAF MOZ",
                "BFA" or "MLI" => "CIV GHA SEN",
                "NER" => "BEN NGA",
                "TCD" or "CAF" => "CMR",
                "NPL" or "BTN" => "IND BGD",
                "LAO" => "THA VNM",
                "AFG" => "PAK IRN",
                "MNG" => "CHN RUS",
                "UZB" or "TKM" or "TJK" or "KGZ" or "KAZ" => "RUS IRN CHN",
                "ARM" or "AZE" => "GEO IRN",
                "BOL" => "CHL PER",
                "PRY" => "ARG BRA",
                "AUT" or "HUN" or "SVK" => "SVN HRV DEU",
                "CZE" or "CHE" or "LUX" or "LIE" => "DEU NLD ITA",
                "SRB" or "MKD" or "XKX" => "GRC MNE HRV",
                "BLR" => "LTU LVA RUS",
                "MDA" => "ROU UKR",
                _ => null
            };
            if (corridor == null) continue;
            var options = corridor.Split(' ').Where(sites.ContainsKey).Select(k =>
                (k, sites[k].Id, sites[k].RegionId switch
                {
                    "KE-300" => "Mombasa",
                    "TZ-02" => "Dar es Salaam",
                    _ => sites[k].Name + " (" + k + ")"
                }, sites[k].MonthlyCapacity.Food)).ToArray();
            if (options.Length > 0) ports.Add(c.Id, options);
        }
        _overseasFood = [.. (scenario.FoodMarket?.Links ?? []).Index()
            .Select(p => (p.Index, From: byId[p.Item.FromRegionId], To: byId[p.Item.ToRegionId]))
            .Where(p => Overseas(p.From, p.To))];
    }

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<CivilTransportState,
        Dictionary<string, TerminalActivity>> Activities = new();

    internal string? GatewayOwner(string id, string name) =>
        ports.TryGetValue(id, out var options) ? options.FirstOrDefault(p => p.Name == name).Country : null;

    internal (string Port, double Availability)? Gateway(WorldState world, string country)
    {
        if (!ports.TryGetValue(country, out var options) && !_successors.Successor(country)) return null;
        var activities = world.CivilTransport is { } transport
            ? Activities.GetValue(transport, static t => t.Terminals.ToDictionary(x => x.TerminalId)) : null;
        if (options == null) return _successors.Gateway(world, country, activities);
        var state = world.Countries.First(c => c.Id == country);
        double best = -1;
        string port = "";
        foreach (var site in options)
        {
            var terminal = activities?.GetValueOrDefault(site.Id);
            var border = CorridorAccess(world, state, site.Country);
            var capacity = Math.Clamp((terminal?.Available.Food ?? site.Capacity) / site.Capacity, 0, 1);
            var usable = capacity * border * (site.Id == options[0].Id ? 1 : .65);
            if (usable <= best) continue;
            best = usable;
            port = site.Name;
        }
        return (port, best);
    }

    internal static double CorridorAccess(WorldState world, CountryState origin, string port)
    {
        var via = (origin.Id, port) switch
        {
            ("BTN" or "NPL", "BGD") => "IND",
            ("LSO", "MOZ") => "ZAF",
            ("RWA", "KEN") or ("SSD", "TZA") => "UGA",
            ("BDI", "KEN") => "TZA",
            ("KGZ" or "UZB", "RUS") => "KAZ",
            ("TJK", "IRN") => "AFG",
            ("UZB", "IRN") => "TKM",
            ("BFA", "SEN") => "MLI",
            ("MLI", "GHA") => "BFA",
            ("BWA", "MOZ") => "ZAF",
            ("ZWE", "TZA") => "ZMB",
            ("MWI", "ZAF") => "MOZ",
            _ => null
        };
        var host = world.Countries.FirstOrDefault(c => c.Id == port);
        if (host == null || world.Security?.AtWar(origin.Id, port, world.Date) == true) return 0;
        if (via == null) return Crossing(origin, host);
        var transit = world.Countries.FirstOrDefault(c => c.Id == via);
        if (transit == null || world.Security?.AtWar(origin.Id, via, world.Date) == true ||
            world.Security?.AtWar(via, port, world.Date) == true) return 0;
        return Math.Min(Crossing(origin, transit), Crossing(transit, host));

        static double Crossing(CountryState a, CountryState b) =>
            Math.Min(CivilRelations.Access(a, b.Id), CivilRelations.Access(b, a.Id));
    }

    internal static double Factor(CountryState origin, CountryState destination)
    {
        var access = Math.Min(origin.Development?.Rural?.TransitAvailability ?? 1,
            destination.Development?.Rural?.TransitAvailability ?? 1);
        // Rerouting can cushion congestion only while a corridor remains open.
        return access > 0 ? 1 - .78 * (1 - access) : 0;
    }

    internal bool Overseas(string from, string to) =>
        from != to && (ports.ContainsKey(from) || ports.ContainsKey(to) || _successors.Inland(from) || _successors.Inland(to)) &&
        !borders.Contains((from, to));

    internal void LimitFood(WorldState world, CapacitatedLink[] routes)
    {
        var states = world.Countries.ToDictionary(c => c.Id);
        foreach (var (i, from, to) in _overseasFood)
        {
            var route = routes[i];
            routes[i] = route with { Capacity = route.Capacity * Factor(states[from], states[to]) };
        }
    }
}
