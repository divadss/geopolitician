using System.Collections.Immutable;

namespace WorldSim.Core;

public sealed record FormationRoute(int Days, ImmutableArray<string> Regions);

public sealed class FormationRoutes(Scenario scenario, FormationNetwork network)
{
    private readonly Dictionary<string, RegionDefinition> _regions = scenario.Countries.SelectMany(item => item.Regions)
        .ToDictionary(item => item.Id, StringComparer.Ordinal);
    private readonly ILookup<string, (string To, bool SeaCrossing)> _links = network.Links.SelectMany(link =>
        new[] { (From: link.From, To: link.To, link.SeaCrossing), (From: link.To, To: link.From, link.SeaCrossing) })
        .ToLookup(item => item.From, item => (item.To, item.SeaCrossing), StringComparer.Ordinal);
    private readonly HashSet<string> _airfields = Sites(scenario, network.Airfields, MilitaryBranch.Air, "airport");
    private readonly HashSet<string> _ports = Sites(scenario, network.Ports, MilitaryBranch.Navy, "port");

    public bool CanStation(MilitaryBranch branch, string region) => branch switch
    {
        MilitaryBranch.Air => _airfields.Contains(region),
        MilitaryBranch.Navy => _ports.Contains(region),
        MilitaryBranch.Land or MilitaryBranch.Joint => _regions.ContainsKey(region),
        _ => false
    };

    public double Distance(string from, string to)
    {
        const double radians = Math.PI / 180;
        var a = _regions[from];
        var b = _regions[to];
        var latitude = Math.Sin((a.Latitude - b.Latitude) * radians / 2);
        var longitude = Math.Sin((a.Longitude - b.Longitude) * radians / 2);
        var chord = latitude * latitude + Math.Cos(a.Latitude * radians) * Math.Cos(b.Latitude * radians) * longitude * longitude;
        return 12_742 * Math.Asin(Math.Sqrt(Math.Clamp(chord, 0, 1))) * network.DistanceScale;
    }

    public FormationRoute? Transfer(ArmyFormation formation, string destination, SecurityState security, string country, DateOnly date)
    {
        var owners = ArmyFormations.RegionOwners(scenario);
        var controllers = ArmyFormations.Controllers(security);
        var accessible = ArmyFormations.Stationable(scenario, owners, controllers, country, date);
        var route = Find(formation, destination, accessible);
        if (route is not { Days: > 0 } || route.Days > DateOnly.MaxValue.DayNumber - date.DayNumber) return null;
        var atArrival = ArmyFormations.Stationable(scenario, owners, controllers, country, date.AddDays(route.Days));
        return route.Regions.Skip(1).All(atArrival.Contains) ? route : null;
    }

    public FormationRoute? Find(ArmyFormation formation, string destination, IReadOnlySet<string> accessible, bool front = false)
    {
        var origin = formation.RegionId;
        if (!front && !accessible.Contains(destination) || !CanStation(formation.Branch, destination)) return null;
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
                return new(Math.Max(1, (int)Math.Ceiling(priority.Time)), [.. route]);
            }
            foreach (var (next, sea) in _links[current])
            {
                if (!accessible.Contains(next) && next != destination ||
                    formation.Branch == MilitaryBranch.Navy && !sea) continue;
                var travel = Distance(current, next);
                var time = priority.Time + (sea && formation.Branch != MilitaryBranch.Navy ? 1 + travel / 170 : travel / speed);
                if (time >= distanceByRegion.GetValueOrDefault(next, double.PositiveInfinity)) continue;
                distanceByRegion[next] = time;
                previous[next] = current;
                queue.Enqueue(next, (time, next));
            }
        }
        return null;
    }

    private static HashSet<string> Sites(Scenario scenario, ImmutableArray<string>? configured, MilitaryBranch branch, string mode) =>
        (configured ?? []).Concat((scenario.CivilTransport?.Terminals ?? []).Where(site => site.Mode == mode).Select(site => site.RegionId))
            .Concat((scenario.Security?.Defense ?? []).SelectMany(force => force.Composition?.Presence ?? [])
                .Where(site => site.Branch == branch && (site.ApproximateSite || site.Personnel > 0)).Select(site => site.RegionId))
            .ToHashSet(StringComparer.Ordinal);
}
