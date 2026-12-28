using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class CampaignFreight
{
    internal const double StandardLoad = .022; // tonnes per supported person-day

    internal static double Capacity(DefenseState force)
    {
        var level = (force.Recruiting?.Level ?? 0) / 3d;
        return CampaignModel.Throughput(force.ActivePersonnel ?? 0, force.Readiness / 100, level, .55, CampaignTuning.Default) *
            (1 + DeploymentLogistics.NetworkGain(force));
    }

    internal static double People(DefenseState force, DeploymentLogisticsPolicy policy) =>
        force.Deployment == null ? policy.DailyTransportCapacity : Capacity(force) / StandardLoad;

    internal static double FreightLimit(DefenseState force, MovementDay day, double paid) =>
        Math.Min(paid * StandardLoad, Capacity(force)) * DepotTransport.FreightShare(day, force.CountryId);

    private const int CarriedDays = 14;

    // Once a long voyage has actually left for an assigned landing, feed
    // the following supply line one day at a time. An offshore reserve
    // without an assigned beach continues drawing rations aboard ship.
    internal static int AdvanceDays(ArmyFormation group)
    {
        if (group.Mission?.Lift is not
            {
                Mode: "port", Returning: false, Remaining: > 0,
                LandingBattle: not null, Approach: null
            } lift ||
            lift.Loaded < group.Personnel + (lift.Freight == null ? lift.Cargo : 0)) return 0;
        return Math.Max(0, Math.Min(lift.VoyageDays - CarriedDays, lift.VoyageDays - lift.Remaining + 1));
    }

    // A landing party and the next wave can share a destination. Only the
    // disembarked fraction needs a return supply line. The remainder eats
    // aboard and builds up its carried stock, all from the same paid tonnage.
    internal static (double Aboard, int Days, double Carry) Voyage(IEnumerable<ArmyFormation> units, int people,
        BridgeTransport? bridge = null)
    {
        if (people <= 0) return default;
        double atSea = 0, days = 0, carried = 0;
        foreach (var group in units)
        {
            if (group.Mission?.Lift is not { VoyageDays: > 0 } lift) continue;
            if (lift.Arrived) days += group.Personnel * (double)(bridge?.SupplyRoute(group) ?? lift).VoyageDays;
            else
            {
                atSea += group.Personnel;
                if (!lift.Returning && lift.Loaded >= group.Personnel)
                    carried += group.Personnel * (double)(Math.Min(CarriedDays, lift.VoyageDays) + AdvanceDays(group));
            }
        }
        var fraction = Math.Clamp(atSea / people, 0, 1);
        return (fraction, (int)Math.Round(days / Math.Max(1, people - atSea)), carried / people);
    }

    internal static double ShoreDelivery(IEnumerable<ArmyFormation> troops, Func<string, bool>? metered = null)
    {
        double people = 0, undelivered = 0;
        foreach (var group in troops)
        {
            people += group.Personnel;
            if (group.Mission?.Lift is { Arrived: true, Landing: { } landing } &&
                metered?.Invoke(group.Mission.BattleId) != true)
                undelivered += group.Personnel * (1 - landing.Delivery);
        }
        return 1 - undelivered / Math.Max(1, people);
    }

    internal static FieldCargo Dispatch(MovementDay day, string country, IEnumerable<ArmyFormation> troops,
        (double Aboard, int Days, double Carry) voyage, FieldCargo incoming, ImmutableArray<FreightShipment>.Builder pending,
        FieldCargo advance = default)
    {
        if (incoming.Tons <= 0) return default;
        var immediate = incoming.Scale(voyage.Aboard);
        var dispatch = incoming.Scale(1 - voyage.Aboard);
        void Send(string? beach, int days, FieldCargo cargo, FreightLeg? leg = null)
        {
            if (cargo.Tons <= 0) return;
            if (days == 0 && beach == null) immediate = immediate.Plus(cargo);
            else
            {
                var due = day.Date.AddDays(Math.Min(days, DateOnly.MaxValue.DayNumber - day.Date.DayNumber));
                pending.Add(new(due, cargo) { Shore = beach, Sea = leg != null, Leg = leg });
            }
        }

        // Carve the follow-up shipment out of today's paid allocation.
        // Leave the troops their own daily ration before sending any surplus.
        if (advance.Tons > 0 && immediate.Tons > advance.Tons)
        {
            var outbound = troops.Where(g => g.Mission?.Lift is { Remaining: > CarriedDays } &&
                AdvanceDays(g) > 0).ToArray();
            var people = outbound.Sum(g => g.Personnel);
            if (people > 0)
            {
                var supplies = advance.Minimum(advance.ShortOf(immediate));
                immediate = supplies.ShortOf(immediate);
                foreach (var group in outbound)
                {
                    var mission = group.Mission!;
                    var lift = mission.Lift!;
                    Send(day.Beach(country, mission.BattleId), lift.VoyageDays,
                        supplies.Scale(group.Personnel / (double)people),
                        new(lift.Terminal, lift.ReceivingTerminal, day.Date,
                            lift.VoyageDays - (lift.Onward?.Length ?? 0), null));
                }
            }
        }
        if (dispatch.Tons <= 0) return immediate;

        // Separate mixed routes before charging the beach. A short air route
        // must neither bypass a sea queue nor be held up by it.
        string? Shore(ArmyFormation g) => g.Mission?.Lift is { Arrived: true, Mode: "port", LandingBattle: not null }
            ? day.Beach(country, g.Mission.BattleId) : null;
        var bridge = day.Bridges.GetValueOrDefault(country);
        OverseasLift? Route(ArmyFormation g) => bridge == null ? g.Mission?.Lift : bridge.SupplyRoute(g);
        FreightLeg? Leg(ArmyFormation g) => Route(g) is { Mode: "port", Arrived: true } lift ?
            new(lift.Terminal, lift.ReceivingTerminal, day.Date, Math.Max(0, lift.VoyageDays - (lift.Onward?.Length ?? 0)),
                lift.LandingBattle == null ? g.Mission!.BattleId : null) : null;
        if (!troops.Any(g => g.Mission?.Lift is { Arrived: true } lift && (lift.Mode == "port" ||
            bridge != null && (BridgeTransport.Bridge(g) || bridge.SupplyRoute(g) == null)))) Send(null, voyage.Days, dispatch);
        else
        {
            var arrived = troops.Where(g => g.Mission?.Lift is not { Arrived: false, VoyageDays: > 0 }).ToArray();
            var total = arrived.Sum(g => g.Personnel);
            if (total == 0) return incoming;
            foreach (var route in arrived.GroupBy(g => (Beach: Shore(g), Days: Route(g)?.VoyageDays ?? 0,
                Leg: Leg(g), Share: bridge?.Share(g) ?? 1)))
            {
                var shipment = dispatch.Scale(route.Sum(g => g.Personnel) / (double)total);
                Send(route.Key.Beach, route.Key.Days, bridge?.Allocate(shipment, route.Key.Share) ?? shipment, route.Key.Leg);
            }
        }
        return immediate;
    }

    internal static FieldCargo Receive(MovementDay day, string country, ImmutableArray<FreightShipment>.Builder pending,
        out double shoreTons, double ammunitionRoom = double.PositiveInfinity)
    {
        shoreTons = 0;
        var received = default(FieldCargo);
        if (pending.Count == 0) return received;
        if (double.IsPositiveInfinity(ammunitionRoom) && !pending.Any(p => p.Shore != null))
        {
            for (var i = pending.Count - 1; i >= 0; i--)
            {
                if (pending[i].Due > day.Date) continue;
                received = received.Plus(pending[i].Cargo);
                pending.RemoveAt(i);
            }
            return received;
        }
        // A faster convoy can overtake an earlier departure. Preserve FIFO
        // among equal due dates and the original date of partial deliveries.
        var queue = pending.OrderBy(p => p.Due).ToArray();
        pending.Clear();
        foreach (var batch in queue)
        {
            if (batch.Due > day.Date)
            {
                pending.Add(batch);
                continue;
            }
            var cargo = batch.Cargo;
            if (cargo.Rounds.Tons > 0)
                cargo = cargo.WithRounds(DepotFacilities.Fit(cargo.Rounds, ammunitionRoom - received.Ammunition));
            if (batch.Shore is { } shore && cargo.Tons > 0)
            {
                var landed = day.UnloadSupplies(country, shore, cargo.Tons);
                shoreTons += landed;
                if (landed < cargo.Tons) cargo = cargo.Scale(landed / cargo.Tons);
            }
            if (cargo.Tons < batch.Cargo.Tons) pending.Add(batch with { Cargo = cargo.ShortOf(batch.Cargo) });
            received = received.Plus(cargo);
        }
        return received;
    }

    internal static DeploymentSupply? Land(DeploymentSupply? supply, string origin, string destination, int people)
    {
        if (supply == null || origin == destination || people <= 0) return supply;
        var source = supply.At(origin);
        if (source is not { Warehouse: { } depot, Personnel: > 0 }) return supply;
        var target = supply.At(destination);
        var share = Math.Min(1, people / (double)source.Personnel);
        var carried = depot.Stock.Scale(share);
        var beach = target?.Warehouse ?? new(default, default, default, default, default, default, 1, 0);
        // Keep outstanding voyages bound to their original receiving site.
        var next = (target ?? new(destination, 0, 1, 0, null)) with
        {
            Warehouse = beach with
            {
                Stock = beach.Stock.Plus(carried),
                Aboard = beach.Aboard * (beach.Stock.Ammunition / Math.Max(1e-12, beach.Stock.Ammunition + carried.Ammunition))
            },
            Personnel = (target?.Personnel ?? 0) + people
        };
        var rows = supply.Regions.Replace(source, source with
        {
            Personnel = Math.Max(0, source.Personnel - people),
            Warehouse = depot with
            {
                Stock = carried.ShortOf(depot.Stock),
                Aboard = share >= 1 ? 0 : Math.Max(0, depot.Aboard - share) / (1 - share)
            }
        });
        return supply with { Regions = target == null ? rows.Add(next) : rows.Replace(target, next) };
    }

    // Keep opening stock separate from transfers. After regional transfers
    // are complete, reduce the request once to what the transport budget allows.
    private sealed class Depot(string region, FieldCargo stock, FieldCargo consumption, FieldCargo local,
        FieldCargo request, double repairs, bool open, bool lifted, (double Aboard, int Days, double Carry) voyage)
    {
        internal readonly string Region = region;
        internal readonly FieldCargo Stock = stock;
        internal readonly FieldCargo Consumption = consumption;
        internal readonly FieldCargo Local = local;
        internal readonly double Repairs = repairs;
        internal readonly bool Open = open;
        internal readonly bool Lifted = lifted;
        internal readonly (double Aboard, int Days, double Carry) Voyage = voyage;
        internal FieldCargo Request = request;
        internal FieldCargo Forwarded;
        internal FieldCargo Received;
    }

    internal static Dictionary<string, RegionalWarehouse> Supply(DefenseState force, Dictionary<string, int> demand,
        ILookup<string, ArmyFormation> loads, Dictionary<string, RegionalDeploymentSupply> prior, IEnumerable<FormationFront> fronts,
        MovementDay day, double paid, Func<string, double> efficiency, out double spent,
        ImmutableArray<DepotTransfer>.Builder? transfers = null, double? freightLimit = null)
    {
        var available = freightLimit ?? FreightLimit(force, day, paid);
        double dispatched = 0;
        var pattern = default(AmmunitionLoad);
        var unassigned = default(AmmunitionLoad);
        if (force.Sustainment is { } book)
        {
            var plan = CampaignCapacityModel.Requirements(day.Equipment(force.CountryId));
            pattern = AmmunitionLedger.Mix(book, plan);
            unassigned = AmmunitionLedger.National(book, plan).Minus(AmmunitionLedger.Reserved(force.DeploymentSupply));
        }
        var id = force.CountryId;
        var bridge = day.Bridges.GetValueOrDefault(id);
        var regions = new List<string>(demand.Keys);
        foreach (var row in prior.Values)
            if (!demand.ContainsKey(row.RegionId) && row.Warehouse is { } w &&
                (!w.OnRoute.IsEmpty || w.Stock.Tons > .01 && row.Depot > 0 || w.Stock.Rounds.Tons > 0) &&
                day.Domestic(id, row.RegionId))
                regions.Add(row.RegionId);
        regions.Sort(StringComparer.Ordinal);
        var depots = new List<Depot>(regions.Count);
        var budget = new Dictionary<string, double>(regions.Count, StringComparer.Ordinal);
        foreach (var region in regions)
        {
            var people = demand.GetValueOrDefault(region);
            var troops = loads[region];
            int mechanized = 0, travelling = 0;
            bool lifted = false, docked = false, wing = false;
            foreach (var unit in troops)
            {
                var lift = unit.Mission?.Lift;
                wing |= unit.Branch == MilitaryBranch.Air && unit.Personnel > 0;
                if (unit.Mobility == GroundMobility.Mechanized) mechanized = checked(mechanized + unit.Personnel);
                if (unit.Movement != null || lift is { Arrived: false }) travelling = checked(travelling + unit.Personnel);
                lifted |= lift != null;
                if (!docked && lift is { Mode: "port", Arrived: true } && day.Beach(id, unit.Mission!.BattleId) == null)
                    docked = true;
            }
            var heavy = mechanized / Math.Max(1d, people);
            var moving = travelling / Math.Max(1d, people);
            var front = fronts.FirstOrDefault(f => f.RegionId == region);
            var posture = front.Condition?.Posture;
            var tempo = front.Contact == 0 ? .08 : posture is "Prepared offensive" or "Push forward" or "Break out" ?
                1 : posture is "Entrench" or "Conserve" ? .32 : .45 + .3 * front.Effort;
            var consumption = CampaignModel.Consumption(people, heavy, tempo, moving);
            if (force.Sustainment != null && consumption.Ammunition > 0)
            {
                var mix = AmmunitionLedger.FieldMix(pattern, id, front.Condition?.Report?.Lots, wing);
                consumption = consumption.WithRounds(mix.Scale(consumption.Ammunition));
            }
            var previous = prior.GetValueOrDefault(region);
            var depot = previous?.Warehouse;
            var stock = depot?.Stock ?? default;
            var access = day.SupplyCapacity(region);
            var voyage = lifted ? Voyage(troops, people, bridge) : default;
            var closed = day.Blocked(region) || force.Sustainment != null && day.DepotCutOff(id, region) ||
                (people == 0 || front.Condition == null) && previous?.WithdrawUntil > day.Date ||
                front.Condition is { Isolation: > 0, Routes: 0 } && voyage.Days == 0;
            var home = !lifted && day.Domestic(id, region) && !day.Contested.Contains(region) && !day.Severed(id).Contains(region);
            var development = previous?.Depot ?? 0;
            var repairs = closed ? 0 : Math.Clamp((depot?.Repairs ?? 0) + .008 * development * access, 0, 1 - access);
            var port = docked ? 1 - StrikeOperations.Damage(force, region, day.Date).Port : 1;
            var flow = closed ? 0 : voyage.Aboard + (1 - voyage.Aboard) * (access + repairs) * day.Surface(region) * port;
            // Open beaches are metered on arrival, not against today's weather at departure.
            if (lifted) flow *= ShoreDelivery(troops, campaign => day.Beach(id, campaign) != null);
            var local = home ? new FieldCargo(.06 * consumption.Fuel, 0, .35 * consumption.Food, .08 * consumption.Parts)
                .Scale(flow * (force.Stores?.Availability ?? 1)) : default;
            var target = consumption.Scale(1.25 + .8 * development + voyage.Carry + voyage.Days * (1 - voyage.Aboard));
            // Do not immediately haul yesterday's evacuation back into danger.
            if (!lifted && force.Sustainment != null && day.EvacuatingDepot(id, region))
                target = target.WithRounds(consumption.Rounds);
            var pipeline = default(FieldCargo);
            foreach (var batch in depot?.OnRoute ?? []) pipeline = pipeline.Plus(batch.Cargo);
            var request = stock.Plus(local).Plus(pipeline).ShortOf(target);
            if (request.Rounds.Tons > 0 && force.DeploymentSupply is { } supply)
            {
                var inbound = supply.Incoming(region);
                var need = request.Rounds.Minus(inbound);
                // Cargo still aboard a landing force travels with the formation.
                // A damaged shore depot can be over capacity. Let it run down
                // without discarding stock or cancelling paid shipments.
                if (voyage.Aboard == 0 && previous?.Facility is { } facility)
                    need = DepotFacilities.Fit(need, facility.CapacityTons - stock.Ammunition - pipeline.Ammunition - inbound.Tons);
                request = request.WithRounds(need);
            }
            depots.Add(new(region, stock, consumption, local, request, repairs, !closed, lifted, voyage));
            budget[region] = Math.Min(request.Tons, available * flow * Math.Min(1, .6 * efficiency(region)));
        }
        // Move only yesterday's surplus through a friendly contiguous edge.
        // Neither newly received cargo nor incoming national deliveries can be relayed today.
        foreach (var destination in depots)
        {
            var region = destination.Region;
            if (budget[region] <= 0 || destination.Voyage.Aboard >= 1) continue;
            foreach (var donor in depots)
            {
                // Scaling to the last available tonne can overshoot by one ULP.
                // A negative shipment would invalidate the entire ammunition mix.
                var room = Math.Min(available, budget[region]);
                if (room <= 1e-10) break;
                if (donor.Region == region || !donor.Open || donor.Stock.Tons <= donor.Consumption.Tons ||
                    !day.Connects(id, donor.Region, region)) continue;
                var land = 1 - donor.Voyage.Aboard;
                if (land <= 0) continue;
                var surplus = donor.Consumption.Scale(land).Plus(donor.Forwarded).ShortOf(donor.Stock.Scale(land));
                var missing = destination.Received.ShortOf(destination.Request);
                var transfer = missing.Minimum(surplus);
                if (destination.Voyage.Aboard > 0 && transfer.Rounds.Tons > 0)
                {
                    // Carried reserves and follow-up voyages are supplied by
                    // the lift. Overland donors cover immediate shore needs only.
                    var needed = destination.Consumption.Rounds.Scale(1 - destination.Voyage.Aboard)
                        .Minus(destination.Stock.Rounds).Minus(force.DeploymentSupply?.Incoming(region) ?? default);
                    transfer = transfer.WithRounds(transfer.Rounds.Limit(needed));
                }
                if (transfer.Tons <= 0) continue;
                transfer = transfer.Scale(Math.Min(1, room / transfer.Tons));
                donor.Forwarded = donor.Forwarded.Plus(transfer);
                if (transfer.Rounds.Tons > 0 && transfers != null)
                {
                    var cargo = transfer.Rounds;
                    var age = prior[donor.Region].Facility?.AgeDays ?? 0;
                    transfers.Add(DepotTransport.Dispatch(day, id, donor.Region, region, cargo) with { AgeDays = age });
                    destination.Request = destination.Request.WithRounds(destination.Request.Rounds.Minus(cargo));
                    destination.Received = destination.Received.Plus(transfer.WithRounds(default));
                    dispatched += cargo.Tons;
                }
                else destination.Received = destination.Received.Plus(transfer);
                available = Math.Max(0, available - transfer.Tons);
                budget[region] = Math.Max(0, budget[region] - transfer.Tons);
            }
        }
        RegionalOperations.Ration(budget, available, force.Deployment?.Theatres.SelectMany(t => t.Commands ?? []) ?? []);
        bridge?.Limit(budget, demand, loads);
        var total = budget.Values.Sum();
        var ratio = total > 0 ? Math.Clamp(available / total, 0, 1) : 0;
        var requested = default(AmmunitionLoad);
        foreach (var depot in depots)
        {
            var missing = depot.Received.ShortOf(depot.Request);
            depot.Request = missing.Scale(Math.Clamp(budget[depot.Region] * ratio / Math.Max(1e-10, missing.Tons), 0, 1));
            requested = requested.Add(depot.Request.Rounds);
        }
        var ration = AmmunitionLedger.Shares(unassigned, requested);
        var result = new Dictionary<string, RegionalWarehouse>(depots.Count, StringComparer.Ordinal);
        // Draining hands each warehouse an immutable queue and leaves the
        // builder empty for the next depot, including on days with no freight.
        var pending = ImmutableArray.CreateBuilder<FreightShipment>(0);
        spent = dispatched / StandardLoad;
        foreach (var depot in depots)
        {
            var region = depot.Region;
            var fromDepot = depot.Received;
            var incoming = depot.Request;
            if (force.Sustainment != null) incoming = incoming.WithRounds(incoming.Rounds.Share(ration));
            spent += (incoming.Tons + fromDepot.Tons) / StandardLoad;
            if (prior.GetValueOrDefault(region)?.Warehouse is { OnRoute.IsEmpty: false } previous)
                pending.AddRange(previous.OnRoute);
            if (depot.Lifted)
            {
                var unshipped = bridge?.Unshipped ?? 0;
                incoming = Dispatch(day, id, loads[region], depot.Voyage, incoming, pending,
                    depot.Consumption.Scale(depot.Voyage.Aboard));
                if (bridge != null) spent -= (bridge.Unshipped - unshipped) / StandardLoad;
            }
            double shoreTons = 0;
            var facility = prior.GetValueOrDefault(region)?.Facility;
            if (depot.Open && pending.Count > 0)
            {
                var room = facility == null || depot.Voyage.Aboard > 0 ? double.PositiveInfinity :
                    facility.CapacityTons - depot.Stock.Ammunition + depot.Forwarded.Ammunition -
                    incoming.Ammunition - fromDepot.Ammunition - (force.DeploymentSupply?.Incoming(region).Tons ?? 0);
                incoming = incoming.Plus(Receive(day, id, pending, out shoreTons, room));
            }
            var served = CampaignModel.Consume(depot.Stock, incoming, depot.Local, depot.Consumption,
                depot.Forwarded, fromDepot, depot.Repairs, pending.DrainToImmutable(), shoreTons);
            if (depot.Voyage.Aboard > 0 && force.Sustainment != null)
                served = served with { Aboard = depot.Voyage.Aboard };
            result[region] = DepotFacilities.InspectIssue(served, facility);
        }
        return result;
    }
}
