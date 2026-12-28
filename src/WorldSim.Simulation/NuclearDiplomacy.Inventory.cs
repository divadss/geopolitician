using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class NuclearDiplomacy
{
    // Deterministic draws at opening. No base catalogue, modern observations
    // or real storage coordinates contribute to placement.
    private NuclearDoctrine Distribute(string id, NuclearDoctrine policy, int opening, bool migrate)
    {
        if (policy.Inventory != null) return policy;
        var available = opening;
        var sealedCount = 0;
        var used = 0;
        var lost = 0;
        var retired = 0;
        if (migrate)
        {
            // Previous saves used six equal shares. Round cumulative boundaries so
            // an empty category stays empty and the totals add up even for small states.
            const int shares = 6;
            int Scale(int units) => (int)(((long)units * opening + shares / 2) / shares);
            if (policy.Reserve < 0 || policy.Sealed < 0 || policy.Sealed > policy.Reserve ||
                policy.Lost < 0 || policy.Retired < 0 || (long)policy.Reserve + policy.Lost + policy.Retired > shares)
                throw new InvalidDataException("Invalid legacy nuclear balance for " + id);
            available = Scale(policy.Available);
            var held = Scale(policy.Reserve);
            sealedCount = held - available;
            lost = Scale(policy.Reserve + policy.Lost) - held;
            retired = Scale(policy.Reserve + policy.Lost + policy.Retired) - held - lost;
            used = opening - held - lost - retired;
        }

        // The atlas uses a population of one for uninhabited territories. Prefer
        // regions administered directly by the owner over autonomous territories.
        var candidates = _countries[id].Regions.Where(r => r.Population > 1).ToArray();
        var domestic = candidates.Where(r => scenario.History?.Territories.GetValueOrDefault(r.Id)?.Status
            is null or "First-level region").ToArray();
        var regions = (domestic.Length == 0 ? candidates : domestic)
            .OrderBy(r => Roll(r.Id, "warhead inventory", scenario.Start))
            .ThenBy(r => r.Id, StringComparer.Ordinal).Take(Math.Min(12, (int)Math.Ceiling(Math.Log2(1d + opening)))).ToArray();
        if (regions.Length == 0) throw new InvalidDataException("Missing opening territory for " + id);
        // Vary the size of the batches without dropping a single warhead to
        // rounding. Each region receives one first, while stocks permit it.
        var weights = new int[regions.Length + 1];
        for (var i = 0; i < regions.Length; i++)
            weights[i + 1] = weights[i] + 50 + (int)(100 * Roll(regions[i].Id, "batch size", scenario.Start));
        int Through(int count, int end)
        {
            var extra = Math.Max(0, count - regions.Length);
            return Math.Min(count, end) + (int)(((long)extra * weights[end] + weights[^1] / 2) / weights[^1]);
        }
        var stores = ImmutableArray.CreateBuilder<WarheadStore>(regions.Length);
        for (var i = 0; i < regions.Length; i++)
        {
            int Share(int n) => Through(n, i + 1) - Through(n, i);
            var held = Share(sealedCount);
            stores.Add(new(regions[i].Id, Share(available), held,
                SecuredOn: held > 0 ? policy.SafetyReview ?? scenario.Start : null));
        }
        var inventory = new WarheadInventory(opening, stores.MoveToImmutable(), used, migrate, lost, used, scenario.Start);
        return SetInventory(policy with { Retired = retired }, inventory);
    }

    // Only the few affected batches change. Keep the existing national fields for
    // diplomacy, older saves and views, always derived from the same regional ledger.
    private static NuclearDoctrine SetInventory(NuclearDoctrine prior, WarheadInventory inventory)
    {
        var next = prior with
        {
            Reserve = inventory.Stores.Sum(s => s.Available + s.Sealed) + inventory.InTransit,
            Sealed = inventory.Stores.Sum(s => s.Sealed),
            Lost = inventory.LegacyLost + inventory.Stores.Sum(s => s.Destroyed),
            Inventory = inventory
        };
        if (!inventory.Balances(next)) throw new InvalidDataException("Inconsistent warhead inventory.");
        return next;
    }

    internal static NuclearDoctrine Withdraw(NuclearDoctrine policy, int count, DateOnly date, bool dismantle = false)
    {
        var inventory = policy.Inventory ?? throw new InvalidDataException("Missing warhead inventory.");
        if (count < 1 || count > policy.Reserve) throw new ArgumentOutOfRangeException(nameof(count));
        var remaining = count;
        var stores = inventory.Stores.ToBuilder();
        // Dismantle secured stock first. A mission can only draw released warheads.
        if (dismantle) Remove(true);
        Remove(false);
        if (remaining > 0) throw new InvalidOperationException("Insufficient accessible warheads.");
        return SetInventory(policy with { Retired = policy.Retired + (dismantle ? count : 0) },
            inventory with { AsOf = date, Stores = stores.MoveToImmutable(), Used = inventory.Used + (dismantle ? 0 : count) });

        void Remove(bool secured)
        {
            for (var i = 0; i < stores.Count && remaining > 0; i++)
            {
                var store = stores[i];
                if (store.Blocked || secured && store.Custody != null) continue;
                var take = Math.Min(remaining, secured ? store.Sealed : store.Available);
                if (take == 0) continue;
                stores[i] = secured
                    ? store with
                    {
                        Sealed = store.Sealed - take,
                        SecuredOn = take == store.Sealed ? null : store.SecuredOn,
                        Custody = take == store.Sealed ? null : store.Custody
                    }
                    : store with { Available = store.Available - take };
                remaining -= take;
            }
        }
    }

    internal static NuclearDoctrine ReleaseChecked(NuclearDoctrine policy, DateOnly date)
    {
        if (policy.Inventory is not { } inventory) return policy;
        ImmutableArray<WarheadStore>.Builder? stores = null;
        for (var i = 0; i < inventory.Stores.Length; i++)
        {
            var row = inventory.Stores[i];
            if (row.Blocked || row.Sealed == 0 || row.SecuredOn is not { } since ||
                date.DayNumber - since.DayNumber < 90) continue;
            stores ??= inventory.Stores.ToBuilder();
            stores[i] = row with { Available = row.Available + row.Sealed, Sealed = 0, SecuredOn = null, Custody = null };
        }
        return stores == null ? policy : SetInventory(policy with { SafetyReview = date },
            inventory with { AsOf = date, Stores = stores.MoveToImmutable() });
    }
}
