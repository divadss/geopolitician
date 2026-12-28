using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

// Freight between two regional accounts remains reserved until a receiving
// store actually signs for it. No path or future outcome is stored in the UI.
internal static class DepotTransport
{
    internal static IReadOnlyDictionary<string, double>? CivilDemand(Scenario scenario, SecurityState state, DateOnly date)
    {
        Dictionary<string, double>? demand = null;
        foreach (var flow in state.Displacement ?? [])
        {
            if (flow.LastActiveOn is not { } last || date.DayNumber - last.DayNumber is < 0 or > 30) continue;
            var displaced = flow.DisplacedThisMonth + flow.ReturnedThisMonth;
            if (displaced == 0) displaced = flow.LastMonthDisplaced + flow.LastMonthReturned;
            if (displaced <= 0) continue;
            var country = state.SovereignAt(flow.OriginRegionId, date) ??
                ScenarioIndex.For(scenario).Owners.GetValueOrDefault(flow.OriginRegionId);
            if (country == null) continue;
            demand ??= new(StringComparer.Ordinal);
            demand[country] = demand.GetValueOrDefault(country) +
                displaced / (double)(flow.DisplacedThisMonth + flow.ReturnedThisMonth > 0 ? Math.Max(1, date.Day - 1) : 30);
        }
        return demand;
    }

    // The part of civilian displacement using the same vehicle pool has priority.
    internal static double FreightShare(MovementDay day, string owner)
    {
        if (day.EvacuationDemand?.GetValueOrDefault(owner) is not > 0) return 1;
        var displaced = day.EvacuationDemand[owner];
        var seats = day.Scenario.Security?.Defense.FirstOrDefault(d => d.CountryId == owner)?.Logistics?.DailyTransportCapacity ?? 0;
        return 1 - .35 * displaced / (displaced + Math.Max(1, seats));
    }

    internal static int Days(Scenario scenario, MovementDay? day, string origin, string destination)
    {
        var regions = ScenarioIndex.For(scenario).Regions;
        if (!regions.TryGetValue(origin, out var a) || !regions.TryGetValue(destination, out var b)) return 2;
        const double rad = Math.PI / 180;
        var x = Math.Sin((a.Longitude - b.Longitude) * rad / 2);
        var y = Math.Sin((a.Latitude - b.Latitude) * rad / 2);
        var km = 12742 * Math.Asin(Math.Sqrt(Math.Clamp(y * y +
            Math.Cos(a.Latitude * rad) * Math.Cos(b.Latitude * rad) * x * x, 0, 1)));
        var surface = day == null ? .8 : Math.Min(day.Surface(origin), day.Surface(destination));
        var access = day == null ? 1 : Math.Min(day.SupplyCapacity(origin), day.SupplyCapacity(destination));
        // One handling day plus regional travel. These are game balancing parameters.
        return 1 + (int)Math.Ceiling(Math.Max(1, km) / (240 * Math.Clamp(surface * access, .18, 1)));
    }

    internal static DepotTransfer Dispatch(MovementDay day, string owner, string from, string to,
        AmmunitionLoad rounds, bool evacuation = false) => Dispatch(day.Scenario, day, day.Date, owner, from, to, rounds, evacuation);

    internal static DepotTransfer Dispatch(Scenario scenario, MovementDay? day, DateOnly date, string owner, string from,
        string to, AmmunitionLoad rounds, bool evacuation)
    {
        var duration = Days(scenario, day, from, to);
        var id = FormattableString.Invariant($"{date:yyyyMMdd}/freight/{owner}/{from}/{to}/{(evacuation ? "withdraw" : "supply")}");
        return new(id, date, from, to, rounds, evacuation, date, duration, duration);
    }

    internal static bool Controlled(Scenario scenario, SecurityState state, MovementDay? day, string owner, string region, DateOnly date)
    {
        if (day?.Blocked(region) == true || day?.Severed(owner).Contains(region) == true ||
            state.BufferRegions?.Contains(region) == true) return false;
        foreach (var claim in state.ContestedControl ?? [])
            if (claim.RegionId == region && claim.Since <= date) return false;
        foreach (var held in state.Occupations ?? [])
            if (held.RegionId == region && held.Since <= date && !(held.WithdrawalOn <= date)) return false;
        foreach (var area in state.Administration ?? [])
            if (area.RegionId == region && area.EffectiveOn <= date)
                return area.Administrator == owner && (area.Sovereign == null || area.Sovereign == owner);
        foreach (var transfer in scenario.Successions)
            if (transfer.Since <= date && transfer.Regions.Contains(region)) return transfer.Id == owner;
        return ScenarioIndex.For(scenario).Owners.GetValueOrDefault(region) == owner;
    }

    internal static bool Open(Scenario scenario, SecurityState state, MovementDay? day, string owner, string region, DateOnly date)
    {
        if (!Controlled(scenario, state, day, owner, region, date)) return false;
        foreach (var war in state.Disputes)
        {
            if (war.WarSince == null || war.PeaceOn != null) continue;
            foreach (var battle in war.Battles)
                if (battle.RegionId == region && (battle.ClosedOn == null || battle.ClosedOn >= date)) return false;
        }
        return true;
    }

    // The movement snapshot covers the morning. Recheck the latest results
    // before allowing evening deliveries to a front that has just been cut off.
    private static bool FrontAccessible(SecurityState state, string owner, string region, DateOnly date)
    {
        foreach (var war in state.Disputes)
        {
            if (war.WarSince == null || war.PeaceOn != null) continue;
            foreach (var battle in war.Battles)
            {
                if (battle.RegionId != region || battle.Administrator != owner || battle.ClosedOn < date ||
                    battle.Line is not { LimitedTheatre: false } line || line.On != date) continue;
                var left = owner == (battle.LocalParties?.SideA ?? war.SideA);
                if ((left ? line.ControlB : line.ControlA) >= .8 || (left ? line.Left : line.Right).Isolation > 0) return false;
            }
        }
        return true;
    }

    internal static bool Connected(Scenario scenario, SecurityState state, MovementDay? day, string owner,
        string origin, string destination, DateOnly date, int maxHops = 3)
    {
        if (!Open(scenario, state, day, owner, destination, date)) return false;
        if (origin == destination) return true;
        if (scenario.Security?.FormationNetwork is not { } network) return false;
        var graph = FormationRoutes.Graph.For(scenario, network);
        if (Adjacent(graph, origin, destination)) return true;
        if (maxHops <= 1) return false;
        var visited = new HashSet<string>(StringComparer.Ordinal) { origin };
        var queue = new Queue<(string Region, int Depth)>();
        queue.Enqueue((origin, 0));
        while (queue.TryDequeue(out var item))
            foreach (var link in graph[item.Region])
            {
                if (link.FleetOnly || link.SeaCrossing || !visited.Add(link.To) ||
                    !Open(scenario, state, day, owner, link.To, date)) continue;
                if (Adjacent(graph, link.To, destination)) return true;
                if (item.Depth + 2 < maxHops) queue.Enqueue((link.To, item.Depth + 1));
            }
        return false;
    }

    private static bool Adjacent(FormationRoutes.Graph graph, string origin, string destination)
    {
        foreach (var link in graph[origin])
            if (link.To == destination && !link.FleetOnly && !link.SeaCrossing) return true;
        return false;
    }

    internal static double Space(RegionalDeploymentSupply row, AmmunitionLoad incoming)
    {
        if (row.Warehouse?.Aboard >= 1) return 0;
        if (row.Facility is not { } facility) return double.PositiveInfinity;
        var tons = (row.Warehouse?.OnLand.Tons ?? 0) + incoming.Tons;
        foreach (var shipment in row.Warehouse?.OnRoute ?? []) tons += shipment.Cargo.Rounds.Tons;
        return Math.Max(0, facility.CapacityTons - tons);
    }

    internal static SecurityState Advance(Scenario scenario, SecurityState state, MovementDay? day, DateOnly date,
        ImmutableArray<DepotReport>.Builder reports)
    {
        ImmutableArray<DefenseState>.Builder? changes = null;
        foreach (var (index, force) in state.Defense.Index())
        {
            if (force.DeploymentSupply is not { Transfers: { IsEmpty: false } transfers } supply) continue;
            var owner = force.CountryId;
            var queue = ImmutableArray.CreateBuilder<DepotTransfer>(transfers.Length);
            // These reservations must follow diversions within the same day.
            var reserved = new Dictionary<string, AmmunitionLoad>(StringComparer.Ordinal);
            foreach (var trip in transfers)
                reserved[trip.To] = reserved.GetValueOrDefault(trip.To).Add(trip.Rounds);
            foreach (var batch in transfers)
            {
                if (batch.Updated >= date)
                {
                    if (batch.Departed == date && !batch.Evacuation)
                        reports.Add(Notice(batch, "Supply"));
                    queue.Add(batch);
                    continue;
                }
                var target = supply.At(batch.To);
                var remaining = batch.RemainingDays - 1;
                var heading = batch.ResumeStatus ?? batch.Status;
                // New dispatches reserve capacity in both queues. At unloading
                // time an older transfer has priority over unlanded freight.
                var room = (target?.Facility?.CapacityTons ?? double.PositiveInfinity) -
                    (target?.Warehouse?.OnLand.Tons ?? 0);
                // Routine supply can still reach a friendly active front. An
                // evacuation must end in the rear, even if a second front opens.
                if (target?.Warehouse == null || target.Warehouse.Aboard >= 1 || target.WithdrawUntil > date ||
                    !(batch.Evacuation || heading is "Diverted" or "Returning"
                        ? Open(scenario, state, day, owner, batch.To, date)
                        : Controlled(scenario, state, day, owner, batch.To, date) && FrontAccessible(state, owner, batch.To, date)) ||
                    remaining <= 0 && room <= 1e-9)
                {
                    // Once a dispatch is under way the loss of its point of
                    // origin does not transfer it to the occupying country.
                    var alternate = supply.Regions.Where(r => r.RegionId != batch.To && r.RegionId != batch.From &&
                            r.Warehouse != null && !(r.WithdrawUntil > date) && Space(r, reserved.GetValueOrDefault(r.RegionId)) + 1e-8 >= batch.Rounds.Tons &&
                            Connected(scenario, state, day, owner, batch.From, r.RegionId, date, 1))
                        .OrderBy(r => r.RegionId, StringComparer.Ordinal).FirstOrDefault();
                    var origin = supply.At(batch.From);
                    if (alternate == null && batch.To != batch.From && origin?.Warehouse != null &&
                        !(origin.WithdrawUntil > date) && Space(origin, reserved.GetValueOrDefault(batch.From)) + 1e-8 >= batch.Rounds.Tons &&
                        Open(scenario, state, day, owner, batch.From, date)) alternate = origin;
                    if (alternate == null)
                    {
                        queue.Add(batch with { Updated = date, Status = "Waiting", ResumeStatus = heading });
                        continue;
                    }
                    var days = Days(scenario, day, batch.To, alternate.RegionId);
                    reserved[batch.To] = reserved[batch.To].Minus(batch.Rounds);
                    reserved[alternate.RegionId] = reserved.GetValueOrDefault(alternate.RegionId).Add(batch.Rounds);
                    var diverted = batch with
                    {
                        Updated = date,
                        To = alternate.RegionId,
                        DurationDays = days,
                        RemainingDays = days,
                        Status = alternate.RegionId == batch.From ? "Returning" : "Diverted",
                        ResumeStatus = null
                    };
                    reports.Add(Notice(diverted, "Diverted"));
                    queue.Add(diverted);
                    continue;
                }
                if (remaining > 0)
                {
                    queue.Add(batch with
                    {
                        Updated = date,
                        RemainingDays = remaining,
                        Status = heading,
                        ResumeStatus = null
                    });
                    continue;
                }

                var depot = target.Warehouse;
                var accepted = batch.Rounds;
                if (room + 1e-9 < accepted.Tons)
                {
                    accepted = accepted.Scale(room / accepted.Tons);
                    queue.Add(batch with
                    {
                        Rounds = batch.Rounds.Minus(accepted),
                        RemainingDays = 0,
                        Updated = date,
                        Status = "Waiting",
                        ResumeStatus = heading
                    });
                }
                reserved[batch.To] = reserved[batch.To].Minus(accepted);
                var incoming = default(FieldCargo).WithRounds(accepted);
                var facility = target.Facility;
                if (facility != null)
                {
                    var existing = depot.Stock.Rounds.Tons;
                    var age = batch.AgeDays + (date.DayNumber - batch.Departed.DayNumber);
                    facility = facility with
                    {
                        AgeDays = (facility.AgeDays * existing + age * accepted.Tons) /
                        (existing + accepted.Tons)
                    };
                }
                var arrived = target with
                {
                    Facility = facility,
                    Warehouse = depot with
                    {
                        Stock = depot.Stock.Plus(incoming),
                        Received = depot.Received.Plus(incoming),
                        Aboard = depot.Embarked.Tons / (depot.Stock.Ammunition + accepted.Tons)
                    }
                };
                supply = supply with { Regions = supply.Regions.Replace(target, arrived) };
                reports.Add(Notice(batch with { Rounds = accepted },
                    batch.To == batch.From ? "Returned" : batch.Evacuation ? "Delivered" : "Supplied"));
            }
            changes ??= state.Defense.ToBuilder();
            changes[index] = force with { DeploymentSupply = supply with { Transfers = queue.Count == 0 ? null : queue.DrainToImmutable() } };

            DepotReport Notice(DepotTransfer batch, string stage) => new(
                FormattableString.Invariant($"{date:yyyyMMdd}/{stage}/{batch.Id}"), date, owner, batch.From, "",
                batch.To, Evacuated: batch.Rounds)
            { Stage = stage };
        }
        return changes == null ? state : state with { Defense = changes.MoveToImmutable() };
    }
}
