using System.Collections.Immutable;

namespace WorldSim.Core;

public sealed record FormationRoute(int Days, ImmutableArray<string> Regions, ImmutableArray<int>? LegArrivalDays = null);

public readonly record struct JourneyLeg(double Km, double Days, string Mode);

public sealed partial class FormationRoutes(Scenario scenario, FormationNetwork network)
{
    private readonly Dictionary<string, (double Longitude, double Latitude)> _locations = scenario.Countries.SelectMany(item => item.Regions)
        .Select(item => (item.Id, item.Longitude, item.Latitude))
        .Concat((network.SeaRegions ?? []).Select(item => (item.Id, item.Longitude, item.Latitude)))
        .ToDictionary(item => item.Id, item => (item.Longitude, item.Latitude), StringComparer.Ordinal);
    private readonly HashSet<string> _seaRegions = (network.SeaRegions ?? []).Select(item => item.Id).ToHashSet(StringComparer.Ordinal);
    private readonly Graph _links = Graph.For(scenario, network);
    private readonly HashSet<string> _airfields = Sites(scenario, network.Airfields, MilitaryBranch.Air, "airport");
    private readonly HashSet<string> _ports = Sites(scenario, network.Ports, MilitaryBranch.Navy, "port");
    private readonly IReadOnlyDictionary<string, TerrainProfile>? _terrain = scenario.History?.Terrain;
    private readonly ILookup<string, RegionalAccessRestriction> _restrictions = (scenario.Security?.Disputes ?? [])
        .SelectMany(item => item.Fronts.SelectMany(front => (front.AccessRestrictions ?? [])
            .Select(restriction => (front.RegionId, Restriction: restriction))))
        .DistinctBy(item => (item.RegionId, item.Restriction.Id))
        .ToLookup(item => item.RegionId, item => item.Restriction, StringComparer.Ordinal);

    public bool CanStation(MilitaryBranch branch, string region) => branch switch
    {
        MilitaryBranch.Air => _airfields.Contains(region),
        MilitaryBranch.Navy => _ports.Contains(region) || _seaRegions.Contains(region),
        MilitaryBranch.Land or MilitaryBranch.Joint => _locations.ContainsKey(region) && !_seaRegions.Contains(region),
        _ => false
    };

    // Test a single sortie origin without building a list of the country's
    // entire territory. A permit from the host lapses if it loses the base.
    internal bool CanUseAirfield(string country, string region, DateOnly date,
        IReadOnlyDictionary<string, string>? controllers, ImmutableArray<string>? buffers, SecurityState? security = null)
    {
        if (!_airfields.Contains(region) || (buffers ?? security?.BufferRegions)?.Contains(region) == true ||
            !ArmyFormations.RegionOwners(scenario).TryGetValue(region, out var host)) return false;
        if (controllers == null && security != null) controllers = ArmyFormations.Controllers(security);
        var control = controllers?.GetValueOrDefault(region, host) ?? host;
        if (control == country) return true;
        if (control != host) return false;
        foreach (var permit in scenario.Security?.BasingPermits ?? [])
            if (permit.RegionId == region && permit.CountryId == country && permit.From <= date && date < permit.Until)
                return ArmyFormations.HostAvailable(security, country, host, region, date);
        if (security?.Stations is { } register)
            foreach (var agreement in register.Agreements)
                if (agreement.Guest == country && agreement.Host == host && agreement.Region == region &&
                    agreement.Usable(MilitaryBranch.Air, date, security, controllers!))
                    return true;
        return false;
    }

    public double Distance(string from, string to)
    {
        const double radians = Math.PI / 180;
        var a = _locations[from];
        var b = _locations[to];
        var latitude = Math.Sin((a.Latitude - b.Latitude) * radians / 2);
        var longitude = Math.Sin((a.Longitude - b.Longitude) * radians / 2);
        var chord = latitude * latitude + Math.Cos(a.Latitude * radians) * Math.Cos(b.Latitude * radians) * longitude * longitude;
        return 12_742 * Math.Asin(Math.Sqrt(Math.Clamp(chord, 0, 1))) * network.DistanceScale;
    }

    // Great-circle interpolation keeps the position continuous across the date line.
    public double Distance(string from, SeaPosition position)
    {
        position = SailingLeg(position);
        var fraction = Math.Clamp(position.Progress, 0, 1);
        var start = Distance(from, position.From);
        var end = Distance(from, position.To);
        if (fraction == 0) return start;
        if (fraction == 1) return end;
        var radius = 6371 * network.DistanceScale;
        var arc = Distance(position.From, position.To) / radius;
        if (arc < 1e-7) return start;
        if (Math.PI - arc < 1e-7) return Math.Max(start - fraction * arc * radius, end - (1 - fraction) * arc * radius);
        var cosine = (Math.Sin((1 - fraction) * arc) * Math.Cos(start / radius) +
            Math.Sin(fraction * arc) * Math.Cos(end / radius)) / Math.Sin(arc);
        return radius * Math.Acos(Math.Clamp(cosine, -1, 1));
    }

    private readonly HashSet<string> _rail = (scenario.CivilTransport?.Terminals ?? [])
        .Where(site => site.Mode == "rail").Select(site => site.RegionId).ToHashSet(StringComparer.Ordinal);

    public IEnumerable<string> Neighbours(string region) => _links[region].Where(l => !l.FleetOnly)
        .Select(l => l.To).Distinct(StringComparer.Ordinal);

    public double Latitude(string region) => _locations[region].Latitude;

    public JourneyLeg? Leg(ArmyFormation group, string from, string to, DateOnly? date)
    {
        if (group.Branch == MilitaryBranch.Air)
        {
            var km = Distance(from, to);
            return km <= 2400 && _airfields.Contains(from) && _airfields.Contains(to) ? new(km, Math.Max(.01, km / 1200), "Air") : null;
        }
        if (!_links.Ids.TryGetValue(from, out var source) || !_links.Ids.TryGetValue(to, out var target)) return null;
        return Leg(group, source, target, date);
    }

    internal JourneyLeg? Leg(ArmyFormation group, int source, int target, DateOnly? date)
    {
        if (group.Branch == MilitaryBranch.Air) return Leg(group, _links.Names[source], _links.Names[target], date);
        JourneyLeg? best = null;
        for (int i = _links.Start(source); i < _links.End(source); i++)
            if (_links.Targets[i] == target && Step(group, i, date) is { } leg &&
                (best is null || leg.Days < best.Value.Days)) best = leg;
        return best;
    }

    private JourneyLeg? Step(ArmyFormation group, int index, DateOnly? date)
    {
        // Only raw link physics are shared. Permission, damage, barge capacity
        // and bookings are applied by the caller on each visit.
        var link = _links.Link(index);
        if (group.Branch == MilitaryBranch.Navy ? !link.SeaCrossing : link.FleetOnly) return null;
        if (_links.Dated[index] && date != null) return ComputeStep(group, link, date);
        var mode = group.Branch == MilitaryBranch.Navy ? 3 : group.Mobility == GroundMobility.Mechanized ? 2 :
            group.Branch == MilitaryBranch.Joint ? 1 : 0;
        ref var slot = ref _links.BaseCosts[4 * index + mode];
        if (Volatile.Read(ref slot) is { } saved) return saved.Leg;
        var cost = new Graph.Cost(ComputeStep(group, link, null));
        return (Interlocked.CompareExchange(ref slot, cost, null) ?? cost).Leg;
    }

    private JourneyLeg? ComputeStep(ArmyFormation group, FormationLink link, DateOnly? date)
    {
        var (from, to, sea, fleetOnly, seaDistance) = link;
        var navy = group.Branch == MilitaryBranch.Navy;
        if (navy ? !sea : fleetOnly) return null;
        var km = seaDistance ?? Distance(from, to);
        if (sea) return new(km, navy ? Math.Max(.01, km / 360) : 1 + km / 170, "Sea");
        var capacity = LandCapacity(from, to, date);
        if (capacity <= 0) return null;
        // An inter-hub rail connection is a proxy where only transport access is known.
        bool Hub(string id) => _rail.Contains(id) || scenario.GlobalCalibration && _terrain?.GetValueOrDefault(id)?.TransportAccess >= .65;
        var rail = km >= 100 && Hub(from) && Hub(to);
        var road = group.Mobility == GroundMobility.Mechanized || group.Branch == MilitaryBranch.Joint ||
            scenario.GlobalCalibration && _terrain?.GetValueOrDefault(from)?.TransportAccess >= .3;
        var speed = rail ? 270 : !road ? 55 : group.Mobility == GroundMobility.Mechanized ? 145 : 105;
        return new(km, Math.Max(.01, km / (speed * capacity) + (rail ? .35 : 0)), rail ? "Rail" : road ? "Road" : "Foot");
    }

    public FormationRoute? Find(ArmyFormation formation, string destination, IReadOnlySet<string> accessible,
        bool front = false, DateOnly? date = null, IReadOnlySet<string>? transit = null,
        Func<string, string, string, bool>? open = null) =>
        Find(formation, destination, accessible, (transit ?? accessible).Contains, front, date, open);

    public FormationRoute? Find(ArmyFormation formation, string destination, IReadOnlySet<string> accessible,
        Func<string, bool> transit, bool front = false, DateOnly? date = null,
        Func<string, string, string, bool>? open = null) =>
        Find(formation, destination, accessible, transit, front, date, open, null);

    // One front, one country's transit permissions, one day. Ground mobility
    // changes travel time but never opens a closed edge. Successful
    // routes also require an identical origin and mobility.
    public Func<ArmyFormation, FormationRoute?> LandRoutesTo(string destination, IReadOnlySet<string> accessible,
        Func<string, bool> transit, bool mayEnter, DateOnly date, bool landOnly = false)
    {
        var unreachable = new HashSet<string>(StringComparer.Ordinal);
        var reached = new Dictionary<(string, GroundMobility?), FormationRoute>();
        return group =>
        {
            if (group.Branch != MilitaryBranch.Land) throw new ArgumentException("Expected a land formation.", nameof(group));
            if (unreachable.Contains(group.RegionId)) return null;
            var key = (group.RegionId, group.Mobility);
            if (reached.TryGetValue(key, out var cached)) return cached;
            var result = Find(group, destination, accessible, transit, mayEnter || group.RegionId == destination, date,
                landOnly ? static (_, _, mode) => mode != "Sea" : null, unreachable);
            if (result != null) reached.Add(key, result);
            return result;
        };
    }

    private FormationRoute? Find(ArmyFormation formation, string destination, IReadOnlySet<string> accessible,
        Func<string, bool> transit, bool front, DateOnly? date, Func<string, string, string, bool>? open,
        HashSet<string>? unreachable)
    {
        var origin = formation.RegionId;
        if (!front && !Accessible(formation.Branch, destination, accessible) || !CanStation(formation.Branch, destination)) return null;
        if (origin == destination) return new(0, [origin]);
        if (!CanStation(formation.Branch, origin)) return null;
        if (formation.Branch == MilitaryBranch.Air)
        {
            if (open?.Invoke(origin, destination, "Air") == false || Leg(formation, origin, destination, date) is not { } flight) return null;
            var duration = (int)Math.Ceiling(flight.Days);
            return new(duration, [origin, destination], [0, duration]);
        }

        var work = spare ?? new Search();
        spare = null; // a transit callback may itself start a search
        try
        {
            var names = _links.Names;
            work.Ensure(names.Length);
            var distance = work.Distance;
            var previous = work.Previous;
            var queue = work.Queue;
            var start = _links.Ids[origin];
            var end = _links.Ids[destination];
            work.Touched.Add(start);
            previous[start] = -1;
            distance[start] = 0;
            queue.Enqueue(start, (0, start));
            while (queue.TryDequeue(out var current, out var priority))
            {
                if (priority.Time > distance[current]) continue;
                if (current == end)
                {
                    var path = new List<string>();
                    var times = new List<int>();
                    for (int r = end; r != -1; r = previous[r])
                    {
                        path.Add(names[r]);
                        times.Add((int)Math.Ceiling(distance[r]));
                    }
                    path.Reverse();
                    times.Reverse();
                    return new(Math.Max(1, (int)Math.Ceiling(priority.Time)), [.. path], [.. times]);
                }
                for (int j = _links.Start(current); j < _links.End(current); j++)
                {
                    var next = _links.Targets[j];
                    if (next != end && !Accessible(formation.Branch, names[next], transit)) continue;
                    if (Step(formation, j, date) is not { } leg ||
                        open?.Invoke(names[current], names[next], leg.Mode) == false) continue;
                    var time = priority.Time + leg.Days;
                    if (time >= distance[next]) continue;
                    if (double.IsPositiveInfinity(distance[next])) work.Touched.Add(next);
                    distance[next] = time;
                    previous[next] = current;
                    queue.Enqueue(next, (time, next));
                }
            }
            if (unreachable != null)
                foreach (var id in work.Touched) unreachable.Add(names[id]);
            return null;
        }
        finally
        {
            foreach (var id in work.Touched) work.Distance[id] = double.PositiveInfinity;
            work.Touched.Clear();
            work.Queue.Clear();
            spare = work;
        }
    }

    [ThreadStatic] private static Search? spare;
    private sealed class Search
    {
        internal double[] Distance = [];
        internal int[] Previous = [];
        internal readonly List<int> Touched = [];
        internal readonly PriorityQueue<int, (double Time, int Region)> Queue = new();

        internal void Ensure(int size)
        {
            if (Distance.Length >= size) return;
            Distance = new double[size];
            Array.Fill(Distance, double.PositiveInfinity);
            Previous = new int[size];
        }
    }

    public bool Accessible(MilitaryBranch branch, string region, IReadOnlySet<string> accessible) =>
        Accessible(branch, region, accessible.Contains);

    public bool Accessible(MilitaryBranch branch, string region, Func<string, bool> accessible) =>
        accessible(region) || (branch == MilitaryBranch.Navy && _seaRegions.Contains(region));

    public bool IsOpen(MilitaryBranch branch, FormationMovement movement, DateOnly date)
    {
        if (branch is MilitaryBranch.Air or MilitaryBranch.Navy || movement.Route is not { Length: > 1 } legs) return true;
        for (var index = 1; index < legs.Length; index++)
        {
            var from = legs[index - 1];
            var to = legs[index];
            if (!_links[from].Any(link => link.To == to && link.SeaCrossing && !link.FleetOnly) && LandCapacity(from, to, date) <= 0)
                return false;
        }
        return true;
    }

    internal bool DatedAccess(string from, string to) => _restrictions.Contains(from) || _restrictions.Contains(to);

    private double LandCapacity(string from, string to, DateOnly? date)
    {
        var standing = Math.Sqrt((_terrain?.GetValueOrDefault(from)?.SurfaceCapacity ?? 1) *
            (_terrain?.GetValueOrDefault(to)?.SurfaceCapacity ?? 1));
        if (date is null || !_restrictions.Contains(from) && !_restrictions.Contains(to)) return standing;
        return _restrictions[from].Concat(_restrictions[to]).Where(item => item.From <= date && date < item.Until)
            .DistinctBy(item => item.Id).Aggregate(standing, (capacity, item) => capacity * item.Factor);
    }

    private static HashSet<string> Sites(Scenario scenario, ImmutableArray<string>? configured, MilitaryBranch branch, string mode) =>
        (configured ?? []).Concat((scenario.CivilTransport?.Terminals ?? []).Where(site => site.Mode == mode).Select(site => site.RegionId))
            .Concat((scenario.Security?.Defense ?? []).SelectMany(force => force.Composition?.Presence ?? [])
                .Where(site => site.Branch == branch && (site.ApproximateSite || site.Personnel > 0)).Select(site => site.RegionId))
            .ToHashSet(StringComparer.Ordinal);
}
