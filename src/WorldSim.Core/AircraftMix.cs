using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace WorldSim.Core;

// One primary role per airframe. Technology cohorts are allocated afterwards.
public sealed record AircraftMix(ImmutableArray<int> Counts)
{
    internal static readonly ImmutableArray<EquipmentType> Roles =
    [
        EquipmentType.Fighters, EquipmentType.AttackHelicopters, EquipmentType.Bombers,
        EquipmentType.LightTransport, EquipmentType.TacticalTransport, EquipmentType.HeavyTransport,
        EquipmentType.OutsizeTransport, EquipmentType.TankerAircraft, EquipmentType.TrainerAircraft,
        EquipmentType.ReconnaissanceAircraft, EquipmentType.EarlyWarningAircraft,
        EquipmentType.UtilityAircraft, EquipmentType.SupportHelicopters
    ];

    [JsonIgnore]
    public int Total => Counts.Sum();

    public int Count(EquipmentType role)
    {
        var index = Roles.IndexOf(role);
        return index < 0 ? 0 : Counts[index];
    }

    internal IEnumerable<(EquipmentType Type, int Count)> Allocate(int total)
    {
        var counts = total == Total ? Counts : [.. EquipmentBreakdown.Split(total, Counts)];
        return Roles.Zip(counts, (role, n) => (role, n));
    }

    internal AircraftMix Portion(int childTotal, bool child)
    {
        if (Total == 0) return this;
        var part = EquipmentBreakdown.Split(childTotal, Counts);
        return new(child ? [.. part] : [.. Counts.Zip(part, (n, used) => n - used)]);
    }

    public static bool Transport(EquipmentType? role) => role is EquipmentType.TransportAircraft or
        EquipmentType.LightTransport or EquipmentType.TacticalTransport or EquipmentType.HeavyTransport or
        EquipmentType.OutsizeTransport;

    public static bool SupportOnly(EquipmentType role) => role is EquipmentType.TrainerAircraft or
        EquipmentType.UtilityAircraft or EquipmentType.SupportHelicopters or EquipmentType.TankerAircraft or
        EquipmentType.EarlyWarningAircraft;
}
