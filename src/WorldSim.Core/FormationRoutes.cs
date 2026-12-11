using System.Collections.Immutable;

namespace WorldSim.Core;

public sealed record FormationRoute(int Days, ImmutableArray<string> Regions, ImmutableArray<int>? LegArrivalDays = null);

public sealed class FormationRoutes(Scenario scenario, FormationNetwork network)
{
    private readonly Dictionary<string, (double Longitude, double Latitude)> _locations = scenario.Countries.SelectMany(item => item.Regions)
        .Select(item => (item.Id, item.Longitude, item.Latitude))
        .Concat((network.SeaRegions ?? []).Select(item => (item.Id, item.Longitude, item.Latitude)))
        .ToDictionary(item => item.Id, item => (item.Longitude, item.Latitude), StringComparer.Ordinal);
    private readonly HashSet<string> _seaRegions = (network.SeaRegions ?? []).Select(item => item.Id).ToHashSet(StringComparer.Ordinal);
    private readonly ILookup<string, FormationLink> _links = network.Links.SelectMany(link =>
        new[] { link, link with { From = link.To, To = link.From } }).ToLookup(item => item.From, StringComparer.Ordinal);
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

    public FormationRoute? Find(ArmyFormation formation, string destination, IReadOnlySet<string> accessible,
        bool front = false, DateOnly? date = null)
    {
        var origin = formation.RegionId;
        if (!front && !Accessible(formation.Branch, destination, accessible) || !CanStation(formation.Branch, destination)) return null;
        if (origin == destination) return new(0, [origin]);
        if (!CanStation(formation.Branch, origin)) return null;
        if (formation.Branch == MilitaryBranch.Air)
        {
            var distance = Distance(origin, destination);
            return distance <= 2_400 ? new(Math.Max(1, (int)Math.Ceiling(distance / 1_200)), [origin, destination]) : null;
        }

        var speed = formation.Branch switch
        {
            MilitaryBranch.Navy => 360,
            MilitaryBranch.Joint => 105,
            _ => formation.Mobility == GroundMobility.Mechanized ? 145 : 55
        };
        var distanceByRegion = new Dictionary<string, double>(StringComparer.Ordinal) { [origin] = 0 };
        var previous = new Dictionary<string, string>(StringComparer.Ordinal);
        var queue = new PriorityQueue<string, (double Time, string Region)>(
            Comparer<(double Time, string Region)>.Create((a, b) => a.Time != b.Time
                ? a.Time.CompareTo(b.Time) : string.CompareOrdinal(a.Region, b.Region)));
        queue.Enqueue(origin, (0, origin));
        while (queue.TryDequeue(out var current, out var priority))
        {
            if (priority.Time > distanceByRegion[current]) continue;
            if (current == destination)
            {
                var route = new List<string> { destination };
                while (previous.TryGetValue(route[^1], out var prior)) route.Add(prior);
                route.Reverse();
                var days = Math.Max(1, (int)Math.Ceiling(priority.Time));
                return formation.Branch == MilitaryBranch.Navy
                    ? new(days, [.. route], [.. route.Select(region => (int)Math.Ceiling(distanceByRegion[region]))]) : new(days, [.. route]);
            }
            foreach (var (_, next, sea, fleetOnly, seaDistance) in _links[current])
            {
                if (!Accessible(formation.Branch, next, accessible) && next != destination ||
                    (formation.Branch == MilitaryBranch.Navy ? !sea : fleetOnly)) continue;
                var capacity = sea ? 1 : LandCapacity(current, next, date);
                if (capacity <= 0) continue;
                var travel = seaDistance ?? Distance(current, next);
                var time = priority.Time + (sea && formation.Branch != MilitaryBranch.Navy ? 1 + travel / 170 : travel / (speed * capacity));
                if (time >= distanceByRegion.GetValueOrDefault(next, double.PositiveInfinity)) continue;
                distanceByRegion[next] = time;
                previous[next] = current;
                queue.Enqueue(next, (time, next));
            }
        }
        return null;
    }

    public bool Accessible(MilitaryBranch branch, string region, IReadOnlySet<string> accessible) =>
        accessible.Contains(region) || (branch == MilitaryBranch.Navy && _seaRegions.Contains(region));

    public bool CanComplete(MilitaryBranch branch, FormationMovement movement, IReadOnlySet<string> accessible) =>
        Accessible(branch, movement.DestinationRegionId, accessible) && IntermediateAccess(branch, movement, accessible);

    public bool IntermediateAccess(MilitaryBranch branch, FormationMovement movement, IReadOnlySet<string> accessible) =>
        movement.Route?.Skip(1).SkipLast(1).All(region => Accessible(branch, region, accessible)) ?? true;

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

    private double LandCapacity(string from, string to, DateOnly? date)
    {
        var standing = Math.Sqrt((_terrain?.GetValueOrDefault(from)?.SurfaceCapacity ?? 1) *
            (_terrain?.GetValueOrDefault(to)?.SurfaceCapacity ?? 1));
        if (date is null) return standing;
        return _restrictions[from].Concat(_restrictions[to]).Where(item => item.From <= date && date < item.Until)
            .DistinctBy(item => item.Id).Aggregate(standing, (capacity, item) => capacity * item.Factor);
    }

    private static HashSet<string> Sites(Scenario scenario, ImmutableArray<string>? configured, MilitaryBranch branch, string mode) =>
        (configured ?? []).Concat((scenario.CivilTransport?.Terminals ?? []).Where(site => site.Mode == mode).Select(site => site.RegionId))
            .Concat((scenario.Security?.Defense ?? []).SelectMany(force => force.Composition?.Presence ?? [])
                .Where(site => site.Branch == branch && (site.ApproximateSite || site.Personnel > 0)).Select(site => site.RegionId))
            .ToHashSet(StringComparer.Ordinal);
}
