using WorldSim.Core;

namespace WorldSim.Simulation;

// A new land border can put a domestic supply route behind one or more
// customs posts. Build the physical alternatives once per constitutional map.
// Monthly checks visit the short list of routes, not the global road network.
internal sealed class TransitRoutes
{
    private sealed record Route(CivilTerminal Port, int[] Countries, string[] Regions);
    private readonly Dictionary<string, Route[]> _routes = new(StringComparer.Ordinal);

    internal TransitRoutes(Scenario scenario)
    {
        if (scenario.Successions.IsEmpty) return;
        var destinations = (scenario.CivilTransport?.Terminals ?? [])
            .Where(t => t.Mode == "port" && t.MonthlyCapacity.Food > 0 && !t.Caspian)
            .GroupBy(t => t.RegionId).ToDictionary(g => g.Key, g => g.MaxBy(t => t.MonthlyCapacity.Food)!);
        if (destinations.Count == 0) return;
        var owners = scenario.Countries.SelectMany((c, i) => c.Regions.Select(r => (r.Id, i))).ToDictionary();
        var roads = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        void Connect(string a, string b)
        {
            if (!roads.TryGetValue(a, out var links)) roads.Add(a, links = []);
            links.Add(b);
        }
        foreach (var (a, b) in Exposure.LandCrossings(scenario))
        {
            if (!owners.ContainsKey(a) || !owners.ContainsKey(b)) continue;
            Connect(a, b);
            Connect(b, a);
        }
        foreach (var state in scenario.Successions)
        {
            var country = scenario.Countries[owners[state.Regions[0]]];
            if (country.Regions.Any(r => destinations.ContainsKey(r.Id)) || state.Terms?.HasPort == true) continue;
            var queue = new Queue<string>();
            var previous = new Dictionary<string, string?>(StringComparer.Ordinal);
            var alternatives = new List<Route>();
            foreach (var region in country.Regions)
            {
                previous.Add(region.Id, null);
                queue.Enqueue(region.Id);
            }
            var frontier = false;
            while (queue.TryDequeue(out var here) && alternatives.Count < 8)
            {
                if (destinations.TryGetValue(here, out var terminal))
                {
                    var path = new List<string>();
                    for (string? node = here; node != null; node = previous[node]) path.Add(node);
                    path.Reverse();
                    var via = new List<int>();
                    foreach (var node in path)
                        if (via.Count == 0 || via[^1] != owners[node]) via.Add(owners[node]);
                    // Keep alternatives via different ports even when they
                    // share the first border, for landlocked enclaves.
                    alternatives.Add(new(terminal, [.. via], [.. path]));
                }
                if (!roads.TryGetValue(here, out var next)) continue;
                foreach (var region in next)
                {
                    if (!previous.TryAdd(region, here)) continue;
                    if (owners[here] != owners[region]) frontier = true;
                    queue.Enqueue(region);
                }
            }
            if (frontier) _routes[country.Id] = [.. alternatives];
        }
    }

    internal bool Inland(string country) => _routes.ContainsKey(country);

    internal (string Port, double Availability)? Gateway(WorldState world, string country,
        IReadOnlyDictionary<string, TerminalActivity>? terminals)
    {
        if (!_routes.TryGetValue(country, out var options)) return null;
        var best = -1d;
        var name = "";
        var terms = world.Constitution?.States.FirstOrDefault(x => x.Id == country)?.Terms;
        var diplomacy = world.PlayerStates?.Find(country)?.Diplomacy;
        foreach (var route in options)
        {
            var site = route.Port;
            var available = terminals?.GetValueOrDefault(site.Id)?.Available.Food ?? site.MonthlyCapacity.Food;
            var capacity = Math.Clamp(available / site.MonthlyCapacity.Food, 0, 1);
            if (world.Security?.Occupations?.Any(o => !o.Disrupted && route.Regions.Contains(o.RegionId)) == true)
                capacity = 0;
            for (var i = 1; i < route.Countries.Length && capacity > 0; i++)
            {
                var a = world.Countries[route.Countries[i - 1]];
                var b = world.Countries[route.Countries[i]];
                if (world.Security?.Disputes.Any(d => d.Opposes(a.Id, b.Id) || d.Opposes(country, b.Id)) == true)
                {
                    capacity = 0;
                    break;
                }
                var border = Math.Min(CivilRelations.Access(a, b.Id), CivilRelations.Access(b, a.Id));
                var treaty = terms?.TransitPartner == b.Id || diplomacy?.Active("transit", b.Id, world.Date) == true;
                // Even a guaranteed passage cannot reopen a closed crossing.
                if (i == 1 && !treaty)
                    border *= diplomacy?.Positions.Any(p => p.Country == b.Id && p.Recognition) == true ? .85 : .55;
                capacity *= border;
            }
            if (capacity <= best) continue;
            best = capacity;
            name = site.Name;
        }
        return (name, Math.Max(0, best));
    }

    internal static HashSet<string>? Bilateral(WorldState world, string kind)
    {
        HashSet<string>? pairs = null;
        if (kind == "transit")
            foreach (var state in world.Constitution?.States ?? [])
                if (state.Terms?.TransitPartner is { } partner)
                    (pairs ??= new(StringComparer.Ordinal)).Add(BilateralDiplomacy.Key(state.Id, partner));
        foreach (var state in world.PlayerStates?.States ?? [])
        {
            if (state.Status != "Founded" || state.Diplomacy == null) continue;
            foreach (var treaty in state.Diplomacy.Treaties)
                if (treaty.Kind == kind && treaty.Ended == null && (treaty.Expires == null || treaty.Expires > world.Date))
                    (pairs ??= new(StringComparer.Ordinal)).Add(BilateralDiplomacy.Key(state.Id, treaty.Partner));
            if (kind == "embargo" && state.Diplomacy.Response == "blockade")
                (pairs ??= new(StringComparer.Ordinal)).Add(BilateralDiplomacy.Key(state.Id, state.Parent));
        }
        return pairs;
    }
}
