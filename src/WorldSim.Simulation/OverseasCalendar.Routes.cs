using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class OverseasCalendar
{
    internal sealed record Gateway(CivilTerminal Terminal, string Host, ImmutableArray<string> Road, double Cost);

    private bool OpenRear(string region, string host, MovementDay day)
    {
        if (!day.RearAccess.TryGetValue((region, host), out var granted))
            day.RearAccess[(region, host)] = granted = _owners.TryGetValue(region, out var owner) &&
                day.Controllers.GetValueOrDefault(region, owner) == host && (owner == host || day.HeldPort(host, region)) &&
                !day.Blocked(region) && !day.Severed(host).Contains(region) && !day.Contested.Contains(region);
        return granted;
    }

    // Revalidate every host on a mixed route, including the road after the
    // receiving terminal. A permit for the port does not cover the next country.
    private bool OpenCorridor(string region, string country, MovementDay day, string? battle)
    {
        if (!_owners.TryGetValue(region, out var owner)) return false;
        var host = day.Controllers.GetValueOrDefault(region, owner);
        return OpenRear(region, host, day) && (country == host || day.Permission(country, host, false, null, battle) != null);
    }

    // Search backwards from the last legal entry into the battle. Do not cross
    // neutral territory on the way from a friendly port or airport.
    internal IEnumerable<Gateway> Gateways(string country, FormationFront front, MovementDay day)
    {
        if (_routes == null || day.Blocked(front.RegionId) ||
            !_owners.TryGetValue(front.RegionId, out var owner)) yield break;
        var controller = day.Controllers.GetValueOrDefault(front.RegionId, owner);
        if (controller != country && !day.CanReinforce(country, controller, front.BattleId) &&
            (!front.MayEnter || controller != front.Opponent)) yield break;
        foreach (var (region, road, cost) in Roads(country, front, day))
        {
            var host = day.Controllers.GetValueOrDefault(region, _owners[region]);
            if (!OpenRear(region, host, day) || !day.SupplyHost(country, host, region, front.BattleId)) continue;
            var baseAccess = day.ReceivingBase(country, host, region);
            if (!day.ReceivingSites.TryGetValue((region, host), out var sites))
                day.ReceivingSites[(region, host)] = sites = receiving[region]
                    .Where(t => day.Open(t) && (t.Mode != "airport" || _owners[region] == host)).ToArray();
            foreach (var t in sites)
            {
                var capacity = day.Available(t);
                var handling = capacity > 0 ? Math.Min(30, 1200d / capacity) : 60;
                yield return new(t, host, road, cost + handling - (baseAccess ? 2 : 0));
            }
        }
    }

    private sealed record Road(string Region, ImmutableArray<string> Path, double Cost);
    private sealed record Reach(Road[] Terminals, Dictionary<string, double> Access,
        Dictionary<(string Region, int Days), double> Delays);
    private readonly Dictionary<string, List<Reach>> corridors = new();
    private readonly Dictionary<(string From, string To), double> distance = new();

    // Share only the road part. Terminal capacity, reservations, hosts and
    // permission to unload are evaluated against the current movement board.
    private Road[] Roads(string country, FormationFront front, MovementDay day)
    {
        lock (corridors)
        {
            if (!corridors.TryGetValue(front.RegionId, out var saved))
            {
                if (corridors.Count >= 128) corridors.Remove(corridors.Keys.First());
                corridors[front.RegionId] = saved = [];
            }
            var timing = SettlementTimer.Detailed();
            double Speed(string region) => OpenCorridor(region, country, day, front.BattleId)
                ? Math.Max(.15, day.Surface(region) * day.SupplyCapacity(region)) : 0;
            double Wait((string Region, int Days) key) =>
                Math.Min(6, day.Marches?.Congestion(key.Region, key.Days) ?? 0);
            bool Valid(Reach prior)
            {
                foreach (var (region, speed) in prior.Access)
                    if (Speed(region) != speed) return false;
                foreach (var (key, delay) in prior.Delays)
                    if (Wait(key) != delay) return false;
                return true;
            }
            foreach (var old in saved)
                if (Valid(old))
                {
                    SettlementTimer.Lookup("road.hit");
                    timing.Next("route.validate");
                    return old.Terminals;
                }
            timing.Next("route.validate");
            SettlementTimer.Lookup("road.build");

            // The common hit path allocates no new dependency maps.
            var access = new Dictionary<string, double>();
            var delays = new Dictionary<(string Region, int Days), double>();
            double Access(string r) => access.TryGetValue(r, out var cached) ? cached : access[r] = Speed(r);
            double Delay((string Region, int Days) key) => delays.TryGetValue(key, out var cached) ? cached : delays[key] = Wait(key);
            var paths = new List<Road>();
            // The heap stores parent indices, not copies of the entire itinerary.
            // Expand a path only for actual receiving regions.
            var queue = new PriorityQueue<(string Region, int Parent, int Length), double>();
            var nodes = new List<(string Region, int Parent, int Days)>();
            var seen = new HashSet<string>();
            queue.Enqueue((front.RegionId, -1, 0), 0);
            while (queue.TryDequeue(out var node, out var cost))
            {
                var (region, parent, length) = node;
                if (!seen.Add(region)) continue;
                if (receiving.Contains(region))
                {
                    var path = ImmutableArray.CreateBuilder<string>(length);
                    for (int k = parent; k != -1; k = nodes[k].Parent)
                    {
                        var step = nodes[k];
                        for (int j = 0; j < step.Days; j++) path.Add(step.Region);
                    }
                    paths.Add(new(region, path.MoveToImmutable(), cost));
                }
                if (length >= 18) continue;
                foreach (var previous in _links[region])
                {
                    if (seen.Contains(previous) || !_owners.ContainsKey(previous)) continue;
                    var speed = Access(previous);
                    if (speed == 0) continue;
                    if (!distance.TryGetValue((previous, region), out var km))
                        distance[(previous, region)] = km = _routes!.Distance(previous, region);
                    var days = Math.Max(1, (int)Math.Ceiling(km / (180 * speed)));
                    if (days + length > 18) continue;
                    var key = (previous, days);
                    var delay = Delay(key);
                    nodes.Add((previous, parent, days));
                    queue.Enqueue((previous, nodes.Count - 1, length + days), cost + days + delay);
                }
            }
            // Both denied and traversed regions are dependencies. Newly opened
            // borders can invalidate an otherwise unchanged successful path.
            if (saved.Count == 4) saved.RemoveAt(0);
            var result = new Reach(paths.ToArray(), access, delays);
            saved.Add(result);
            timing.Next("route.rebuild");
            return result.Terminals;
        }
    }

    private readonly ILookup<string, CivilTerminal> _byRegion = (scenario.CivilTransport?.Terminals ?? [])
        .Where(t => t.Mode is "airport" or "port").ToLookup(t => t.RegionId);

    // Structural eligibility only. Check actual availability and reservations on each visit.
    private readonly ILookup<string, CivilTerminal> receiving = (scenario.CivilTransport?.Terminals ?? [])
        .Where(t => t.Mode == "airport" && t.MonthlyCapacity.Passengers > 0 ||
            t.Mode == "port" && !t.SmallLanding && !t.Caspian &&
            scenario.Security?.FormationNetwork?.InlandPorts?.Contains(t.RegionId) != true)
        .ToLookup(t => t.RegionId);

    // Each departure board sees one guest and one morning's transit decisions.
    // Failed searches share the inaccessible component only for the same embarkation.
    private Func<ArmyFormation, string, ImmutableArray<string>?> Approaches(string country, MovementDay day,
        IReadOnlySet<string> stations)
    {
        var access = new Dictionary<string, bool>(StringComparer.Ordinal);
        var searches = new Dictionary<string, Func<ArmyFormation, FormationRoute?>>(StringComparer.Ordinal);
        var itineraries = new Dictionary<FormationRoute, ImmutableArray<string>?>(ReferenceEqualityComparer.Instance);
        bool Allowed(string region)
        {
            if (!access.TryGetValue(region, out var granted))
                access[region] = granted = OpenCorridor(region, country, day, null);
            return granted;
        }
        return (group, embark) =>
        {
            if (group.RegionId == embark) return [];
            if (_routes == null) return null;
            if (!searches.TryGetValue(embark, out var find))
                searches[embark] = find = _routes.LandRoutesTo(embark, stations, Allowed, false, day.Date, landOnly: true);
            if (find(group) is not { } path) return null;
            if (!itineraries.TryGetValue(path, out var road)) itineraries[path] = road = RoadItinerary(path);
            return road;
        };
    }

    private static ImmutableArray<string>? RoadItinerary(FormationRoute? path)
    {
        if (path?.LegArrivalDays is not { } times) return null;
        var road = ImmutableArray.CreateBuilder<string>();
        for (var i = 1; i < path.Regions.Length; i++)
            for (var d = times[i - 1]; d < times[i]; d++) road.Add(path.Regions[i - 1]);
        return road.ToImmutable();
    }

    // Road time is part of the itinerary, not an instantaneous offset after
    // landing. The last leg uses the same daily road budget as normal marches.
    internal static int AdvanceTransfer(int remaining, ImmutableArray<string>? road, double load, MovementDay day)
    {
        if (remaining <= 0) return 0;
        if (road is not { } itinerary || remaining > itinerary.Length) return remaining - 1;
        var region = itinerary[^remaining];
        if (day.Blocked(region) || day.Contested.Contains(region)) return remaining;
        if (day.Marches is { } board)
        {
            if (board.Capacity(region) - board.Occupied(region) < load) return remaining;
            board.Passage(region, load);
        }
        return remaining - 1;
    }

    private IEnumerable<OverseasCampaign> Bridges(DefenseState force, IEnumerable<FormationFront> fronts,
        MovementDay day, Dictionary<string, Gateway> gateways, bool airOnly = false)
    {
        var id = force.CountryId;
        var groups = ArmyFormations.For(force.Composition!);
        var missions = groups.Where(g => g.Mission != null).ToLookup(g => g.Mission!.BattleId);
        foreach (var front in fronts.DistinctBy(f => f.BattleId))
        {
            if (front.Limited || front.Commitment <= 0 || day.Blocked(front.RegionId)) continue;
            var airKey = "air/" + front.BattleId;
            var seaKey = "sea/" + front.BattleId;
            var onTime = missions[front.BattleId].Where(g => g.Branch == MilitaryBranch.Land &&
                (g.Movement == null ||
                    g.Movement.WaitingDays < 7 && g.Movement.ArrivesOn.DayNumber <= day.Date.DayNumber + 7))
                .Sum(g => g.Personnel);
            var active = missions[airKey].Concat(missions[seaKey])
                .Where(g => g.Mission?.Lift is { Returning: false }).ToArray();
            if (active.Length == 0 && onTime >= front.Commitment * (force.ActivePersonnel ?? 0)) continue;
            // Air and sea selection consume one validated set of paths.
            var choices = Gateways(id, front, day).ToArray();
            if (choices.Length == 0 && onTime == 0)
                day.BlockDispatch(id, front.BattleId, "No accessible receiving hub");
            foreach (var mode in new[] { "airport", "port" })
            {
                var air = mode == "airport";
                var key = air ? airKey : seaKey;
                var previous = active.FirstOrDefault(g => g.Mission!.BattleId == key)?.Mission!.Lift;
                var stalled = previous != null && CampaignViability.Stuck(previous, day.Date);
                // Island relief already uses a dedicated ship-to-shore plan.
                if (!air && (airOnly || !_links.Contains(front.RegionId) || Fleet(force) <= 0)) continue;
                var best = choices.Where(x => x.Terminal.Mode == mode &&
                        (air || x.Host != id || !_links.Contains(x.Terminal.RegionId) || x.Road.Length > 0))
                    .OrderBy(x => x.Terminal.Id == previous?.ReceivingTerminal && x.Road.SequenceEqual(previous.Onward ?? []) ? stalled ? 2 : 0 : 1)
                    .ThenBy(x => x.Cost).ThenBy(x => x.Terminal.Id, StringComparer.Ordinal).FirstOrDefault();
                if (best == null) continue;
                gateways[key] = best;
                var defending = _owners[front.RegionId] == id ||
                    day.CanReinforce(id, _owners[front.RegionId], front.BattleId);
                yield return new OverseasCampaign(key, best.Host, defending ? [] : [id], [], [])
                {
                    Operation = air ? "Airlift" : "Sealift",
                    LandingBattle = front.BattleId,
                    StagingCountry = best.Host == id ? null : best.Host,
                    StagingRegion = best.Terminal.RegionId,
                    Destination = front.RegionId
                };
            }
        }
    }
}
