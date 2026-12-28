using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace WorldSim.Core;

// Defender's account. Captured is exactly what entered the other country's stock.
// Warhead counts are pieces, conventional loads are tonnes by ammunition family.
public sealed record DepotReport(string EventId, DateOnly On, string Owner, string RegionId, string Enemy,
    string? Destination = null, int Moved = 0, int Disabled = 0, int Blocked = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] AmmunitionLoad Evacuated = default,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] AmmunitionLoad Destroyed = default,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] AmmunitionLoad Captured = default,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] AmmunitionLoad Abandoned = default)
{
    public const int RetentionDays = 7;

    // Missing stage is a dispatch or loss of control from an earlier save.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Stage { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public AmmunitionLoad Pending { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public AmmunitionLoad Recovered { get; init; }

    public bool VisibleOn(DateOnly date) => date.DayNumber - On.DayNumber is >= 0 and < RetentionDays;
}

public sealed partial record SecurityState
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ImmutableArray<DepotSalvage>? Salvage { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ImmutableArray<DepotReport>? DepotReports { get; init; }
}

// A shipment is part of the sender's reserved national stock until arrival.
public sealed record DepotTransfer(string Id, DateOnly Departed, string From, string To,
    AmmunitionLoad Rounds, bool Evacuation, DateOnly Updated, int DurationDays, int RemainingDays,
    string Status = "Moving", double AgeDays = 0)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? ResumeStatus { get; init; }
}

// Neither side can issue these rounds. The previous owner was debited on capture.
public sealed record DepotSalvage(string Id, DateOnly On, string Owner, string RegionId, string Enemy,
    AmmunitionLoad Pending, AmmunitionLoad Abandoned, int InspectionDays, bool Surrendered = false)
{
    public DateOnly? CheckedOn { get; init; }
    public int HeldDays { get; init; }
}
