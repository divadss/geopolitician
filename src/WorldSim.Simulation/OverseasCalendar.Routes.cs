using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class OverseasCalendar
{
    internal sealed record Gateway(CivilTerminal Terminal, string Host, ImmutableArray<string> Road, double Cost);

    private bool OpenRear(string region, string host, MovementDay day) =>
        _owners.TryGetValue(region, out var owner) && day.Controllers.GetValueOrDefault(region, owner) == host &&
        (owner == host || day.HeldPort(host, region)) &&
        !day.Blocked(region) && !day.Severed(host).Contains(region) && !day.Contested.Contains(region);

    // Revalidate every host on a mixed route, including the road after the
    // receiving terminal. A permit for the port does not cover the next country.
    private bool OpenCorridor(string region, string country, MovementDay day)
    {
        if (!_owners.TryGetValue(region, out var owner)) return false;
        var host = day.Controllers.GetValueOrDefault(region, owner);
        return OpenRear(region, host, day) && (country == host || day.Permission(country, host, false, null) != null);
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
        var queue = new PriorityQueue<(string Region, ImmutableArray<string> Road), double>();
        var seen = new HashSet<string>();
        queue.Enqueue((front.RegionId, []), 0);
        while (queue.TryDequeue(out var node, out var cost))
        {
            var (region, road) = node;
            if (!seen.Add(region) || !_owners.TryGetValue(region, out var host)) continue;
            host = day.Controllers.GetValueOrDefault(region, host);
            var open = OpenRear(region, host, day);
            if (open && day.SupplyHost(country, host, region, front.BattleId))
            {
                foreach (var t in _byRegion[region])
                {
                    if (!day.Open(t) || t.Mode == "airport" && (t.MonthlyCapacity.Passengers <= 0 || _owners[region] != host) ||
                        t.Mode == "port" && (t.SmallLanding || t.Caspian ||
                            scenario.Security?.FormationNetwork?.InlandPorts?.Contains(region) == true)) continue;
                    var capacity = day.Available(t);
                    var handling = capacity > 0 ? Math.Min(30, 1200d / capacity) : 60;
                    var baseAccess = day.StationAccess(country, host, region) || day.Depots(country).Contains(region);
                    yield return new(t, host, road, cost + handling - (baseAccess ? 2 : 0));
                }
            }
            if (road.Length >= 18 || !open && region != front.RegionId) continue;
            foreach (var previous in _links[region])
            {
                if (seen.Contains(previous) || !_owners.TryGetValue(previous, out var rear)) continue;
                rear = day.Controllers.GetValueOrDefault(previous, rear);
                if (!OpenRear(previous, rear, day)) continue;
                if (rear != country && day.Permission(country, rear, false, null) == null) continue;
                var days = Math.Max(1, (int)Math.Ceiling(_routes.Distance(previous, region) /
                    (180 * Math.Max(.15, day.Surface(previous) * day.SupplyCapacity(previous)))));
                if (days + road.Length > 18) continue;
                var congestion = day.Marches?.Congestion(previous, days) ?? 0;
                queue.Enqueue((previous, [.. Enumerable.Repeat(previous, days), .. road]),
                    cost + days + Math.Min(6, congestion));
            }
        }
    }

    private readonly ILookup<string, CivilTerminal> _byRegion = (scenario.CivilTransport?.Terminals ?? [])
        .Where(t => t.Mode is "airport" or "port").ToLookup(t => t.RegionId);

    private ImmutableArray<string>? Approach(ArmyFormation group, string embark, string country, MovementDay day,
        IReadOnlySet<string> stations)
    {
        if (group.RegionId == embark) return [];
        var path = _routes?.Find(group, embark, stations, r => OpenRear(r, country, day),
            date: day.Date, open: (_, _, mode) => mode != "Sea");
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
        foreach (var front in fronts.DistinctBy(f => f.BattleId))
        {
            if (front.Limited || front.Commitment <= 0 || day.Blocked(front.RegionId)) continue;
            var airKey = "air/" + front.BattleId;
            var seaKey = "sea/" + front.BattleId;
            var onTime = groups.Where(g => g.Branch == MilitaryBranch.Land &&
                g.Mission?.BattleId == front.BattleId && (g.Movement == null ||
                    g.Movement.WaitingDays < 7 && g.Movement.ArrivesOn.DayNumber <= day.Date.DayNumber + 7))
                .Sum(g => g.Personnel);
            var active = groups.Where(g => g.Mission?.Lift is { Returning: false } &&
                (g.Mission.BattleId == airKey || g.Mission.BattleId == seaKey)).ToArray();
            if (active.Length == 0 && onTime >= front.Commitment * (force.ActivePersonnel ?? 0)) continue;
            var choices = Gateways(id, front, day).ToArray();
            if (choices.Length == 0 && onTime == 0)
                day.BlockDispatch(id, front.BattleId, "No accessible receiving hub");
            foreach (var mode in new[] { "airport", "port" })
            {
                var air = mode == "airport";
                var key = air ? airKey : seaKey;
                var previous = active.FirstOrDefault(g => g.Mission!.BattleId == key)?.Mission!.Lift;
                // Island relief already uses a dedicated ship-to-shore plan.
                if (!air && (airOnly || !_links.Contains(front.RegionId) || Fleet(force) <= 0)) continue;
                var best = choices.Where(x => x.Terminal.Mode == mode &&
                        (air || x.Host != id || !_links.Contains(x.Terminal.RegionId) || x.Road.Length > 0))
                    .OrderBy(x => x.Terminal.Id == previous?.ReceivingTerminal && x.Road.SequenceEqual(previous.Onward ?? []) ? 0 : 1)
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
