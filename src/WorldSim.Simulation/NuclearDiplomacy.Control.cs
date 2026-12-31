using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class NuclearDiplomacy
{
    private const string Uncertain = "Custody uncertain";
    private const string Disputed = "Custody disputed";
    private const string Talks = "Return talks";
    private const string Supervised = "International supervision";
    private const string Checking = "Safety review";

    private static bool Fragmented(CountryState? government) => government?.Institutions is
    { HasState: false } or { Government.Authority: RegimeState.Collapse };

    private static bool CivilBreakdown(SecurityState state, string owner, string region, DateOnly date)
    {
        foreach (var conflict in state.CivilConflicts ?? [])
        {
            if (conflict.CountryId != owner || conflict.AsOf > date || conflict.ResolvedOn <= date) continue;
            foreach (var local in conflict.Regions)
                if (local.RegionId == region && local.Government < 50) return true;
        }
        return false;
    }

    // Territorial control, domestic authority and custody are separate. A
    // controller can negotiate a return but cannot draw on the owner's ledger.
    internal SecurityState ReviewWarheadControl(SecurityState state, IReadOnlyDictionary<string, CountryState> governments,
        DateOnly date, ImmutableArray<WorldEvent>.Builder events, MovementDay? day = null, bool changeOnly = false)
    {
        if (state.NuclearAffairs is not { } affairs || !scenario.GlobalCalibration) return state;
        foreach (var owner in Holders(affairs))
        {
            if (affairs.Countries.GetValueOrDefault(owner) is not
                { Doctrine: { Inventory: { } inventory } policy } position || policy.Reserve == 0) continue;
            var collapse = Fragmented(governments.GetValueOrDefault(owner));
            if (policy.Sealed == 0 && !collapse && state.CivilConflicts is not { Length: > 0 }) continue;
            var stores = inventory.Stores;
            var trips = inventory.Transfers ?? [];
            var shock = false;
            for (var i = 0; i < stores.Length; i++)
            {
                var store = stores[i];
                var total = store.Available + store.Sealed;
                if (total == 0) continue;
                var civil = CivilBreakdown(state, owner, store.RegionId, date);
                var prior = store.Custody;
                if (!collapse && !civil && !store.Blocked && prior is null or { Status: Checking }) continue;
                var authority = StoreController(state, owner, store.RegionId, date, scenario.Successions);
                var partner = authority == owner ? null : authority;
                var lost = authority != owner || collapse || civil;
                var same = prior != null && prior.Controller == partner && prior.Status != Checking;
                var age = same ? date.DayNumber - prior!.ReviewedOn.DayNumber : 0;
                var reason = civil ? "Civil war" : collapse ? "Collapse of state authority" :
                    lost ? "Loss of territorial control" : "Regional control restored";
                string status;
                if (!lost) status = Checking;
                else if (civil || authority == null || partner != null && Fragmented(governments.GetValueOrDefault(partner)))
                    status = Uncertain;
                else if (collapse)
                {
                    // Supervision preserves the count during a prolonged loss
                    // of government. It never restores military access.
                    status = same && (prior!.Status == Supervised || !changeOnly && age >= 14 &&
                        affairs.Countries.Values.Any(p => p.CountryId != owner && p.Treaties.Any(Binding)))
                        ? Supervised : Uncertain;
                }
                // Political settlement can change local control after the
                // day's movements. Never dispatch a second load at month-end.
                else if (changeOnly) continue;
                else if (partner == null || !CanTalk(owner, partner)) status = Disputed;
                else if (same && prior!.Status == Supervised)
                {
                    if (age < 7 || trips.Any(t => t.Origin == store.RegionId && t.Supervised)) continue;
                    var target = stores.FirstOrDefault(s => s.RegionId != store.RegionId &&
                        Space(inventory, s, trips) > 0 && Reachable(state, owner, store.RegionId, s.RegionId, date, day));
                    if (target == null) continue;
                    var count = Math.Min(store.Sealed, Space(inventory, target, trips));
                    var duration = DepotTransport.Days(scenario, day, store.RegionId, target.RegionId);
                    var key = Publish("Warheads under supervised return", "Agreed return of warheads", 0);
                    trips = trips.Add(new(key, date, store.RegionId, target.RegionId, partner, count, date,
                        duration, duration, Supervised: true));
                    stores = stores.SetItem(i, store with
                    {
                        Sealed = store.Sealed - count,
                        Blocked = count < store.Sealed,
                        SecuredOn = count == store.Sealed ? null : store.SecuredOn,
                        Custody = count == store.Sealed ? null : prior
                    });
                    continue;
                }
                else if (same && prior!.Status == Talks) status = age >= 14 ? Supervised : Talks;
                else status = age >= 7 ? Talks : Disputed;

                if (prior != null && prior.Status == status && prior.Controller == partner) continue;
                if (lost && !same)
                {
                    shock = true;
                    if (partner != null && affairs.Countries.TryGetValue(partner, out var other))
                        affairs = affairs with { Countries = affairs.Countries.SetItem(partner, Pressure(other, .12)) };
                }
                stores = stores.SetItem(i, store with
                {
                    Available = 0,
                    Sealed = total,
                    Blocked = lost,
                    SecuredOn = lost ? store.SecuredOn ?? date : date,
                    Custody = new(partner, same ? prior!.Since : date, date, status)
                });
                var notice = Publish(status, reason, store.Available);
                if (lost && !same && partner != null &&
                    state.Occupations?.FirstOrDefault(o => o.RegionId == store.RegionId &&
                        o.Controller == partner && o.Since <= date) is { } claim &&
                    state.Disputes.Any(w => w.Id == claim.DisputeId && w.Opposes(owner, partner, date)) &&
                    !affairs.Crises.Any(c => c.DisputeId == claim.DisputeId && c.ResolvedOn == null))
                    affairs = affairs with
                    {
                        Crises = affairs.Crises.RemoveAll(c => c.DisputeId == claim.DisputeId)
                            .Add(new(claim.DisputeId, notice, date, Disputed))
                    };

                string Publish(string title, string detail, int sealedNow)
                {
                    var key = FormattableString.Invariant($"{date:yyyyMMdd}/nuclear_custody/{owner}/{store.RegionId}/review");
                    if (changeOnly) key += "/government";
                    events.Add(new(key, "nuclear_custody", date, owner, store.RegionId, title, detail, null,
                        PartnerCountryId: partner));
                    var minute = new NuclearMinute(key, date, owner, partner, null, title, detail)
                    { RegionId = store.RegionId, Sealed = sealedNow };
                    affairs = affairs with { Minutes = Record(affairs.Minutes, minute) };
                    return key;
                }
            }
            if (stores == inventory.Stores) continue;
            if (shock)
            {
                position = Pressure(position, .4);
                policy = policy with { Memory = Math.Min(1, policy.Memory + .15) };
            }
            var next = SetInventory(policy with { SafetyReview = date }, inventory with
            { Stores = stores, AsOf = date, Transfers = trips.IsEmpty ? null : trips });
            affairs = affairs with { Countries = affairs.Countries.SetItem(owner, position with { Doctrine = next }) };
        }
        return ReferenceEquals(state.NuclearAffairs, affairs) ? state : state with { NuclearAffairs = affairs };

        static NuclearPosition Pressure(NuclearPosition position, double cost) => position with
        {
            CustodyPressure = Math.Min(1, position.CustodyPressure + cost),
            Concern = Math.Min(100, position.Concern + 30 * cost)
        };

        bool CanTalk(string a, string b)
        {
            if (!governments.TryGetValue(a, out var first) || !governments.TryGetValue(b, out var second) ||
                first.Assembly?.Caretaker == true || second.Assembly?.Caretaker == true) return false;
            foreach (var dispute in state.Disputes)
                if (dispute.WarSince <= date && dispute.PeaceOn == null && dispute.Opposes(a, b, date) &&
                    !Paused(state, dispute, date)) return false;
            return true;
        }
    }
}
