using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

public sealed partial class WorldEngine
{
    // Recipient-side observations define possible reach and throughput. The
    // sending store is selected in the simulation. A funder need not be the
    // country from which an in-kind shipment travelled.
    private FoodAidAllocation[]? RegionalRelief(WorldState world, DateOnly month, DateOnly date, int[][]? moved,
        FoodSettlement? settlement, FoodAidAllocation[]? existing, ImmutableArray<WorldEvent>.Builder events)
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
                if (owners[to] != target || owners[from] == target ||
                    settlement.Supplies[to] is not { } need || settlement.Supplies[from] is not { } supply) continue;
                var gap = need.Demand - world.Regions[to].FoodStock - need.Harvest - need.Imports + need.Exports -
                    (aid?[to].Received ?? 0) + (aid?[to].Sent ?? 0);
                if (gap <= CapacityAllocator.QuantityTolerance) continue;
                var donor = world.Countries[owners[from]];
                if (donor.Institutions?.HasState != true || world.Security?.Disputes.Any(d => d.PeaceOn == null &&
                    d.WarSince != null && (d.SideA == donor.Id && d.SideB == programme.CountryId ||
                    d.SideB == donor.Id && d.SideA == programme.CountryId)) == true) continue;

                var surplus = world.Regions[from].FoodStock + supply.Harvest - supply.Exports -
                    (aid?[from].Sent ?? 0) - 3 * supply.Demand;
                var amount = Math.Min(Math.Min(remaining, gap), Math.Min(surplus, route.Capacity - route.Delivered));
                if (amount <= CapacityAllocator.QuantityTolerance) continue;
                if (ReferenceEquals(aid, existing))
                    aid = existing is null ? new FoodAidAllocation[world.Regions.Length] : [.. existing];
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
        ImmutableArray<WorldEvent>.Builder events)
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
            if (donor.Institutions?.HasState != true || recipient.Institutions?.HasState != true ||
                recipient.Access is not { Rationing: > .25 } || settlement.Supplies[from] is not { } supply) continue;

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
                if (owners[i] != owners[to] || settlement.Supplies[i] is not { } local) continue;
                var balance = world.Regions[i].FoodStock + local.Harvest + local.Imports - local.Exports +
                    (aid?[i].Received ?? 0) - (aid?[i].Sent ?? 0);
                if (local.Demand > balance) gaps.Add((i, local.Demand - balance));
            }
            var need = gaps.Sum(g => g.Need);
            if (need <= CapacityAllocator.QuantityTolerance) continue;
            handled ??= [.. flows.Select(f => f.Delivered)];
            var requests = new double[flows.Length];
            requests[index] = Math.Min(ceiling, need);
            var amount = terminals.Settle(TerminalTraffic.Food, requests, priorFood: handled)[index];
            if (amount <= CapacityAllocator.QuantityTolerance) continue;
            handled[index] += amount;
            if (ReferenceEquals(aid, existing))
                aid = existing is null ? new FoodAidAllocation[world.Regions.Length] : [.. existing];
            aid![from] = aid[from] with
            {
                Sent = aid[from].Sent + amount,
                SentValueUsd = aid[from].SentValueUsd + amount * food.ReferencePriceUsd
            };
            foreach (var (i, gap) in gaps)
            {
                var share = amount * gap / need;
                aid[i] = aid[i] with
                {
                    Received = aid[i].Received + share,
                    ReceivedValueUsd = aid[i].ReceivedValueUsd + share * food.ReferencePriceUsd
                };
            }
            events.Add(new(FormattableString.Invariant($"{date:yyyy-MM-dd}/maritime-food/{donor.Id}/{recipient.Id}"),
                "aid_delivered", date, recipient.Id, grant.ToRegionId, "Emergency food aid",
                FormattableString.Invariant($"{donor.Id} delivered {amount:N2} food units by sea to {recipient.Id}."),
                null, PartnerCountryId: donor.Id));
        }
        return aid;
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
            if (recipient.Access is not { Rationing: > .25 } controls) continue;
            var from = _regionIndex[route.FromRegionId];
            var donor = world.Countries[owners[from]];
            if (donor.Id == recipient.Id || donor.Institutions?.HasState != true) continue;
            var local = world.Regions[to];
            if (local.Accounts?.Food is not { Demand: > 0 } need ||
                world.Regions[from].Accounts?.Food is not { Demand: > 0 } provision) continue;
            var gap = 1.1 * need.Demand - local.FoodStock - (aid?[to].Received ?? 0);
            if (gap <= 0 || recipient.Development?.Observation.Shortfall is not > .001 &&
                local.FoodStock >= .55 * need.Demand) continue;
            var surplus = world.Regions[from].FoodStock - 3 * provision.Demand - (aid?[from].Sent ?? 0);
            if (surplus <= 0) continue;
            var affinity = AccessModel.Affinity(_scenario, world, donor.Id, recipient.Id);
            var patron = _scenario.Countries[owners[to]].Access?.Patron == donor.Id;
            if (affinity < (patron ? 0 : 20) || world.Security?.Disputes.Any(d => d.PeaceOn == null &&
                d.WarSince != null && (d.SideA == donor.Id && d.SideB == recipient.Id ||
                d.SideB == donor.Id && d.SideA == recipient.Id)) == true) continue;
            var available = capacities?[i] ?? route.MonthlyCapacity;
            var amount = Math.Min(available * (patron ? .6 : .32), Math.Min(gap, surplus));
            if (amount <= 1e-6) continue;
            var refused = !patron && controls.Isolation > .8 && controls.Censorship > .8 && controls.Malnutrition < .10;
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
                refused ? "Food aid declined" : "Emergency food aid",
                refused ? $"{recipient.Id} declined the offer from {donor.Id}." :
                    $"{donor.Id} released food stocks for {recipient.Id}.", null, PartnerCountryId: donor.Id));
        }
        return aid;
    }
}
