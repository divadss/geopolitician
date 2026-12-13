using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

public sealed partial class WorldEngine
{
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
