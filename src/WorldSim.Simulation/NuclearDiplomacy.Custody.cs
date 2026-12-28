using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class NuclearDiplomacy
{
    // Foreign control suspends access immediately. There is no acquisition by the
    // occupier. The local safety review starts once the owner regains control.
    internal SecurityState SecureStores(SecurityState state, DateOnly date, ImmutableArray<WorldEvent>.Builder? events,
        ImmutableArray<Independence> transfers = default)
    {
        if (state.NuclearAffairs is not { } affairs || !scenario.GlobalCalibration) return state;
        var occupations = state.Occupations ?? [];
        var administration = state.Administration ?? [];
        var contested = state.ContestedControl ?? [];
        if (transfers.IsDefault) transfers = scenario.Successions;
        var checkControl = !occupations.IsEmpty || !administration.IsEmpty || !contested.IsEmpty || !transfers.IsEmpty;
        foreach (var id in _participants)
        {
            if (affairs.Countries.GetValueOrDefault(id) is not { Doctrine: { Inventory: { } inventory } policy } position ||
                policy.Reserve == 0 || !checkControl && policy.Sealed == 0) continue;
            ImmutableArray<WarheadStore>.Builder? stores = null;
            for (var i = 0; i < inventory.Stores.Length; i++)
            {
                var store = inventory.Stores[i];
                if (store.Available + store.Sealed == 0) continue;
                var blocked = false;
                foreach (var claim in occupations)
                    if (claim.RegionId == store.RegionId && claim.Controller != id && claim.Since <= date &&
                        !(claim.WithdrawalOn <= date))
                    {
                        blocked = true;
                        break;
                    }
                if (!blocked)
                    foreach (var dispute in contested)
                        if (dispute.RegionId == store.RegionId && dispute.Since <= date)
                        {
                            blocked = true;
                            break;
                        }
                var administered = false;
                if (!blocked)
                    foreach (var area in administration)
                        if (area.RegionId == store.RegionId && area.EffectiveOn <= date)
                        {
                            administered = true;
                            blocked = area.Administrator != id || area.Sovereign != null && area.Sovereign != id;
                            break;
                        }
                if (!blocked && !administered)
                    foreach (var transfer in transfers)
                        if (transfer.Parent == id && transfer.Since <= date && transfer.Regions.Contains(store.RegionId))
                        {
                            blocked = true;
                            break;
                        }
                if (store.Blocked == blocked) continue;
                stores ??= inventory.Stores.ToBuilder();
                stores[i] = store with
                {
                    Blocked = blocked,
                    Available = 0,
                    Sealed = store.Available + store.Sealed,
                    SecuredOn = date
                };
                if (events == null || !blocked || store.Available == 0) continue;
                var key = FormattableString.Invariant($"{date:yyyyMMdd}/nuclear_custody/{id}/{store.RegionId}/control");
                const string title = "Warheads secured after loss of control";
                const string reason = "Loss of territorial control";
                events.Add(new(key, "nuclear_custody", date, id, store.RegionId, title, reason, null));
                affairs = affairs with
                {
                    Minutes = Record(affairs.Minutes, new NuclearMinute(key, date, id, null, null, title, reason)
                    { RegionId = store.RegionId, Sealed = store.Available })
                };
            }
            if (stores == null) continue;
            var next = SetInventory(policy with { SafetyReview = date }, inventory with { AsOf = date, Stores = stores.MoveToImmutable() });
            affairs = affairs with { Countries = affairs.Countries.SetItem(id, position with { Doctrine = next }) };
        }
        return ReferenceEquals(state.NuclearAffairs, affairs) ? state : state with { NuclearAffairs = affairs };
    }

    // Only the affected regional account can be debited, once per date. Sealing
    // prevents use, not physical damage. These fractions are game balance settings.
    internal static NuclearDoctrine DamageStore(NuclearDoctrine prior, string region, DateOnly date,
        double draw, double severity, bool regionalEmergency = false)
    {
        if (prior.Inventory is not { } inventory || prior.Reserve == 0) return prior;
        var index = -1;
        for (var i = 0; i < inventory.Stores.Length; i++)
            if (inventory.Stores[i].RegionId == region) { index = i; break; }
        if (index < 0) return prior;
        var store = inventory.Stores[index];
        var total = store.Available + store.Sealed;
        if (total == 0 || store.LastHit >= date || !regionalEmergency && (store.Blocked || draw >= .35)) return prior;
        var destroy = regionalEmergency || draw < .18;
        var count = Math.Clamp((int)Math.Ceiling(total * (.02 + .13 * severity)), 1, total);
        var destroyed = destroy ? count : 0;
        var secured = destroy ? 0 : Math.Min(store.Available, count);
        if (secured + destroyed == 0) return prior;
        var destroyedSealed = Math.Clamp((int)Math.Round((double)destroyed * store.Sealed / total),
            Math.Max(0, destroyed - store.Available), Math.Min(store.Sealed, destroyed));
        var held = store.Sealed - destroyedSealed + secured;
        var next = store with
        {
            Available = total - held - destroyed,
            Sealed = held,
            Destroyed = store.Destroyed + destroyed,
            LastHit = date,
            LastDestroyed = destroyed,
            LastSealed = secured,
            SecuredOn = held == 0 ? null : date
        };
        return SetInventory(prior with { SafetyReview = date }, inventory with { AsOf = date, Stores = inventory.Stores.SetItem(index, next) });
    }

    private NuclearAffairs RecordDamage(NuclearAffairs affairs, string id, string region, DateOnly date,
        string cause, string partner, string dispute, ImmutableArray<WorldEvent>.Builder events, bool emergency)
    {
        if (affairs.Countries.GetValueOrDefault(id) is not { Doctrine: { Inventory: not null } previous } position)
            return affairs;
        var channel = id + "/" + region;
        var next = DamageStore(previous, region, date, Roll(channel, "storage", date),
            Roll(channel, "storage loss", date), emergency);
        if (ReferenceEquals(previous, next)) return affairs;
        var key = FormattableString.Invariant($"{date:yyyyMMdd}/nuclear_custody/{channel}");
        var result = next.Lost > previous.Lost ? "Warheads destroyed" : "Warheads isolated";
        const string reason = "Damage to a storage region";
        events.Add(new(key, "nuclear_custody", date, id, region, result, reason, cause, PartnerCountryId: partner));
        var minute = new NuclearMinute(key, date, id, partner, dispute, result, reason)
        { RegionId = region, Destroyed = next.Lost - previous.Lost, Sealed = Math.Max(0, next.Sealed - previous.Sealed) };
        return affairs with
        {
            Countries = affairs.Countries.SetItem(id, position with { Doctrine = next }),
            Minutes = Record(affairs.Minutes, minute)
        };
    }

    internal SecurityState ReviewCustody(SecurityState state, DateOnly date, ImmutableArray<WorldEvent>.Builder events)
    {
        if (state.NuclearAffairs is not { } affairs || !scenario.GlobalCalibration) return state;
        foreach (var raid in StrategicIncidentCalendar.On(state.StrategicHistory, date))
        {
            if (raid.Mission is not
                {
                    Hits: > 0, Contact:
                    {
                        Underway: false, FalseReport: false,
                        Target: StrikeTarget.Depot
                    } contact
                } || contact.Region != raid.Incident.RegionId ||
                contact.Enemy == raid.Incident.CountryId) continue;
            affairs = RecordDamage(affairs, contact.Enemy, contact.Region, date, raid.EventId,
                raid.Incident.CountryId, raid.Incident.DisputeId, events, false);
        }
        return ReferenceEquals(state.NuclearAffairs, affairs) ? state : state with { NuclearAffairs = affairs };
    }
}
