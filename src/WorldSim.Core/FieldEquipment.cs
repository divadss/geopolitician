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
    string Mode, int Days, int Integrating);
public sealed record FireStock(string Class, double Balance, double Used, double Days);
public sealed record FieldReport(ImmutableArray<FieldLot> Lots, ImmutableArray<FieldIncident> Incidents,
    ImmutableArray<UnitArrival> Units, ImmutableArray<FireStock> Ammunition, double Mobility, double Infantry,
    double Protection, double Suppression, double Recovery, double Engineers, double Precision, double AntiTank,
    double CounterBattery, double Compatibility, double Coordination, double AttackDrones, double Fpv,
    double Observation, double Firepower, double Armour, double Service, double Workshop, double Distribution,
    double Exposure, string Decision)
{
    public int ReservePersonnel { get; init; }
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
        var pending = shops.ToDictionary(s => (s.Role, s.Grade));
        for (int i = 0; i < entries.Length; i++)
        {
            var entry = entries[i];
            if (entry.Category != Category || entry.Purchased || entry.Groups == null) continue;
            var groups = new List<EquipmentTechGroup>();
            foreach (var group in entry.Groups)
            {
                var key = (group.Type.ToString(), group.TechPower);
                if (!pending.TryGetValue(key, out var lot)) { groups.Add(group); continue; }
                var removed = Math.Min(lot.Missing, group.Count);
                var count = group.Count - removed;
                var repair = Math.Min(count, lot.Repairs);
                var ready = Math.Max(0, Math.Min(count, (group.ReadyCount ?? group.Count) - removed) - repair);
                if (count > 0) groups.Add(group with { Count = count, ReadyCount = ready });
                pending[key] = lot with { Missing = lot.Missing - removed, Light = lot.Repairs - repair, Medium = 0, Heavy = 0 };
            }
            entries[i] = entry with { Count = groups.Sum(g => g.Count), Groups = groups };
        }
    }
}
