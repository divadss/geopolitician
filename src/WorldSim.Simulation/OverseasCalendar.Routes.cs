using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class OverseasCalendar
{
    internal readonly record struct Gateway(CivilTerminal Terminal, string Host, ImmutableArray<string> Road,
        double Cost, bool HasCapacity = true);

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

    private bool OpenRoad(ImmutableArray<string> road, int first, string country, MovementDay day, string? battle)
    {
        for (var i = first; i < road.Length; i++)
            if ((i == first || road[i] != road[i - 1]) && !OpenCorridor(road[i], country, day, battle))
                return false;
        return true;
    }

    internal static OverseasLift Recall(OverseasLift lift)
    {
        // Reverse the stages actually covered. The first sea or air leg begins
        // after boarding. A partial road stage still has to bring its last
        // batch home. Old saves may have no recorded duration for the voyage.
        var days = lift.MarchedDays + (lift.RoadProgress > 0 ? 1 : 0);
        if (lift.Loaded > 0)
        {
            if (lift.VoyageDays == 0) days += lift.Mode == "airport" ? 3 : 12;
            else days += Math.Max(0, lift.VoyageDays - (lift.Unloaded > 0 ? 0 : lift.Remaining));
        }
        return lift with
        {
            Returning = true,
            LandingBattle = null,
            Approach = null,
            RoadProgress = 0,
            Remaining = Math.Max(1, days)
        };
    }

    // A closure behind a landed column can cut its resupply or hold up its
    // slower equipment convoy. It cannot put the column back on the ship.
    internal bool Reception(string country, OverseasCampaign campaign, OverseasLift lift, MovementDay day,
        EquipmentConvoy? equipment = null, bool resupply = false)
    {
        var road = lift.Onward ?? [];
        var remaining = equipment?.Remaining ?? lift.Remaining;
        // A ship already past the stop can finish the journey. Replacement
        // cargo and convoys still approaching it need current access.
        if (lift.Refuelling is { } stop && (resupply || remaining > lift.VoyageDays - stop.DepartureDay) &&
            !day.NavalSites(day.Security.Stations, country, day.Date).Any(s => s.Region == stop.Region && s.Condition >= .5))
            return false;
        if (resupply || remaining > road.Length)
        {
            if (campaign.StagingCountry is { } host && day.Permission(country, host, false, null, campaign.LandingBattle) == null)
                return false;
            var terminal = equipment == null ? lift.ReceivingTerminal : equipment.ReceivingTerminal;
            if (lift.Mode == "port" && _routes != null && _terminals.TryGetValue(lift.Terminal, out var from) &&
                (terminal != null && _terminals.TryGetValue(terminal, out var arrival) ? arrival.RegionId :
                    campaign.Theatre?.Coast ?? campaign.Destination) is { } coast &&
                !double.IsFinite(SeaPassages.Sailing(scenario, _routes, day.Security, country, from.RegionId, coast))) return false;
            if (terminal == null)
            {
                if (equipment == null && campaign.Operation is "Transit" or "Airlift" or "Sealift") return false;
            }
            else if (!_terminals.TryGetValue(terminal, out var end) ||
                end.RegionId != (campaign.StagingRegion ?? campaign.Destination) ||
                !Controlled(end, campaign.StagingCountry ?? campaign.Defender, day)) return false;
        }
        var first = resupply ? 0 : Math.Max(0, road.Length - remaining);
        return OpenRoad(road, first, country, day, campaign.LandingBattle);
    }

    // A replacement load starts afresh. It may use today's authorised gateway
    // without diverting an arrived column or rewriting a shipment already at sea.
    internal OverseasLift? ResupplyRoute(string country, OverseasCampaign campaign, OverseasLift lift,
        MovementDay day, Gateway? alternative)
    {
        if (Reception(country, campaign, lift, day, resupply: true)) return lift;
        if (!lift.Arrived || alternative is not { HasCapacity: true } via || via.Terminal.Mode != lift.Mode ||
            !_terminals.TryGetValue(lift.Terminal, out var from) || from.Mode != lift.Mode ||
            via.Terminal.Id == lift.ReceivingTerminal && via.Road.SequenceEqual(lift.Onward ?? [])) return null;
        var route = lift with
        {
            ReceivingTerminal = via.Terminal.Id,
            Onward = via.Road.IsEmpty ? null : via.Road,
            VoyageDays = TravelDays(from, via.Terminal, null) + via.Road.Length
        };
        return Reception(country, campaign, route, day, resupply: true) ? route : null;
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
                yield return new(t, host, road, cost + handling - (baseAccess ? 2 : 0), capacity > 0);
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
    internal static (int Remaining, double Progress) AdvanceTransfer(int remaining, ImmutableArray<string>? road,
        double load, MovementDay day, double progress = 0, DateOnly? last = null)
    {
        if (remaining <= 0) return (0, 0);
        if (road is not { } itinerary || remaining > itinerary.Length) return (remaining - 1, 0);
        var region = itinerary[^remaining];
        if (day.Blocked(region) || day.Contested.Contains(region)) return (remaining, progress);
        if (load > 0 && day.Marches is { } board)
        {
            // Keep a column together in a short queue. After the same three
            // days used for a march detour, or when even an empty road cannot
            // take it, move in batches. It arrives only with its last batch.
            var capacity = board.Capacity(region);
            var pending = load * (1 - progress);
            if (progress == 0 && load <= capacity && board.Available(region, last) < pending &&
                (last == null || day.Date.DayNumber - last.Value.DayNumber < MarchBoard.QueueDays)) return (remaining, 0);
            var carried = board.Passage(region, pending, last);
            if (pending - carried > 1e-8) return (remaining, progress + carried / load);
        }
        return (remaining - 1, 0);
    }

    // Diversion changes the length of the trip, not the time already
    // travelled. A change of road at the same hub needs no extra flight.
    internal OverseasLift Divert(OverseasLift lift, Gateway target, CivilTerminal? dock, DateOnly date)
    {
        var oldRoad = lift.Onward?.Length ?? 0;
        if (lift.Returning || lift.Loaded == 0 || lift.Remaining <= oldRoad ||
            lift.ReceivingTerminal is not { } prior || !_terminals.TryGetValue(prior, out var previous) ||
            lift.Mode != target.Terminal.Mode) return lift;
        var roadChange = target.Road.Length - oldRoad;
        int Detour(CivilTerminal from, CivilTerminal to) =>
            from.RegionId == to.RegionId ? 0 : TravelDays(from, to, null);
        var freight = lift.Freight;
        if (freight != null)
        {
            if (dock == null || dock.RegionId != target.Terminal.RegionId || freight.Remaining <= oldRoad ||
                !_terminals.TryGetValue(freight.Terminal, out var origin) || origin.Mode != dock.Mode ||
                freight.ReceivingTerminal is not { } receiving || !_terminals.TryGetValue(receiving, out var end))
                return lift;
            // Equipment still at the origin takes the direct route, with the
            // same extra handling day as a new booking. Loaded cargo detours.
            freight = freight with
            {
                ReceivingTerminal = dock.Id,
                Remaining = freight.Loaded == 0 ? TravelDays(origin, dock, null) + target.Road.Length + 1 :
                    freight.Remaining + Detour(end, dock) + roadChange
            };
        }
        var delay = Detour(previous, target.Terminal) + roadChange;
        return lift with
        {
            ReceivingTerminal = target.Terminal.Id,
            Onward = target.Road,
            Remaining = lift.Remaining + delay,
            VoyageDays = Math.Max(lift.VoyageDays, lift.Remaining) + delay,
            Freight = freight,
            AdvancedOn = date
        };
    }

    // Keep a moving convoy on course through temporary congestion. New
    // departures and diversions need free capacity before distance matters.
    internal struct Arrival(OverseasLift? previous, DateOnly date)
    {
        private readonly bool stalled = previous != null && CampaignViability.Stuck(previous, date);
        private int rank;
        internal Gateway? Best { get; private set; }

        internal void Offer(Gateway candidate)
        {
            var continuing = candidate.Terminal.Id == previous?.ReceivingTerminal &&
                candidate.Road.SequenceEqual(previous.Onward ?? []);
            var preference = continuing && !stalled ? 0
                : (candidate.HasCapacity ? 1 : 3) + (continuing ? 1 : 0);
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

    private static Dictionary<string, string> ForwardBases(string id, MovementDay day) =>
        day.Security.Disputes.Where(w => w.Initiator == id)
            .SelectMany(w => CampaignViability.Partners(w, id)).Distinct()
            .Where(host => day.Permission(id, host, false, null) != null && day.Access(id, host)?.Hub != null)
            .ToDictionary(host => day.Access(id, host)!.Hub!, host => host);

    // Both ends must admit the same mode. This is a feasibility check before
    // shared transport is assigned. Only dispatch actually books the capacity.
    internal Func<FormationFront, bool> SupportBridge(DefenseState force, MovementDay day)
    {
        var id = force.CountryId;
        var forward = ForwardBases(id, day);
        var air = false;
        var sea = false;
        foreach (var t in _ports[id].Concat(forward.Keys.SelectMany(region => _byRegion[region])))
        {
            if (!Controlled(t, id, day) && !(forward.TryGetValue(t.RegionId, out var host) && Controlled(t, host, day)) ||
                day.Available(t) <= 0) continue;
            if (t.Mode == "airport") air = true;
            if (t.Mode == "port" && !t.Caspian && !t.SmallLanding &&
                scenario.Security?.FormationNetwork?.InlandPorts?.Contains(t.RegionId) != true) sea = true;
        }
        sea &= Fleet(force, day.Date) > 0;
        if (!air && !sea) return static _ => false;
        return front => front.Commitment * (force.ActivePersonnel ?? 0) >= MinimumLandingParty &&
            Gateways(id, front, day).Any(entry => entry.HasCapacity &&
            (entry.Terminal.Mode == "airport" ? air : sea && _links.Contains(front.RegionId) &&
                (entry.Host != id || !_links.Contains(entry.Terminal.RegionId) || entry.Road.Length > 0)));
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
            if (group.Branch == MilitaryBranch.Land && (group.Movement is { } movement
                ? DeploymentLogistics.Approaching(movement, mission.RegionId) &&
                    movement.ArrivesOn.DayNumber <= day.Date.DayNumber + DeploymentLogistics.ReinforcementHorizon
                : DeploymentLogistics.PresentAt(group, mission.BattleId, mission.RegionId)))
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
            // Existing columns keep their route even when demand falls below
            // the minimum for a new departure.
            if (flight == null && voyage == null &&
                front.Commitment * (force.ActivePersonnel ?? 0) - onTime < MinimumLandingParty) continue;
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
                else if (!airOnly && _links.Contains(front.RegionId) && (hasFleet ??= Fleet(force, day.Date) > 0) &&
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
