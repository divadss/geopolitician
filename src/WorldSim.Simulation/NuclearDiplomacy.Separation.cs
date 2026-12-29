using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class NuclearDiplomacy
{
    internal static bool NeedsWithdrawal(SecurityState? state, string owner, string region, DateOnly on)
    {
        if (state?.NuclearAffairs?.Countries.GetValueOrDefault(owner)?.Doctrine is not
            { Reserve: > 0, Inventory: { } stock } || stock.AsOf > on) return false;
        var index = StoreIndex(stock.Stores, region);
        if (index < 0) return false;
        var store = stock.Stores[index];
        if (store.Available + store.Sealed > 0) return true;
        foreach (var trip in stock.Transfers ?? [])
            if (trip.Destination == region) return true;
        return false;
    }

    // Only the predecessor's ledger changes. The successor never receives
    // usable stock, even if a local unit switches sides on proclamation day.
    internal SecurityState WithdrawRegion(SecurityState state, string owner, string region, DateOnly date,
        ImmutableArray<Independence> departures, ImmutableArray<WorldEvent>.Builder events,
        out WarheadWithdrawal? withdrawal)
    {
        withdrawal = null;
        if (!NeedsWithdrawal(state, owner, region, date) || !_countries.TryGetValue(owner, out var home)) return state;
        var affairs = state.NuclearAffairs!;
        var position = affairs.Countries[owner];
        var policy = position.Doctrine!;
        var inventory = policy.Inventory!;
        var stores = inventory.Stores;
        var index = StoreIndex(stores, region);
        var source = stores[index];
        // An occupation is not a handover. Never remove stock from foreign
        // custody by decree. The ordinary custody review owns that case.
        var controlled = !source.Blocked && !CivilBreakdown(state, owner, region, date) &&
            StoreController(state, owner, region, date, scenario.Successions) == owner;
        var moved = controlled ? source.Available + source.Sealed : 0;
        var trips = inventory.Transfers ?? [];
        var diverted = 0;
        foreach (var t in trips)
            if (t.Destination == region) diverted += t.Count;
        if (moved + diverted == 0) return state;

        var destination = PrepareReceiver(state, home, region, inventory, ref stores, trips, moved + diverted,
            date, departures, null, out var paused);
        if (destination == null) return state;

        var reports = ImmutableArray.CreateBuilder<DepotReport>();
        var key = FormattableString.Invariant($"{date:yyyyMMdd}/withdrawal/{owner}/{region}");
        for (var i = 0; i < trips.Length; i++)
        {
            var trip = trips[i];
            if (trip.Destination != region) continue;
            var duration = DepotTransport.Days(scenario, null, trip.Destination, destination);
            trips = trips.SetItem(i, trip with
            {
                Destination = destination,
                Updated = date,
                DurationDays = duration,
                RemainingDays = duration,
                Diverted = true,
                Returning = destination == trip.Origin,
                Paused = paused,
                WithdrawalFrom = region
            });
            reports.Add(new(key + "/divert/" + trip.EventId, date, owner, trip.Origin, trip.Enemy,
                destination, trip.Count)
            { Stage = "Diverted" });
        }
        if (moved > 0)
        {
            // Keep the origin row for recorded losses and transit references.
            stores = stores.SetItem(index, source with { Available = 0, Sealed = 0, SecuredOn = null, Custody = null });
            var days = DepotTransport.Days(scenario, null, region, destination);
            trips = trips.Add(new WarheadTransfer(key, date, region, destination, "", moved, date, days, days,
                Paused: paused)
            { WithdrawalFrom = region });
            reports.Add(new(key, date, owner, region, "", destination, moved) { Stage = "Evacuation" });
        }
        var updated = SetInventory(policy, inventory with { Stores = stores, Transfers = trips, AsOf = date });
        var minute = new NuclearMinute(reports[0].EventId, date, owner, null, null,
            "Warheads withdrawn before independence", "Transfer of sovereignty")
        { RegionId = region };
        affairs = affairs with
        {
            Countries = affairs.Countries.SetItem(owner, position with { Doctrine = updated }),
            Minutes = Record(affairs.Minutes, minute)
        };
        withdrawal = new(date, moved, diverted);
        return DepotSecurity.Record(state with { NuclearAffairs = affairs }, date, reports, events);
    }

    // Only the initial departure can designate a temporarily closed receiver.
    // Once in transit, keep the current destination until another one opens.
    private string? PrepareReceiver(SecurityState state, CountryDefinition home, string region, WarheadInventory inventory,
        ref ImmutableArray<WarheadStore> stores, IEnumerable<WarheadTransfer> trips, int required, DateOnly date,
        ImmutableArray<Independence> departures, MovementDay? day, out bool paused, bool redirect = false)
    {
        paused = false;
        string? destination = null;
        var best = int.MaxValue;
        var shortest = int.MaxValue;
        foreach (var area in home.Regions)
        {
            if (area.Id == region || departures.Any(d => d.Parent == home.Id && d.Since <= date && d.Regions.Contains(area.Id)))
                continue;
            var at = StoreIndex(stores, area.Id);
            var usable = at >= 0 && !stores[at].Blocked && (stores[at].Sealed == 0 || stores[at].Custody?.Status == Checking);
            var closed = !DepotTransport.Open(scenario, state, day, home.Id, area.Id, date) ||
                CivilBreakdown(state, home.Id, area.Id, date) || at >= 0 && !usable;
            if (closed && redirect) continue;
            // Expand an existing depot before opening a provisional one.
            var rank = usable ? Space(inventory, stores[at], trips) >= required ? 0 : 1 : area.Population > 0 ? 2 : 3;
            if (closed) rank += 4;
            if (rank > best) continue;
            var days = DepotTransport.Days(scenario, day, region, area.Id);
            if (rank == best && (days > shortest || days == shortest && string.CompareOrdinal(area.Id, destination) >= 0))
                continue;
            destination = area.Id;
            paused = closed;
            best = rank;
            shortest = days;
        }
        if (destination == null) return null;
        var target = StoreIndex(stores, destination);
        if (target < 0)
        {
            // Increasing the number of stores must not shrink any other
            // receiver's reserved space while a prior delivery is on its way.
            var original = StandardCapacity(stores.Length, inventory.Opening);
            var expanded = stores.ToBuilder();
            for (var i = 0; i < stores.Length; i++)
                if (stores[i].ReceivingCapacity < original)
                    expanded[i] = stores[i] with { ReceivingCapacity = original };
            target = stores.Length;
            expanded.Add(new(destination, 0));
            stores = expanded.ToImmutable();
        }
        var receiver = stores[target];
        var capacity = receiver.Available + receiver.Sealed + required;
        foreach (var trip in trips)
            if (trip.Destination == destination) capacity += trip.Count;
        if (capacity > Math.Max(receiver.ReceivingCapacity, StandardCapacity(stores.Length, inventory.Opening)))
            stores = stores.SetItem(target, receiver with { ReceivingCapacity = capacity });
        return destination;
    }
}
