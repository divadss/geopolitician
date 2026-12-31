using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class NuclearDiplomacy
{
    internal SecurityState EvacuateStores(SecurityState state, ImmutableArray<DepotThreat> threats, DateOnly date,
        ImmutableArray<DepotReport>.Builder reports, MovementDay? day = null)
    {
        if (state.NuclearAffairs is not { } affairs || !scenario.GlobalCalibration) return state;
        foreach (var owner in Holders(affairs))
        {
            if (affairs.Countries.GetValueOrDefault(owner) is not
                { Doctrine: { Inventory: { Transfers.Length: > 0 } cargo } policy } position) continue;
            var updated = AdvanceTransfers(state, owner, cargo, date, reports, day);
            if (ReferenceEquals(cargo, updated)) continue;
            affairs = affairs with
            {
                Countries = affairs.Countries.SetItem(owner, position with { Doctrine = SetInventory(policy, updated) })
            };
        }
        foreach (var threat in threats)
        {
            if (threat.Surrendered) continue;
            if (affairs.Countries.GetValueOrDefault(threat.Owner) is not
                { Doctrine: { Inventory: { } inventory } policy } position || policy.Reserve == 0) continue;
            var stores = inventory.Stores;
            var origin = StoreIndex(stores, threat.RegionId);
            if (origin < 0 || stores[origin].Blocked) continue;
            var source = stores[origin];
            var total = source.Available + source.Sealed;
            // Civil authority can disappear before this day's military roster
            // changes. The custody review then accounts for all affected stock.
            if (total == 0 || Fragmented(day?.Country(threat.Owner)) ||
                CivilBreakdown(state, threat.Owner, source.RegionId, date)) continue;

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
                    Custody = null,
                    Destroyed = source.Destroyed + disabled
                });
                policy = policy with { SafetyReview = date };
                report = threat.Report(date, nuclear: true) with { Stage = "Overrun", Disabled = disabled, Blocked = blocked };
            }
            else
            {
                if (source.Available == 0 || threat.Readiness <= 0 || threat.WarheadDestinations.IsDefaultOrEmpty) continue;
                var trips = inventory.Transfers ?? [];
                if (trips.Any(t => t.Departed == date && t.Origin == source.RegionId)) continue;
                var target = -1;
                foreach (var region in threat.WarheadDestinations)
                {
                    var i = StoreIndex(stores, region);
                    if (i < 0 || i == origin || Space(inventory, stores[i], trips) <= 0 ||
                        CivilBreakdown(state, threat.Owner, region, date))
                        continue;
                    target = i;
                    break;
                }
                if (target < 0) continue;
                var receiver = stores[target];
                var share = day == null ? 1 : DepotTransport.FreightShare(day, threat.Owner);
                var limit = (int)Math.Ceiling(source.Available * .5 * threat.Readiness * (1 - threat.Pressure) * share);
                var moved = Math.Min(limit, Space(inventory, receiver, trips));
                if (moved <= 0) continue;
                stores = stores.SetItem(origin, source with { Available = source.Available - moved });
                report = threat.Report(date, nuclear: true) with
                { Stage = "Evacuation", Destination = receiver.RegionId, Moved = moved };
                var days = DepotTransport.Days(scenario, day, source.RegionId, receiver.RegionId);
                var transfer = new WarheadTransfer(report.EventId, date, source.RegionId, receiver.RegionId,
                    threat.Enemy, moved, date, days, days);
                inventory = inventory with { Transfers = trips.Add(transfer) };
            }
            var next = SetInventory(policy, inventory with { AsOf = date, Stores = stores });
            var minute = new NuclearMinute(report.EventId, date, threat.Owner, threat.Enemy, threat.DisputeId,
                threat.Overrun ? "Warhead store overrun" : "Warhead evacuation started",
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

    private static int StandardCapacity(int stores, int opening) => (int)Math.Ceiling(2d * opening / stores);

    // Reserve room while a load is travelling. Several departures may share
    // a destination, including when another load is diverted on the same day.
    private static int Space(WarheadInventory inventory, WarheadStore store, IEnumerable<WarheadTransfer> trips,
        string? ignore = null)
    {
        if (store.Blocked || store.Sealed > 0 && store.Custody?.Status != Checking) return 0;
        var space = Math.Max(store.ReceivingCapacity, StandardCapacity(inventory.Stores.Length, inventory.Opening))
            - store.Available - store.Sealed;
        foreach (var trip in trips)
        {
            if (trip.WithdrawalFrom == store.RegionId) return 0;
            if (trip.Destination == store.RegionId && trip.EventId != ignore) space -= trip.Count;
        }
        return space;
    }

    private WarheadInventory AdvanceTransfers(SecurityState state, string owner, WarheadInventory inventory, DateOnly date,
        ImmutableArray<DepotReport>.Builder reports, MovementDay? day)
    {
        var active = inventory.Transfers!.Value;
        if (!active.Any(t => t.Updated < date)) return inventory;
        var trips = active.ToBuilder();
        var stores = inventory.Stores;
        var authority = !Fragmented(day?.Country(owner)) &&
            state.Defense.FirstOrDefault(f => f.CountryId == owner)?.Governance?.CanAuthorize != false;
        for (var i = 0; i < trips.Count; i++)
        {
            var trip = trips[i];
            if (trip.Updated >= date) continue;
            var target = StoreIndex(stores, trip.Destination);
            if (!authority || target < 0 || !Open(stores[target]))
            {
                var alternative = authority ? stores.FirstOrDefault(s => s.RegionId != trip.Origin && Open(s)) : null;
                var origin = StoreIndex(stores, trip.Origin);
                if (alternative == null && authority && origin >= 0 && Open(stores[origin])) alternative = stores[origin];
                var destination = alternative?.RegionId;
                if (destination == null && authority && trip.WithdrawalFrom is { } excluded &&
                    _countries.TryGetValue(owner, out var home))
                    destination = PrepareReceiver(state, home, excluded, inventory, ref stores, trips, trip.Count,
                        date, scenario.Successions, day, out _, redirect: true);
                if (destination == null)
                {
                    trips[i] = trip with { Updated = date, Paused = true };
                    continue;
                }
                var days = DepotTransport.Days(scenario, day, trip.Destination, destination);
                trips[i] = trip with
                {
                    Updated = date,
                    Destination = destination,
                    DurationDays = days,
                    RemainingDays = days,
                    Diverted = true,
                    Returning = destination == trip.Origin,
                    Paused = false
                };
                Report("Diverted", destination);
                continue;
            }
            if (trip.RemainingDays > 1)
            {
                trips[i] = trip with { Updated = date, RemainingDays = trip.RemainingDays - 1, Paused = false };
                continue;
            }
            var receiving = stores[target];
            stores = stores.SetItem(target, receiving with
            {
                Sealed = receiving.Sealed + trip.Count,
                SecuredOn = date,
                Custody = new(null, date, date, Checking)
            });
            trips.RemoveAt(i--);
            Report(trip.Returning || trip.Supervised ? "Returned" : "Delivered", receiving.RegionId);

            // A planned national transfer can continue after the old
            // frontier closes. Its receiver must still be domestic and open.
            bool Open(WarheadStore store) => Space(inventory, store, trips, trip.EventId) >= trip.Count &&
                (trip.WithdrawalFrom == null
                    ? Reachable(state, owner, trip.Origin, store.RegionId, date, day)
                    : !CivilBreakdown(state, owner, store.RegionId, date) &&
                        DepotTransport.Open(scenario, state, day, owner, store.RegionId, date));

            void Report(string stage, string destination)
            {
                var key = FormattableString.Invariant($"{trip.EventId}/{date:yyyyMMdd}/{stage}");
                reports.Add(new DepotReport(key, date, owner, trip.Origin, trip.Enemy, destination, trip.Count)
                { Stage = stage });
            }
        }
        return inventory with { Stores = stores, AsOf = date, Transfers = trips.Count == 0 ? null : trips.ToImmutable() };
    }

    private bool Reachable(SecurityState state, string owner, string origin, string region, DateOnly date, MovementDay? day) =>
        !CivilBreakdown(state, owner, region, date) &&
        (day == null || scenario.Security?.FormationNetwork == null || origin == region
            ? DepotTransport.Open(scenario, state, day, owner, region, date)
            : DepotTransport.Connected(scenario, state, day, owner, origin, region, date));

    private static int StoreIndex(ImmutableArray<WarheadStore> stores, string region)
    {
        for (var i = 0; i < stores.Length; i++)
            if (stores[i].RegionId == region) return i;
        return -1;
    }
}
