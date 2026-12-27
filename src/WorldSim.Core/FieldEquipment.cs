using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace WorldSim.Core;

// A lot is homogeneous in owner, type, generation and procurement source.
// Transit, reserve and ready are disjoint opening balances. Incidents close the day.
public sealed record FieldLot(string Country, string Formation, string Role, int Grade, int Ready, int Transit,
    int Reserve, int Crew, double Power, double Age, double ImportShare, Guid? Order = null)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int Arrived { get; init; }
    // Both are subsets of Reserve. The remainder is the immediately callable reserve.
    public int Stored { get; init; }
    public int Unserviceable { get; init; }
    [JsonIgnore] public int Assigned => Ready + Transit + Reserve;
    [JsonIgnore] public EquipmentType? Type => Enum.TryParse<EquipmentType>(Role, out var type) ? type : null;
    [JsonIgnore] public EquipmentCategory? Category => Type is { } t ? EquipmentRoster.CategoryOf(t) : null;
}

public sealed record FieldIncident(string Country, string Role, int Grade, Guid? Order, int Destroyed,
    int Abandoned, int Light, int Medium, int Heavy, int Breakdown, double CrewCases, string? Captor)
{
    [JsonIgnore] public int Damaged => Light + Medium + Heavy;
}
public sealed record UnitArrival(string Country, string Formation, int Present, int Incoming, int Arrived,
    string Mode, int Days, int Integrating)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Home { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public GroundMobility? Mobility { get; init; }
    // At issue, before the day's direct contact and relief.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public double? Readiness { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public FieldPosition? Position { get; init; }
}

// Coordinates in the front's own frame, independent of map zoom and sector
// subdivision. Along runs along the line, depth runs from the A edge to B.
public readonly record struct FieldPoint(double Along, double Depth);

// Strength[i] soldiers hold sector First + i. Rear personnel are disjoint
// from them. Integrating on the arrival report is a status, not another pool.
public sealed record FieldPosition(FieldPoint Point, int First, ImmutableArray<int> Strength,
    int Support, int Forming, int Reserve, double Strain)
{
    // Local map reference, never a real-world unit designation.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int Number { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public FieldPoint? Previous { get; init; }
    [JsonIgnore]
    public int Forward
    {
        get
        {
            var total = 0;
            foreach (var n in Strength) total = checked(total + n);
            return total;
        }
    }
    [JsonIgnore] public int Present => Forward + Support + Forming + Reserve;

    public int InContact(ImmutableArray<ContactSector> sectors)
    {
        var fighting = 0;
        for (var i = 0; i < Strength.Length; i++)
            if (sectors[First + i].Hours > 0) fighting += Strength[i];
        return fighting;
    }
}

public sealed record FireStock(string Class, double Balance, double Used, double Days);
public sealed record FieldReport(ImmutableArray<FieldLot> Lots, ImmutableArray<FieldIncident> Incidents,
    ImmutableArray<UnitArrival> Units, ImmutableArray<FireStock> Ammunition, double Mobility, double Infantry,
    double Protection, double Suppression, double Recovery, double Engineers, double Precision, double AntiTank,
    double CounterBattery, double Compatibility, double Coordination, double AttackDrones, double Fpv,
    double Observation, double Firepower, double Armour, double Service, double Workshop, double Distribution,
    double Exposure, string Decision)
{
    public int ReservePersonnel { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int LastUnitNumber { get; init; }
    // Some forces (e.g. domestic opposition) have only an aggregate ledger.
    // Never invent a formation or attach these people to a coalition partner.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public FieldPosition? Unassigned { get; init; }
    public int Requested { get; init; }
    public ImmutableArray<WorkshopReport> Workshops { get; init; } = [];
}

public sealed record WorkshopReport(string Country, string Role, int Repairs);

// Only outstanding work and net permanent shortages are applied to the opening roster.
public sealed record WorkshopLot(string Role, int Grade, int Missing = 0, int Light = 0, int Medium = 0, int Heavy = 0,
    int Breakdowns = 0, int Captured = 0, int Inspection = 0, double Progress = 0, double InspectionProgress = 0)
{
    [JsonIgnore] public int Repairs => Light + Medium + Heavy;
}

public sealed partial record FieldForce
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public FieldReport? Report { get; init; }
}

public sealed partial record DefenseState
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ImmutableArray<WorkshopLot>? SupportWork { get; init; }
}

public sealed partial record FieldInventory
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ImmutableArray<WorkshopLot>? Workshops { get; init; }

    internal void ApplyLots(EquipmentInventoryEntry[] entries)
    {
        if (Workshops is not { Length: > 0 } shops) return;
        // A category usually has only a handful of workshop lots. Keep the
        // outstanding counts across entries without cloning the workshop log.
        Span<(int Missing, int Repairs)> pending = shops.Length <= 64
            ? stackalloc (int, int)[shops.Length] : new (int, int)[shops.Length];
        Dictionary<(string, int), int>? index = shops.Length > 8 ? new(shops.Length) : null;
        for (int j = 0; j < shops.Length; j++)
        {
            var shop = shops[j];
            pending[j] = (shop.Missing, shop.Repairs);
            index?.Add((shop.Role, shop.Grade), j);
        }
        int Find(EquipmentTechGroup group)
        {
            var type = group.Type.ToString();
            if (index != null) return index.GetValueOrDefault((type, group.TechPower), -1);
            for (int j = 0; j < shops.Length; j++)
                if (shops[j].Grade == group.TechPower && shops[j].Role == type) return j;
            return -1;
        }
        for (int i = 0; i < entries.Length; i++)
        {
            var entry = entries[i];
            if (entry.Category != Category || entry.Purchased || entry.Groups == null) continue;
            List<EquipmentTechGroup>? changed = null;
            var total = 0;
            for (int j = 0; j < entry.Groups.Count; j++)
            {
                var group = entry.Groups[j];
                var k = Find(group);
                if (k < 0)
                {
                    total = checked(total + group.Count);
                    changed?.Add(group);
                    continue;
                }
                ref var lot = ref pending[k];
                var removed = Math.Min(lot.Missing, group.Count);
                var count = group.Count - removed;
                var repair = Math.Min(count, lot.Repairs);
                var ready = Math.Max(0, Math.Min(count, (group.ReadyCount ?? group.Count) - removed) - repair);
                lot.Missing -= removed;
                lot.Repairs -= repair;
                total = checked(total + count);
                if (count > 0 && count == group.Count && ready == group.ReadyCount)
                {
                    changed?.Add(group);
                    continue;
                }
                if (changed == null)
                {
                    changed = new(entry.Groups.Count);
                    for (int n = 0; n < j; n++) changed.Add(entry.Groups[n]);
                }
                if (count > 0) changed.Add(group with { Count = count, ReadyCount = ready });
            }
            if (changed != null || entry.Count != total)
                entries[i] = entry with { Count = total, Groups = changed ?? entry.Groups };
        }
    }
}
