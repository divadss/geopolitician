using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

public sealed partial class WorldEngine
{
    // Only new discretionary donations pause. Already dispatched aid and
    // binding pledges are handled separately and keep their original terms.
    internal static bool CanDonateFood(CountryState donor) =>
        donor.Institutions?.HasState == true && donor.Development?.Observation.Shortfall is not >= .10;

    // Keep the receiving stocks regional, but announce a split shipment only
    // once per donor and recipient. A change of administration can separate
    // the beneficiaries of a grant while it is under way.
    internal void ReceiveMaritimeAid(WorldState world, DateOnly date, int[] owners,
        List<(CargoOrder Order, double Quantity, double Value)> arrivals, FoodAidAllocation[] aid,
        ImmutableArray<WorldEvent>.Builder events)
    {
        foreach (var shipment in arrivals.GroupBy(a => (a.Order.Seller, Owner: owners[_regionIndex[a.Order.Region!]])))
        {
            var recipient = world.Countries[shipment.Key.Owner].Id;
            var region = shipment.First().Order.Region;
            var quantity = 0d;
            foreach (var (order, amount, value) in shipment)
            {
                if (order.Region != region) region = null;
                quantity += amount;
                var i = _regionIndex[order.Region!];
                var before = aid[i];
                aid[i] = before with
                {
                    Received = before.Received + amount,
                    ReceivedValueUsd = before.ReceivedValueUsd + value,
                    TransitChangeUsd = before.TransitChangeUsd - value
                };
            }
            events.Add(new($"{date:yyyyMMdd}/relief-unloaded/{shipment.Key.Seller}/{recipient}", "aid_delivered", date,
                recipient, region, "Food aid shipment unloaded",
                FormattableString.Invariant($"{shipment.Key.Seller} delivered {quantity:N2} food units by sea to {recipient}."),
                null, PartnerCountryId: shipment.Key.Seller));
        }
    }

    // Recipient-side observations define possible reach and throughput. The
    // sending store is selected in the simulation. A funder need not be the
    // country from which an in-kind shipment travelled.
    private FoodAidAllocation[]? RegionalRelief(WorldState world, DateOnly month, DateOnly date, int[][]? moved,
        FoodSettlement? settlement, FoodAidAllocation[]? existing, ImmutableArray<WorldEvent>.Builder events, Dictionary<int, double> loads)
    {
        if (month.Year != _scenario.Start.Year || settlement == null ||
            _scenario.FoodMarket is not { ReliefProgrammes.Length: > 0 } food) return existing;
        var owners = CommercialNetwork.AccountingOwners(_regionCountries, moved);
        var aid = existing;
        foreach (var programme in food.ReliefProgrammes)
        {
            var target = _countryIndex[programme.CountryId];
            var regions = moved?[target] ?? _countryRegions[target].RegionIndexes;
            var reach = programme.Reach * regions.Sum(i => settlement.Supplies[i]?.Demand ?? 0);
            var remaining = Math.Min(reach, programme.MonthlyUnits ?? reach) -
                regions.Sum(i => aid?[i].Received ?? 0);
            var sent = new Dictionary<string, double>();
            foreach (var index in programme.Routes)
            {
                if (remaining <= CapacityAllocator.QuantityTolerance) break;
                if (index >= settlement.Market.Flows.Length || food.Links[index].Shipping != null) continue;
                var route = settlement.Market.Flows[index];
                var to = _regionIndex[route.ToRegionId];
                var from = _regionIndex[route.FromRegionId];
                if (world.Regions[to].Accounts?.Food?.Nutrition?.AidBlocked == true || owners[to] != target || owners[from] == target ||
                    settlement.Supplies[to] is not { } need || settlement.Supplies[from] is not { } supply) continue;
                var gap = need.Demand - world.Regions[to].FoodStock - need.Harvest - need.Imports + need.Exports -
                    (aid?[to].Received ?? 0) + (aid?[to].Sent ?? 0);
                if (gap <= CapacityAllocator.QuantityTolerance) continue;
                var donor = world.Countries[owners[from]];
                if (!CanDonateFood(donor) ||
                    world.Security?.Disputes.Any(d => d.Opposes(donor.Id, programme.CountryId)) == true) continue;

                var surplus = world.Regions[from].FoodStock + supply.Harvest - supply.Exports -
                    (aid?[from].Sent ?? 0) - 3 * supply.Demand;
                var amount = Math.Min(Math.Min(remaining, gap), Math.Min(surplus, route.Capacity - route.Delivered));
                if (amount <= CapacityAllocator.QuantityTolerance) continue;
                if (ReferenceEquals(aid, existing))
                    aid = existing is null ? new FoodAidAllocation[world.Regions.Length] : [.. existing];
                loads[index] = loads.GetValueOrDefault(index) + amount;
                var value = amount * food.ReferencePriceUsd;
                aid![from] = aid[from] with { Sent = aid[from].Sent + amount, SentValueUsd = aid[from].SentValueUsd + value };
                aid[to] = aid[to] with { Received = aid[to].Received + amount, ReceivedValueUsd = aid[to].ReceivedValueUsd + value };
                sent[donor.Id] = sent.GetValueOrDefault(donor.Id) + amount;
                remaining -= amount;
            }
            foreach (var (source, units) in sent)
                events.Add(new(FormattableString.Invariant($"{date:yyyy-MM-dd}/regional-food/{source}/{programme.CountryId}"),
                    "aid_delivered", date, programme.CountryId, null, "Regional food assistance",
                    FormattableString.Invariant($"{source} released {units:N2} food units for {programme.CountryId}."),
                    null, PartnerCountryId: source));
        }
        return aid;
    }

    // After orders and reserve purchases clear, a grant can use only remaining
    // shipping space. Keep the paid flows and their comparison run unchanged.
    private FoodAidAllocation[]? MaritimeRelief(WorldState world, DateOnly month, DateOnly date, int[][]? moved,
        FoodSettlement? settlement, CivilTransportNetwork.TerminalMonth? terminals, FoodAidAllocation[]? existing,
        ImmutableArray<WorldEvent>.Builder events, Dictionary<int, double> loads)
    {
        if (settlement == null || terminals == null || _scenario.FoodMarket is not { MaritimeGrants.Length: > 0 } food)
            return existing;
        var aid = existing;
        var flows = settlement.Market.Flows;
        double[]? handled = null;
        foreach (var grant in food.MaritimeGrants)
        {
            if (month < grant.FirstMonth || month > grant.FinalMonth) continue;
            var (index, route) = flows.Index().FirstOrDefault(pair => pair.Item.FromRegionId == grant.FromRegionId &&
                pair.Item.ToRegionId == grant.ToRegionId);
            if (route is null || food.Links[index].Shipping is null) continue;
            var from = _regionIndex[grant.FromRegionId];
            var to = _regionIndex[grant.ToRegionId];
            var owners = CommercialNetwork.AccountingOwners(_regionCountries, moved);
            if (owners[from] != _regionCountries[from] || owners[to] != _regionCountries[to]) continue;
            var donor = world.Countries[owners[from]];
            var recipient = world.Countries[owners[to]];
            if (!CanDonateFood(donor) || recipient.Institutions?.HasState != true ||
                recipient.CivicAccess is not { Rationing: > .25 } || settlement.Supplies[from] is not { } supply) continue;

            // Three months of domestic need stay protected, as for land relief.
            // Neither incoming cargo nor gifts may fund an outgoing donation.
            var surplus = world.Regions[from].FoodStock + supply.Harvest - supply.Exports -
                (aid?[from].Sent ?? 0) - 3 * supply.Demand;
            var spare = route.Capacity - (handled?[index] ?? route.Delivered);
            var ceiling = Math.Min(grant.MonthlyUnits, Math.Min(spare, surplus));
            if (ceiling <= CapacityAllocator.QuantityTolerance) continue;
            var gaps = new List<(int Region, double Need)>();
            foreach (var id in grant.RecipientRegions)
            {
                var i = _regionIndex[id];
                if (world.Regions[i].Accounts?.Food?.Nutrition?.AidBlocked == true || owners[i] != owners[to] || settlement.Supplies[i] is not { } local) continue;
                var balance = world.Regions[i].FoodStock + local.Harvest + local.Imports - local.Exports +
                    (aid?[i].Received ?? 0) - (aid?[i].Sent ?? 0);
                if (local.Demand > balance) gaps.Add((i, local.Demand - balance));
            }
            var need = gaps.Sum(g => g.Need);
            if (need <= CapacityAllocator.QuantityTolerance) continue;
            handled ??= [.. flows.Select(f => f.Delivered)];
            var requests = new double[flows.Length];
            requests[index] = Math.Min(ceiling, need);
            var recipients = gaps.Select(g => (world.Regions[g.Region].Id, g.Need / need)).ToArray();
            var (amount, landed) = terminals.Relief(index, grant.ToRegionId, requests, handled, recipients);
            if (amount <= CapacityAllocator.QuantityTolerance) continue;
            handled[index] += amount;
            loads[index] = loads.GetValueOrDefault(index) + amount;
            if (ReferenceEquals(aid, existing))
                aid = existing is null ? new FoodAidAllocation[world.Regions.Length] : [.. existing];
            aid![from] = aid[from] with
            {
                Sent = aid[from].Sent + amount,
                SentValueUsd = aid[from].SentValueUsd + amount * food.ReferencePriceUsd
            };
            foreach (var (i, gap) in gaps)
            {
                var share = landed * gap / need;
                aid[i] = aid[i] with
                {
                    Received = aid[i].Received + share,
                    ReceivedValueUsd = aid[i].ReceivedValueUsd + share * food.ReferencePriceUsd,
                    TransitChangeUsd = aid[i].TransitChangeUsd + (amount - landed) * food.ReferencePriceUsd * gap / need
                };
            }
            if (landed <= CapacityAllocator.QuantityTolerance) continue;
            events.Add(new(FormattableString.Invariant($"{date:yyyy-MM-dd}/maritime-food/{donor.Id}/{recipient.Id}"),
                "aid_delivered", date, recipient.Id, grant.ToRegionId, "Emergency food aid",
                FormattableString.Invariant($"{donor.Id} delivered {landed:N2} food units by sea to {recipient.Id}."),
                null, PartnerCountryId: donor.Id));
        }
        return aid;
    }

    // A request is made on the last closed balance. Only unused corridors can
    // carry relief. Food already sold or pledged cannot be donated again.
    private FoodAidAllocation[]? CrisisRelief(WorldState world, DateOnly date, int[] owners,
        FoodSettlement? settlement, CivilTransportNetwork.TerminalMonth? terminals, FoodAidAllocation[]? aid,
        ImmutableArray<WorldEvent>.Builder events, Dictionary<int, double> loads)
    {
        if (!_scenario.GlobalCalibration || settlement == null || _scenario.FoodMarket is not { } market ||
            !world.Regions.Any(r => r.Accounts?.Food?.Nutrition?.AidRequested == true)) return aid;
        var flows = settlement.Market.Flows;
        double[]? handled = null;
        var announced = new HashSet<(int, int)>();
        foreach (var (i, route) in flows.Index())
        {
            if (route.Capacity <= route.Delivered) continue;
            var to = _regionIndex[route.ToRegionId];
            if (world.Regions[to].Accounts?.Food is not { Nutrition: { AidRequested: true } crisis } prior ||
                settlement.Supplies[to] is not { } need) continue;
            var from = _regionIndex[route.FromRegionId];
            if (owners[from] == owners[to] || settlement.Supplies[from] is not { } supply ||
                world.Regions[from].Accounts?.Food?.Nutrition is { Stage: >= 3 }) continue;
            var donor = world.Countries[owners[from]];
            var recipient = world.Countries[owners[to]];
            if (!CanDonateFood(donor) || world.Security?.Disputes.Any(d => d.Opposes(donor.Id, recipient.Id)) == true) continue;
            var surplus = world.Regions[from].FoodStock + supply.Harvest - supply.Exports -
                (aid?[from].Sent ?? 0) - 3 * supply.Demand;
            var gap = need.Demand - world.Regions[to].FoodStock - need.Harvest - need.Imports + need.Exports;
            // Even with a stocked market, donations can reach households priced out last month.
            var needAid = Math.Max(gap, Math.Min(prior.UnmetDemand, .3 * need.Demand)) - (aid?[to].Received ?? 0);
            var unused = route.Capacity - route.Delivered - loads.GetValueOrDefault(i);
            var amount = Math.Min(needAid, Math.Min(surplus, unused * ReliefReach(world.Regions[to], recipient, crisis)));
            if (amount <= CapacityAllocator.QuantityTolerance) continue;
            var landed = amount;
            if (route.Shipping != null)
            {
                if (terminals == null) continue;
                handled ??= [.. flows.Index().Select(p => p.Item.Delivered + loads.GetValueOrDefault(p.Index))];
                var order = new double[flows.Length];
                order[i] = amount;
                (amount, landed) = terminals.Relief(i, route.ToRegionId, order, handled);
                if (amount <= CapacityAllocator.QuantityTolerance) continue;
                handled[i] += amount;
            }
            aid ??= new FoodAidAllocation[world.Regions.Length];
            var value = amount * market.ReferencePriceUsd;
            aid[from] = aid[from] with { Sent = aid[from].Sent + amount, SentValueUsd = aid[from].SentValueUsd + value };
            aid[to] = aid[to] with
            {
                Received = aid[to].Received + landed,
                ReceivedValueUsd = aid[to].ReceivedValueUsd + landed * market.ReferencePriceUsd,
                TransitChangeUsd = aid[to].TransitChangeUsd + (amount - landed) * market.ReferencePriceUsd
            };
            if (landed <= CapacityAllocator.QuantityTolerance) continue;
            if (announced.Add((from, to)))
                events.Add(new($"{date:yyyyMMdd}/relief-corridor/{from}/{to}", "aid_delivered", date, recipient.Id,
                    route.ToRegionId, "Humanitarian corridor", "Food aid reached the affected region.",
                    null, PartnerCountryId: donor.Id));
        }
        return aid;
    }

    internal static double ReliefReach(RegionState region, CountryState government, NutritionState crisis)
    {
        var corruption = Math.Clamp((government.Politics?.Power?.Corruption ?? 0) / 100, 0, 1);
        var access = region.Transport is { } road ? .4 + .004 * road.MotorwayAccess + .002 * road.RailAccess : .75;
        var damage = Math.Clamp((region.Infrastructure?.Transport ?? 0) + (region.District?.Damage ?? 0), 0, 1);
        return crisis.AidBlocked ? 0 : Math.Clamp((.25 + .3 * (crisis.ReportedStage - 3)) *
            access * (1 - .55 * corruption) * (1 - .75 * damage) * (1 - .3 * crisis.Unrest), 0, 1);
    }

    // Land corridors share capacity with commercial shipments. The donation is
    // debited from the donor's actual store and never creates an import invoice.
    private FoodAidAllocation[]? EmergencyRelief(WorldState world, DateOnly date, int[][]? moved,
        FoodAidAllocation[]? aid, ref double[]? capacities, ImmutableArray<WorldEvent>.Builder events)
    {
        if (!_scenario.GlobalCalibration || _scenario.FoodMarket is not { } food) return aid;
        var owners = CommercialNetwork.AccountingOwners(_regionCountries, moved);
        var announced = new HashSet<(int, int)>();
        for (var i = 0; i < food.Links.Length; i++)
        {
            var route = food.Links[i];
            if (route.Shipping != null) continue;
            var to = _regionIndex[route.ToRegionId];
            var recipient = world.Countries[owners[to]];
            var controls = recipient.CivicAccess;
            var request = world.Regions[to].Accounts?.Food?.Nutrition;
            if (controls is not { Rationing: > .25 } && request?.AidRequested != true) continue;
            var from = _regionIndex[route.FromRegionId];
            var donor = world.Countries[owners[from]];
            if (donor.Id == recipient.Id || !CanDonateFood(donor) ||
                world.Regions[from].Accounts?.Food?.Nutrition is { Stage: >= 3 }) continue;
            var local = world.Regions[to];
            if (local.Accounts?.Food is not { Demand: > 0 } need ||
                world.Regions[from].Accounts?.Food is not { Demand: > 0 } provision) continue;
            var gap = 1.1 * need.Demand - local.FoodStock - (aid?[to].Received ?? 0);
            if (request?.AidRequested == true)
                gap = Math.Min(gap, need.UnmetDemand - (aid?[to].Received ?? 0));
            if (gap <= 0 || request?.AidRequested != true && recipient.Development?.Observation.Shortfall is not > .001 &&
                local.FoodStock >= .55 * need.Demand) continue;
            var surplus = world.Regions[from].FoodStock - 3 * provision.Demand - (aid?[from].Sent ?? 0);
            if (surplus <= 0) continue;
            var affinity = AccessModel.Affinity(_scenario, world, donor.Id, recipient.Id);
            var patron = _scenario.Countries[owners[to]].Access?.Patron == donor.Id;
            if (affinity < (request?.AidRequested == true ? -25 : patron ? 0 : 20) ||
                world.Security?.Disputes.Any(d => d.Opposes(donor.Id, recipient.Id)) == true) continue;
            var available = capacities?[i] ?? route.MonthlyCapacity;
            var reach = request is { AidRequested: true } ? ReliefReach(local, recipient, request) : patron ? .6 : .32;
            var amount = Math.Min(available * reach, Math.Min(gap, surplus));
            if (amount <= 1e-6) continue;
            var refused = need.Nutrition?.AidBlocked == true || !patron && request?.AidRequested != true &&
                controls is { Isolation: > .8, Censorship: > .8, Malnutrition: < .10 };
            if (!refused)
            {
                capacities ??= [.. food.Links.Select(l => l.MonthlyCapacity)];
                capacities[i] -= amount;
                aid ??= new FoodAidAllocation[world.Regions.Length];
                var value = amount * food.ReferencePriceUsd;
                aid[from] = aid[from] with { Sent = aid[from].Sent + amount, SentValueUsd = aid[from].SentValueUsd + value };
                aid[to] = aid[to] with { Received = aid[to].Received + amount, ReceivedValueUsd = aid[to].ReceivedValueUsd + value };
            }
            if (!announced.Add((owners[from], owners[to]))) continue;
            events.Add(new(FormattableString.Invariant($"{date:yyyy-MM-dd}/emergency-food/{donor.Id}/{recipient.Id}"),
                refused ? "aid_declined" : "aid_delivered", date, recipient.Id, route.ToRegionId,
                refused ? "Food aid declined" : request?.AidRequested == true ? "Humanitarian corridor" : "Emergency food aid",
                refused ? $"{recipient.Id} declined the offer from {donor.Id}." :
                    $"{donor.Id} released food stocks for {recipient.Id}.", null, PartnerCountryId: donor.Id));
        }
        return aid;
    }
}
