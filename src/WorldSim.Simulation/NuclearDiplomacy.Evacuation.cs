using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class NuclearDiplomacy
{
    internal SecurityState EvacuateStores(SecurityState state, ImmutableArray<DepotThreat> threats, DateOnly date,
        ImmutableArray<DepotReport>.Builder reports)
    {
        if (state.NuclearAffairs is not { } affairs || !scenario.GlobalCalibration) return state;
        foreach (var threat in threats)
        {
            if (affairs.Countries.GetValueOrDefault(threat.Owner) is not
                { Doctrine: { Inventory: { } inventory } policy } position || policy.Reserve == 0) continue;
            var stores = inventory.Stores;
            var origin = StoreIndex(stores, threat.RegionId);
            if (origin < 0 || stores[origin].Blocked) continue;
            var source = stores[origin];
            var total = source.Available + source.Sealed;
            if (total == 0) continue;

            DepotReport report;
            if (threat.Overrun)
            {
                // Emergency write-offs affect the inventory alone. Preserve the last
                // air raid record, and seal the balance under its original owner.
                var share = total * threat.Readiness;
                var disabled = (int)share;
                if (share - disabled > Roll(threat.RegionId, "emergency write-off", date)) disabled++;
                var blocked = total - disabled;
                stores = stores.SetItem(origin, source with
                {
                    Available = 0,
                    Sealed = blocked,
                    Blocked = blocked > 0,
                    SecuredOn = blocked > 0 ? date : null,
                    Destroyed = source.Destroyed + disabled
                });
                policy = policy with { SafetyReview = date };
                report = threat.Report(date, nuclear: true) with { Disabled = disabled, Blocked = blocked };
            }
            else
            {
                if (source.Available == 0 || threat.Readiness <= 0 || threat.WarheadDestinations.IsDefaultOrEmpty) continue;
                // Game capacity is twice the original mean load. Re-read the current
                // balance so several withdrawals cannot overfill one receiving store.
                var capacity = (int)Math.Ceiling(2d * inventory.Opening / stores.Length);
                var target = -1;
                foreach (var region in threat.WarheadDestinations)
                {
                    var i = StoreIndex(stores, region);
                    if (i < 0 || i == origin || stores[i].Blocked || stores[i].Sealed > 0 || stores[i].Available >= capacity)
                        continue;
                    target = i;
                    break;
                }
                if (target < 0) continue;
                var receiver = stores[target];
                var limit = (int)Math.Ceiling(source.Available * .5 * threat.Readiness * (1 - threat.Pressure));
                var moved = Math.Min(limit, capacity - receiver.Available);
                if (moved <= 0) continue;
                stores = stores.SetItem(origin, source with { Available = source.Available - moved })
                    .SetItem(target, receiver with { Available = receiver.Available + moved });
                report = threat.Report(date, nuclear: true) with { Destination = receiver.RegionId, Moved = moved };
            }
            var next = SetInventory(policy, inventory with { AsOf = date, Stores = stores });
            var minute = new NuclearMinute(report.EventId, date, threat.Owner, threat.Enemy, threat.DisputeId,
                threat.Overrun ? "Warhead store overrun" : "Warheads moved to safety",
                threat.Overrun ? "Loss of territorial control" : "Front line")
            { RegionId = threat.RegionId, Destroyed = report.Disabled, Sealed = report.Blocked };
            affairs = affairs with
            {
                Countries = affairs.Countries.SetItem(threat.Owner, position with { Doctrine = next }),
                Minutes = Record(affairs.Minutes, minute)
            };
            reports.Add(report);
        }
        return ReferenceEquals(state.NuclearAffairs, affairs) ? state : state with { NuclearAffairs = affairs };
    }

    private static int StoreIndex(ImmutableArray<WarheadStore> stores, string region)
    {
        for (var i = 0; i < stores.Length; i++)
            if (stores[i].RegionId == region) return i;
        return -1;
    }
}
