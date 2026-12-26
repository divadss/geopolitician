using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class OverseasCalendar
{
    internal readonly record struct Gateway(CivilTerminal Terminal, string Host, ImmutableArray<string> Road, double Cost);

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
        var passage = day.Outbound(country, front.BattleId);
        if (controller != country && !passage.Reinforce(controller) &&
            (!front.MayEnter || controller != front.Opponent)) yield break;
        foreach (var (region, road, cost) in Roads(passage, front, day))
        {
            var (host, sites, baseAccess) = passage.Arrival(region, this);
            foreach (var t in sites)
            {
                var capacity = day.Available(t);
                var handling = capacity > 0 ? Math.Min(30, 1200d / capacity) : 60;
                yield return new(t, host, road, cost + handling - (baseAccess ? 2 : 0));
            }
        }
    }

    internal (string Host, CivilTerminal[] Sites) Receiving(string region, MovementDay day)
    {
        if (day.ReceivingSites.TryGetValue(region, out var result)) return result;
        var owner = _owners[region];
        var host = day.Controllers.GetValueOrDefault(region, owner);
        CivilTerminal[] sites = OpenRear(region, host, day) ? [.. receiving[region]
            .Where(t => day.Open(t) && (t.Mode != "airport" || owner == host))] : [];
        return day.ReceivingSites[region] = (host, sites);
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

    // Keep an existing viable itinerary first and a stalled one last.
    // Resolve equal costs by terminal id and then by original visit order.
    internal struct Arrival(OverseasLift? previous, DateOnly date)
    {
        private readonly bool stalled = previous != null && CampaignViability.Stuck(previous, date);
        private int rank;
        internal Gateway? Best { get; private set; }

        internal void Offer(Gateway candidate)
        {
            var preference = candidate.Terminal.Id == previous?.ReceivingTerminal &&
                candidate.Road.SequenceEqual(previous.Onward ?? []) ? stalled ? 2 : 0 : 1;
            if (Best is { } current)
            {
                if (preference > rank) return;
                if (preference == rank)
                {
                    var cost = candidate.Cost.CompareTo(current.Cost);
                    if (cost > 0 || cost == 0 && string.CompareOrdinal(candidate.Terminal.Id, current.Terminal.Id) >= 0) return;
                }
            }
            Best = candidate;
            rank = preference;
        }
    }

    private IEnumerable<OverseasCampaign> Bridges(DefenseState force, FormationFront[] fronts,
        MovementDay day, Dictionary<string, Gateway> gateways, bool airOnly = false)
    {
        if (fronts.Length == 0) yield break;
        var id = force.CountryId;
        // Preserve the first outbound lift in roster order. The arrival
        // test and the time limit are common to all fronts for this force.
        var missions = new Dictionary<string, (int OnTime, OverseasLift? Prior)>();
        foreach (var group in ArmyFormations.For(force.Composition!))
        {
            if (group.Mission is not { } mission) continue;
            var status = missions.GetValueOrDefault(mission.BattleId);
            if (mission.Lift is { Returning: false } lift) status.Prior ??= lift;
            if (group.Branch == MilitaryBranch.Land && (group.Movement == null ||
                group.Movement.WaitingDays < 7 && group.Movement.ArrivesOn.DayNumber <= day.Date.DayNumber + 7))
                status.OnTime = checked(status.OnTime + group.Personnel);
            missions[mission.BattleId] = status;
        }
        bool? hasFleet = null;
        ImmutableArray<string> initiators = [id];
        foreach (var front in fronts.DistinctBy(f => f.BattleId))
        {
            if (front.Limited || front.Commitment <= 0 || day.Blocked(front.RegionId)) continue;
            var (airKey, seaKey) = day.BridgeKeys(front.BattleId);
            var onTime = missions.GetValueOrDefault(front.BattleId).OnTime;
            var flight = missions.GetValueOrDefault(airKey).Prior;
            var voyage = missions.GetValueOrDefault(seaKey).Prior;
            if (flight == null && voyage == null && onTime >= front.Commitment * (force.ActivePersonnel ?? 0)) continue;
            // Rank both modes in a single pass without materializing every
            // possible receiving terminal for every coalition member.
            var airports = new Arrival(flight, day.Date);
            var ports = new Arrival(voyage, day.Date);
            var any = false;
            foreach (var entry in Gateways(id, front, day))
            {
                any = true;
                if (entry.Terminal.Mode == "airport") airports.Offer(entry);
                // Island relief already uses a dedicated ship-to-shore plan.
                else if (!airOnly && _links.Contains(front.RegionId) && (hasFleet ??= Fleet(force) > 0) &&
                    (entry.Host != id || !_links.Contains(entry.Terminal.RegionId) || entry.Road.Length > 0)) ports.Offer(entry);
            }
            if (!any && onTime == 0) day.BlockDispatch(id, front.BattleId, "No accessible receiving hub");
            if (airports.Best == null && ports.Best == null) continue;
            var defending = _owners[front.RegionId] == id ||
                day.CanReinforce(id, _owners[front.RegionId], front.BattleId);
            if (airports.Best is { } airport) yield return Bridge(airKey, airport, "Airlift");
            if (ports.Best is { } port) yield return Bridge(seaKey, port, "Sealift");

            OverseasCampaign Bridge(string key, Gateway best, string operation)
            {
                gateways[key] = best;
                return new OverseasCampaign(key, best.Host, defending ? [] : initiators, [], [])
                {
                    Operation = operation,
                    LandingBattle = front.BattleId,
                    StagingCountry = best.Host == id ? null : best.Host,
                    StagingRegion = best.Terminal.RegionId,
                    Destination = front.RegionId
                };
            }
        }
    }
}
