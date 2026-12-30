using WorldSim.Core;

namespace WorldSim.Simulation;

// A new land border can put a domestic supply route behind one or more
// customs posts. Build the physical alternatives once per constitutional map.
// Monthly checks visit the short list of routes, not the global road network.
internal sealed class TransitRoutes
{
    private sealed record Route(CivilTerminal Port, int[] Countries, string[] Regions);
    private readonly Dictionary<string, Route[]> _routes = new(StringComparer.Ordinal);

    private readonly Dictionary<string, CivilTerminal> _destinations = [];
    private readonly Dictionary<string, List<string>> _roads = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> _owners = [];
    private readonly Dictionary<string, int> _countries = [];
    private readonly Dictionary<string, string[]> _homes = [];

    internal TransitRoutes(Scenario scenario)
    {
        if (scenario.Successions.IsEmpty) return;
        _destinations = (scenario.CivilTransport?.Terminals ?? [])
            .Where(t => t.Mode == "port" && t.MonthlyCapacity.Food > 0 && !t.Caspian)
            .GroupBy(t => t.RegionId).ToDictionary(g => g.Key, g => g.MaxBy(t => t.MonthlyCapacity.Food)!);
        if (_destinations.Count == 0) return;
        _owners = scenario.Countries.SelectMany((c, i) => c.Regions.Select(r => (r.Id, i))).ToDictionary();
        _countries = scenario.Countries.Select((c, i) => (c.Id, i)).ToDictionary();
        void Connect(string a, string b)
        {
            if (!_roads.TryGetValue(a, out var links)) _roads.Add(a, links = []);
            links.Add(b);
        }
        foreach (var (a, b) in Exposure.LandCrossings(scenario))
        {
            if (!_owners.ContainsKey(a) || !_owners.ContainsKey(b)) continue;
            Connect(a, b);
            Connect(b, a);
        }
        foreach (var state in scenario.Successions)
        {
            var country = scenario.Countries[_owners[state.Regions[0]]];
            var home = _homes[country.Id] = [.. country.Regions.Select(r => r.Id)];
            if (home.Any(_destinations.ContainsKey) || state.Terms?.HasPort == true) continue;
            var routes = Search(home, null, null, out var frontier);
            if (frontier) _routes[country.Id] = routes;
        }
    }

    private Route[] Search(IEnumerable<string> home, Dictionary<string, int>? changed, HashSet<string>? closed, out bool frontier)
    {
        int Owner(string r) => changed?.GetValueOrDefault(r, _owners[r]) ?? _owners[r];
        var queue = new Queue<string>();
        var previous = new Dictionary<string, string?>(StringComparer.Ordinal);
        var alternatives = new List<Route>();
        foreach (var region in home)
            if (closed?.Contains(region) != true && previous.TryAdd(region, null)) queue.Enqueue(region);
        frontier = false;
        while (queue.TryDequeue(out var here) && alternatives.Count < 8)
        {
            if (_destinations.TryGetValue(here, out var terminal))
            {
                var path = new List<string>();
                for (string? node = here; node != null; node = previous[node]) path.Add(node);
                path.Reverse();
                var via = new List<int>();
                foreach (var node in path)
                    if (via.Count == 0 || via[^1] != Owner(node)) via.Add(Owner(node));
                alternatives.Add(new(terminal, [.. via], [.. path]));
            }
            if (!_roads.TryGetValue(here, out var next)) continue;
            foreach (var region in next)
            {
                if (closed?.Contains(region) == true || !previous.TryAdd(region, here)) continue;
                if (Owner(here) != Owner(region)) frontier = true;
                queue.Enqueue(region);
            }
        }
        return [.. alternatives];
    }

    // Only search again when a route or an origin changed. No mutable daily
    // state lives in the graph shared by save branches.
    private Route[]? Current(WorldState world, string country)
    {
        var original = _routes.GetValueOrDefault(country);
        if (!_homes.TryGetValue(country, out var home)) return null;
        bool OnPath(string region) => home.Contains(region) || original?.Any(r => r.Regions.Contains(region)) == true;
        var security = world.Security;
        var index = _countries[country];
        if (security?.Administration?.Any(a => a.EffectiveOn <= world.Date &&
                (a.Administrator == country || a.Sovereign == country || OnPath(a.RegionId))) != true &&
            security?.Occupations?.Any(o => OnPath(o.RegionId)) != true &&
            security?.ContestedControl?.Any(o => OnPath(o.RegionId)) != true) return original;
        var closed = (security?.Occupations ?? []).Select(o => o.RegionId)
            .Concat((security?.ContestedControl ?? []).Select(o => o.RegionId)).ToHashSet(StringComparer.Ordinal);
        var changes = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var a in security?.Administration ?? [])
        {
            if (a.EffectiveOn > world.Date || !_owners.TryGetValue(a.RegionId, out var old)) continue;
            if (!_countries.TryGetValue(a.Administrator, out var now) ||
                now != (a.Sovereign == null ? old : _countries.GetValueOrDefault(a.Sovereign, -1)))
                closed.Add(a.RegionId);
            else changes[a.RegionId] = now;
        }
        var local = home.Where(r => changes.GetValueOrDefault(r, index) == index)
            .Concat(changes.Where(p => p.Value == index).Select(p => p.Key));
        var options = Search(local, changes, closed, out _);
        if (options.Length == 0 && original is { Length: > 0 }) return [];
        return options;
    }

    internal bool Successor(string country) => _homes.ContainsKey(country);

    internal bool Inland(string country) => _routes.ContainsKey(country);

    internal (string Port, double Availability)? Gateway(WorldState world, string country,
        IReadOnlyDictionary<string, TerminalActivity>? terminals)
    {
        var options = Current(world, country);
        if (options == null) return null;
        if (options.Length == 0)
            return _routes.TryGetValue(country, out var original) && original.Length > 0 ? (original[0].Port.Name, 0) : null;
        var best = -1d;
        var name = "";
        var terms = world.Constitution?.States.FirstOrDefault(x => x.Id == country)?.Terms;
        var diplomacy = world.PlayerStates?.Find(country)?.Diplomacy;
        foreach (var route in options)
        {
            var site = route.Port;
            var available = terminals?.GetValueOrDefault(site.Id)?.Available.Food ?? site.MonthlyCapacity.Food;
            var capacity = Math.Clamp(available / site.MonthlyCapacity.Food, 0, 1);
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

    // Commercial goods and services use two markets. Both settle payments
    // under the same bilateral limits, before a transport mode is chosen.
    // Basic civilian supplies clear separately and remain exempt.
    internal readonly struct CommercialAccess(WorldState world)
    {
        private readonly HashSet<string>? _embargo = Bilateral(world, "embargo");
        private readonly HashSet<string>? _sanctions = Bilateral(world, "sanctions");

        // New armament contracts require payment and an export licence. The
        // commercial allowance under financial sanctions does not fund these.
        public string? DefenceRestriction(string pair) => _embargo?.Contains(pair) == true ? "Trade embargo" :
            _sanctions?.Contains(pair) == true ? "Financial sanctions" : null;

        public double Fraction(string pair) => _embargo?.Contains(pair) == true ? 0 :
            _sanctions?.Contains(pair) == true ? .35 : 1;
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
            if (state.Status is not ("Founded" or "Cabinet") || state.Diplomacy == null) continue;
            foreach (var treaty in state.Diplomacy.Treaties)
                if (treaty.Kind == kind && treaty.InForce(world.Date))
                    (pairs ??= new(StringComparer.Ordinal)).Add(BilateralDiplomacy.Key(state.Id, treaty.Partner));
            if (kind == "embargo" && state.Status == "Founded" && state.Diplomacy.Response == "blockade")
                (pairs ??= new(StringComparer.Ordinal)).Add(BilateralDiplomacy.Key(state.Id, state.Parent));
        }
        return pairs;
    }
}
