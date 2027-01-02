using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace WorldSim.Core;

// Fractions are in [0,1]. Each lane runs from the original A edge to B.
// The strip between the two held portions belongs to neither side.
public sealed record ContactSector(double A, double B, double WorksA, double WorksB)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double Intensity { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public SectorWorks Local { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int Hours { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int EngagedA { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int EngagedB { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int PocketA { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int PocketB { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double Momentum { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool HeldA { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool HeldB { get; init; }
}
public sealed partial record FieldForce(int Committed, int Engaged, double Delivery, double Ammunition, double Fuel,
    double Parts, double Fatigue, double Experience, double Air, double Sea, double Recon, double Equipment,
    double Damage, double Repair, int Isolation, int Rest, int Routes, double Distance, double Aid,
    double Stress, double Desertion, int Aircraft, int Vehicles, int Guns, int Ships)
{
    public double Cohesion { get; init; } = .7;
    public double Trauma { get; init; }
    public double Wear { get; init; }
    public int LineDays { get; init; }
    // Only needed until the national ledger closes on the same day.
    [JsonIgnore]
    public ImmutableArray<(string Country, int Guns, int Vehicles, int Aircraft)> Contributions { get; init; } = [];
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Mutiny { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Doctrine { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int SupportPersonnel { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int Rotated { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int OffensiveDays { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double LogisticsDevelopment { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int PreparationDays { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public string[]? SupplyRoute { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int TravelDays { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double NightShare { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double Drones { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double Jamming { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double AirDefence { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int AirDefenceSystems { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int AirDefenceLevel { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double Escort { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int Sorties { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Posture { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int CutOffDays { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double Congestion { get; init; }
}
public sealed record LineSample(DateOnly On, double A, double B, int StrengthA, int StrengthB)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Positions { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int Width { get; init; }
}
public sealed partial record FieldFront(DateOnly On, string Phase, double Bearing, double WidthKm, double Urban,
    double Weather, double Terrain, double Intensity, FieldForce Left, FieldForce Right,
    ImmutableArray<ContactSector> Sectors, double Mines, double Damage, double CiviliansAtRisk)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool LimitedTheatre { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int BattleDay { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool IslandFront { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool ConstrainedApproach { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int ConsecutiveContactDays { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int Axes { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public TheatreWorks? Works { get; init; }
    [JsonIgnore]
    public bool Unopposed => Phase is "Unopposed" or "Consolidation";
    public bool FoughtOn(DateOnly date) => On == date && !Unopposed && Left.Engaged > 0 && Right.Engaged > 0 &&
        Sectors.Any(s => s.Hours > 0);
    public double ControlA => Sectors.Average(s => s.A);
    public double ControlB => Sectors.Average(s => s.B);
    public double Disputed => Math.Max(0, 1 - ControlA - ControlB);
    public double PopulationA => Residents(true);
    public double PopulationB => Residents(false);
    public FieldForce Side(ConflictSide side) => side == ConflictSide.A ? Left : Right;
    public LineSample Sample() => new(On, ControlA, ControlB, Left.Engaged, Right.Engaged)
    {
        Positions = string.Join(',', Sectors.Select(s => (int)Math.Round(500 * (1 + s.A - s.B)))),
        Width = (int)Math.Round(WidthKm)
    };
}

public sealed partial record BattleState
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public FieldFront? Line { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ImmutableArray<LineSample>? Track { get; init; }
}

public sealed partial record BattleDay
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public FieldFront? Line { get; init; }
}

// Cumulative flows for the standing inventory. Delivered purchases retain their
// existing crew ledger. Only permanent losses reduce the physical total.
public sealed partial record FieldInventory(EquipmentCategory Category, DateOnly On, int Destroyed, int InRepair,
    int Repaired, int Abandoned, int Replaced, double LossCredit, double RepairCredit, double ReplacementCredit)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int Salvaged { get; init; }
    public int Cannibalized { get; init; }
    // Subset of InRepair. Older saves have only ordinary work outstanding.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int MajorRepairs { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double MajorRepairCredit { get; init; }

    internal void Apply(EquipmentInventoryEntry[] entries)
    {
        ApplyLots(entries);
        var gone = Math.Max(0, Destroyed + Abandoned - Replaced - (Workshops ?? []).Sum(x => x.Missing));
        var unavailable = Math.Max(0, InRepair - (Workshops ?? []).Sum(x => x.Repairs));
        // Older saves can have unclassified losses alongside new workshop lots.
        // Charge those against remaining serviceable vehicles, keeping the
        // equipment already in the shop out of the pool for a second repair.
        if (gone == 0 && unavailable == 0) return;
        Deduct(serviceableOnly: true);
        if (gone > 0) Deduct(serviceableOnly: false);

        void Deduct(bool serviceableOnly)
        {
            for (int i = 0; i < entries.Length && (gone > 0 || unavailable > 0); i++)
            {
                var entry = entries[i];
                if (entry.Category != Category || entry.Purchased || entry.Groups == null) continue;
                var groups = new List<EquipmentTechGroup>(entry.Groups.Count);
                foreach (var group in entry.Groups)
                {
                    var ready = EquipmentRoster.Serviceable(group);
                    var removed = Math.Min(gone, serviceableOnly ? ready : group.Count);
                    gone -= removed;
                    var count = group.Count - removed;
                    ready = Math.Max(0, ready - removed);
                    var repair = Math.Min(unavailable, ready);
                    unavailable -= repair;
                    if (count > 0) groups.Add(group with { Count = count, ReadyCount = ready - repair });
                }
                entries[i] = entry with { Count = groups.Sum(g => g.Count), Groups = groups };
            }
        }
    }
}

public sealed record FieldDepot(string Region, double Stock, DateOnly On);
public sealed record FieldShipment(string Battle, string Country, DateOnly Due, double Load, string[] Path);
public sealed record FieldLogistics(ImmutableArray<FieldDepot> Depots, ImmutableArray<FieldShipment> Shipments);
public sealed record MineClearance(string Region, DateOnly On, double Hazard);
public sealed partial record SecurityState
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public FieldLogistics? FieldLogistics { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ImmutableArray<MineClearance>? Clearance { get; init; }
}
