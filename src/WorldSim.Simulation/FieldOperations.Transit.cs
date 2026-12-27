using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class FieldOperations
{
    // DetailedAt has already applied losses, repairs and captures to a
    // private copy. Purchased units have their own carriers and must not
    // enter the pool distributed among ordinary marching formations.
    internal static EquipmentInventoryEntry[] WithPurchases(IReadOnlyList<EquipmentInventoryEntry> stock,
        DefenseState? force, DateOnly date) =>
        force?.EquipmentPurchases is not { IsEmpty: false } && stock is EquipmentInventoryEntry[] entries
            ? entries : [.. stock, .. EquipmentRoster.PurchasesAt(force, date)];

    // Keep each column's interval in the national roster. Even columns headed
    // elsewhere count towards the running total and its integer remainders.
    // Materialize only reports that are actually read, in cohort/column order.
    internal sealed class FreightPlan(int people, List<(string Role, int Grade, int Crew, int Count)> cargo)
    {
        private readonly List<(string Formation, int Before, int After)> columns = [];

        internal void Include(string formation, int before, int after) => columns.Add((formation, before, after));

        internal void Append(string country, FieldReport? prior, PriorLots? index, List<FieldLot> lots)
        {
            foreach (var (role, grade, crew, count) in cargo)
                foreach (var (formation, before, after) in columns)
                {
                    var pieces = (int)(((long)count * after / people) - ((long)count * before / people));
                    if (pieces == 0) continue;
                    var head = index?.First(country, formation) ?? 0;
                    var old = PriorLot(prior, index, head, country, formation, role, grade, null);
                    if (old is
                        {
                            Ready: 0, Reserve: 0, Power: 0, Age: 0, ImportShare: 0, Arrived: 0,
                            Stored: 0, Unserviceable: 0
                        } && old.Transit == pieces && old.Crew == crew)
                        lots.Add(old);
                    else
                        lots.Add(new(country, formation, role, grade, 0, pieces, 0, crew, 0, 0, 0));
                }
        }
    }

    // Allocate only the national remainder after all stationary participants have
    // reserved their shares. A march cannot use the equipment at either endpoint.
    internal static void PlanFreight(SecurityDefinition rules, ILookup<string, BattleParticipation> allocation,
        IReadOnlyDictionary<string, DefenseState> forces, MovementDay day,
        Dictionary<string, EquipmentInventoryEntry[]> inventory)
    {
        if (day.Fronts == null) return;
        var reserved = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (var group in allocation)
            foreach (var p in group)
                if (p.ActorName == null) reserved[p.CountryId] = reserved.GetValueOrDefault(p.CountryId) + p.AllocatedShare;
        foreach (var country in day.Fronts.SelectMany(g => g).Select(f => f.CountryId).Distinct(StringComparer.Ordinal))
        {
            if (forces.GetValueOrDefault(country) is not { ActivePersonnel: > 0 } force) continue;
            var roster = force.Composition?.Formations ?? [];
            var marching = roster.Where(u => u is
            {
                Branch: MilitaryBranch.Land, Personnel: > 0,
                EquipmentPurchaseId: null, Mission: not null
            } &&
                (u.Movement?.Purpose == MarchPurpose.Deployment || u.Mission.Lift is { Arrived: false, Returning: false }))
                .OrderBy(u => u.Id, StringComparer.Ordinal).ToArray();
            if (marching.Length == 0) continue;
            var people = marching.Sum(g => g.Personnel);
            var share = Math.Min(Unit(1 - reserved.GetValueOrDefault(country)), people / (double)force.ActivePersonnel.Value);
            if (share <= 0) continue;
            var stock = EquipmentRoster.DetailedAt(rules, country, day.Date, force);
            inventory.Add(country, WithPurchases(stock, force, day.Date));
            var ready = new Dictionary<(EquipmentType, int), int>();
            foreach (var entry in stock)
            {
                if (entry.Category is not (EquipmentCategory.Tanks or EquipmentCategory.ArmoredVehicles or EquipmentCategory.Artillery)
                    || entry.Groups == null) continue;
                foreach (var group in entry.Groups)
                {
                    var key = (group.Type, group.TechPower);
                    ready[key] = checked(ready.GetValueOrDefault(key) + (group.ReadyCount ?? group.Count));
                }
            }
            var cargo = new List<(string, int, int, int)>(ready.Count);
            foreach (var ((type, grade), available) in ready)
            {
                var count = (int)Math.Floor(share * available);
                if (count < 1) continue;
                var (role, crew) = EquipmentRoles[type];
                cargo.Add((role, grade, crew, count));
            }
            if (cargo.Count == 0) continue;
            var cumulative = 0;
            foreach (var g in marching)
            {
                var key = (g.Mission!.Lift?.LandingBattle ?? g.Mission.BattleId, country);
                if (!day.Freight.TryGetValue(key, out var plan)) day.Freight[key] = plan = new(people, cargo);
                plan.Include(g.Id, cumulative, cumulative + g.Personnel);
                cumulative += g.Personnel;
            }
        }
    }
}
