using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace WorldSim.Core;

public sealed partial record DefenseState
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ArmamentPlan? Armaments { get; init; }
}

// USD millions per close. A line is a share of a real contractor's capacity,
// not an additional appropriation. Debits include work for foreign customers.
public sealed record AssemblyLine(string Region, string Family, double Capacity, double Used, double Inputs);
public sealed record ProductionLot(EquipmentType Type, int Quantity, int Grade, string Supplier, string Mode,
    string Plant, double Price, double Paid, int Stages, int Held = 0, bool InTransit = false);
public sealed record MaterielReceipt(DateOnly On, EquipmentType Type, int Quantity, string Supplier,
    string Mode, string Plant, int Restored, int Grade);
public sealed record EquipmentChange(EquipmentType Type, int Added, int Grade, int Retired);
public sealed record OutputMonth(DateOnly On, int Built, int Delivered, int Exported, int Imported, int Retired,
    int Missiles, int Drones, double Value, int Stalled, int WrittenOff = 0);
public sealed record ArmamentPlan(DateOnly On, ImmutableArray<AssemblyLine> Lines, ImmutableArray<ProductionLot> Orders,
    ImmutableArray<EquipmentChange> Changes, ImmutableArray<MaterielReceipt> Receipts, ImmutableArray<OutputMonth> History,
    int Drones, double MissileWork, double DroneWork, int NewSites)
{
    public static string Family(EquipmentType type) => EquipmentRoster.CategoryOf(type) switch
    {
        EquipmentCategory.Aircraft => "Air",
        EquipmentCategory.SurfaceShips or EquipmentCategory.AircraftCarriers or EquipmentCategory.Submarines => "Naval",
        EquipmentCategory.Artillery => "Guns",
        _ => "Land"
    };

    // Apply BEFORE air losses and workshop debits. Multiple model entries can
    // have the same grade. Keep each newly delivered cohort in one entry.
    internal EquipmentInventoryEntry[] Apply(EquipmentInventoryEntry[] opening)
    {
        var entries = opening.ToList();
        foreach (var delta in Changes)
        {
            var category = EquipmentRoster.CategoryOf(delta.Type)!.Value;
            var remaining = delta.Retired;
            for (int i = 0; i < entries.Count && remaining > 0; ++i)
            {
                var item = entries[i];
                if (item.Category != category) continue;
                if (item.Groups == null)
                {
                    if (item.Type == delta.Type && item.Count is > 0)
                    {
                        var count = Math.Min(remaining, item.Count.Value);
                        entries[i] = item with { Count = item.Count - count };
                        remaining -= count;
                    }
                    continue;
                }
                var groups = item.Groups.ToArray();
                for (int k = 0; k < groups.Length && remaining > 0; k++)
                {
                    var g = groups[k];
                    if (g.Type != delta.Type) continue;
                    var removed = Math.Min(remaining, g.Count);
                    remaining -= removed;
                    groups[k] = g with { Count = g.Count - removed, ReadyCount = Math.Min(Service(g), g.Count - removed) };
                }
                entries[i] = item with { Groups = groups, Count = groups.Sum(g => g.Count) };
            }
            if (delta.Added == 0) continue;
            var index = entries.FindIndex(e => e.Category == category && e.Model == null && e.Groups != null);
            var batch = new EquipmentTechGroup(delta.Type, delta.Added, delta.Grade, delta.Added);
            if (index < 0) entries.Add(new(category, delta.Added, delta.Grade, Groups: [batch]));
            else
            {
                var entry = entries[index];
                var groups = entry.Groups!.ToList();
                var k = groups.FindIndex(g => g.Type == delta.Type && g.TechPower == delta.Grade);
                if (k < 0) groups.Add(batch);
                else groups[k] = groups[k] with { Count = groups[k].Count + delta.Added, ReadyCount = Service(groups[k]) + delta.Added };
                entries[index] = entry with { Count = groups.Sum(g => g.Count), Groups = groups };
            }
        }
        return [.. entries];

        static int Service(EquipmentTechGroup g) => EquipmentRoster.Serviceable(g);
    }
}
