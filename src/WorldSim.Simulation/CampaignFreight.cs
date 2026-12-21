using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class CampaignFreight
{
    internal const double StandardLoad = .022; // tonnes per supported person-day

    internal static double Capacity(DefenseState force)
    {
        var level = (force.Recruiting?.Level ?? 0) / 3d;
        return CampaignModel.Throughput(force.ActivePersonnel ?? 0, force.Readiness / 100, level, .55, CampaignTuning.Default);
    }

    internal static double People(DefenseState force, DeploymentLogisticsPolicy policy) =>
        force.Deployment == null ? policy.DailyTransportCapacity : Capacity(force) / StandardLoad;

    // A landing party and the next wave can share a destination. Only the
    // disembarked fraction needs a return supply line. The remainder eats
    // aboard and builds up its carried stock, all from the same paid tonnage.
    internal static (double Aboard, int Days, double Carry) Voyage(IEnumerable<ArmyFormation> units, int people)
    {
        if (people <= 0) return default;
        double atSea = 0, days = 0, carried = 0;
        foreach (var group in units)
        {
            if (group.Mission?.Lift is not { VoyageDays: > 0 } lift) continue;
            if (lift.Arrived) days += group.Personnel * (double)lift.VoyageDays;
            else
            {
                atSea += group.Personnel;
                if (!lift.Returning && lift.Loaded >= group.Personnel)
                    carried += group.Personnel * (double)Math.Min(14, lift.VoyageDays);
            }
        }
        var fraction = Math.Clamp(atSea / people, 0, 1);
        return (fraction, (int)Math.Round(days / Math.Max(1, people - atSea)), carried / people);
    }

    internal static DeploymentSupply? Land(DeploymentSupply? supply, string origin, string destination, int people)
    {
        if (supply == null || origin == destination || people <= 0) return supply;
        var source = supply.Regions.FirstOrDefault(r => r.RegionId == origin);
        if (source is not { Warehouse: { } depot, Personnel: > 0 }) return supply;
        var target = supply.Regions.FirstOrDefault(r => r.RegionId == destination);
        var share = Math.Min(1, people / (double)source.Personnel);
        var carried = depot.Stock.Scale(share);
        var beach = target?.Warehouse ?? new(default, default, default, default, default, default, 1, 0);
        // Keep outstanding voyages bound to their original receiving site.
        var next = (target ?? new(destination, 0, 1, 0, null)) with
        {
            Warehouse = beach with { Stock = beach.Stock.Plus(carried) },
            Personnel = (target?.Personnel ?? 0) + people
        };
        var rows = supply.Regions.Replace(source, source with
        {
            Personnel = Math.Max(0, source.Personnel - people),
            Warehouse = depot with { Stock = carried.ShortOf(depot.Stock) }
        });
        return supply with { Regions = target == null ? rows.Add(next) : rows.Replace(target, next) };
    }

    internal static Dictionary<string, RegionalWarehouse> Supply(DefenseState force, Dictionary<string, int> demand,
        Dictionary<string, RegionalDeploymentSupply> prior, IEnumerable<FormationFront> fronts,
        MovementDay day, double paid, Func<string, double> efficiency, out double spent)
    {
        var loads = ArmyFormations.For(force.Composition!).Where(DeploymentLogistics.IsAway).ToLookup(g => g.Mission!.RegionId);
        var available = Math.Min(paid * StandardLoad, Capacity(force));
        var cargo = new Dictionary<string, FieldCargo>();
        var requests = new Dictionary<string, FieldCargo>();
        var local = new Dictionary<string, FieldCargo>();
        var stock = new Dictionary<string, FieldCargo>();
        var repairs = new Dictionary<string, double>();
        var forwarded = new Dictionary<string, FieldCargo>();
        var received = new Dictionary<string, FieldCargo>();
        var sailing = new Dictionary<string, (double Aboard, int Days, double Carry)>();
        var paths = new HashSet<string>();
        var budget = new Dictionary<string, double>();
        var id = force.CountryId;
        var retained = prior.Values.Where(r => r.Warehouse is { } w && (w.Stock.Tons > .01 || !w.OnRoute.IsEmpty) &&
            (r.Depot > 0 || !w.OnRoute.IsEmpty) && day.Domestic(id, r.RegionId)).Select(r => r.RegionId);
        foreach (var region in demand.Keys.Union(retained).Order(StringComparer.Ordinal))
        {
            var people = demand.GetValueOrDefault(region);
            var troops = loads[region];
            var heavy = troops.Where(g => g.Mobility == GroundMobility.Mechanized).Sum(g => g.Personnel) / Math.Max(1d, people);
            var moving = troops.Where(g => g.Movement != null || g.Mission?.Lift is { Arrived: false }).Sum(g => g.Personnel) / Math.Max(1d, people);
            var front = fronts.FirstOrDefault(f => f.RegionId == region);
            var posture = front.Condition?.Posture;
            var tempo = front.Contact == 0 ? .08 : posture is "Prepared offensive" or "Push forward" or "Break out" ?
                1 : posture is "Entrench" or "Conserve" ? .32 : .45 + .3 * front.Effort;
            cargo[region] = CampaignModel.Consumption(people, heavy, tempo, moving);
            var previous = prior.GetValueOrDefault(region);
            var depot = previous?.Warehouse;
            stock[region] = depot?.Stock ?? default;
            var access = day.SupplyCapacity(region);
            var voyage = sailing[region] = Voyage(troops, people);
            var closed = day.Blocked(region) || previous?.WithdrawUntil > day.Date ||
                front.Condition is { Isolation: > 0, Routes: 0 } && voyage.Days == 0;
            var home = day.Domestic(id, region) && !day.Contested.Contains(region) && !day.Severed(id).Contains(region) &&
                !troops.Any(g => g.Mission?.Lift != null);
            var development = previous?.Depot ?? 0;
            repairs[region] = closed ? 0 : Math.Clamp((depot?.Repairs ?? 0) + .008 * development * access, 0, 1 - access);
            if (!closed) paths.Add(region);
            var flow = closed ? 0 : voyage.Aboard + (1 - voyage.Aboard) * (access + repairs[region]) * day.Surface(region);
            local[region] = home ? new FieldCargo(.06 * cargo[region].Fuel, 0, .35 * cargo[region].Food, .08 * cargo[region].Parts)
                .Scale(flow * (force.Stores?.Availability ?? 1)) : default;
            var target = cargo[region].Scale(1.25 + .8 * development + voyage.Carry + voyage.Days * (1 - voyage.Aboard));
            var pipeline = (depot?.OnRoute ?? []).Aggregate(default(FieldCargo), (sum, batch) => sum.Plus(batch.Cargo));
            requests[region] = stock[region].Plus(local[region]).Plus(pipeline).ShortOf(target);
            budget[region] = Math.Min(requests[region].Tons, available * flow * Math.Min(1, .6 * efficiency(region)));
        }
        // Move only yesterday's surplus through a friendly contiguous edge.
        // Neither newly received cargo nor incoming national deliveries can be relayed today.
        foreach (var region in cargo.Keys.Where(r => budget[r] > 0))
        {
            foreach (var donor in cargo.Keys.Where(r => r != region && paths.Contains(r) &&
                stock[r].Tons > cargo[r].Tons && day.Connects(id, r, region)))
            {
                var surplus = cargo[donor].Plus(forwarded.GetValueOrDefault(donor)).ShortOf(stock[donor]);
                var missing = received.GetValueOrDefault(region).ShortOf(requests[region]);
                var transfer = missing.Minimum(surplus);
                if (transfer.Tons <= 0) continue;
                transfer = transfer.Scale(Math.Min(1, Math.Min(available, budget[region]) / transfer.Tons));
                forwarded[donor] = forwarded.GetValueOrDefault(donor).Plus(transfer);
                received[region] = received.GetValueOrDefault(region).Plus(transfer);
                available -= transfer.Tons;
                budget[region] -= transfer.Tons;
            }
        }
        var total = budget.Values.Sum();
        var ratio = total > 0 ? Math.Clamp(available / total, 0, 1) : 0;
        var result = new Dictionary<string, RegionalWarehouse>();
        spent = 0;
        foreach (var region in cargo.Keys)
        {
            var fromDepot = received.GetValueOrDefault(region);
            var missing = fromDepot.ShortOf(requests[region]);
            var incoming = missing.Scale(Math.Clamp(budget[region] * ratio / Math.Max(1e-10, missing.Tons), 0, 1));
            spent += (incoming.Tons + fromDepot.Tons) / StandardLoad;
            var pending = (prior.GetValueOrDefault(region)?.Warehouse?.OnRoute ?? []).ToBuilder();
            var voyage = sailing[region];
            if (voyage.Days > 0 && incoming.Tons > 0)
            {
                var due = day.Date.AddDays(Math.Min(voyage.Days, DateOnly.MaxValue.DayNumber - day.Date.DayNumber));
                pending.Add(new(due, incoming.Scale(1 - voyage.Aboard)));
                incoming = incoming.Scale(voyage.Aboard);
            }
            for (var i = pending.Count - 1; i >= 0; i--)
            {
                if (pending[i].Due > day.Date || !paths.Contains(region)) continue;
                incoming = incoming.Plus(pending[i].Cargo);
                pending.RemoveAt(i);
            }
            result[region] = CampaignModel.Consume(stock[region], incoming, local[region], cargo[region],
                forwarded.GetValueOrDefault(region), fromDepot, repairs[region]) with
            { OnRoute = pending.ToImmutable() };
        }
        return result;
    }
}
