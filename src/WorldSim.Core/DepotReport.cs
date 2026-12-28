using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace WorldSim.Core;

// Defender's account. Captured is exactly what entered the other country's stock.
// Warhead counts are pieces, conventional loads are tonnes by ammunition family.
public sealed record DepotReport(string EventId, DateOnly On, string Owner, string RegionId, string Enemy,
    string? Destination = null, int Moved = 0, int Disabled = 0, int Blocked = 0,
    AmmunitionLoad Evacuated = default, AmmunitionLoad Destroyed = default,
    AmmunitionLoad Captured = default, AmmunitionLoad Abandoned = default)
{
    public const int RetentionDays = 7;

    public bool VisibleOn(DateOnly date) => date.DayNumber - On.DayNumber is >= 0 and < RetentionDays;
}

public sealed partial record SecurityState
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ImmutableArray<DepotReport>? DepotReports { get; init; }
}
