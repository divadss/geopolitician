using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Application;

public static class IncidentTimeline
{
    // An airframe that crossed the defences need not have hit anything.
    // Sea contacts carry the destination id even far from that port.
    public static string? ImpactKind(StrategicIncidentRecord record)
    {
        if (record.Mission is { Hits: <= 0 } or { Contact.Underway: true } ||
            record.AirRaid is { Reached: <= 0 } || record.MissileFlight is { Reached: <= 0 }) return null;
        if (record.Incident.Kind == StrategicIncidentKind.NuclearUse) return "nuclear";
        if (record.Incident.Flight != null) return "missile";
        return record.MissileFlight != null ? "sea" : "air";
    }

    // A national report follows the country's units abroad. A regional report
    // follows the physical location, including interceptions during overflight.
    public static bool Concerns(StrategicIncidentRecord record, string territory, IReadOnlySet<string>? regions)
    {
        if (regions != null && (record.Incident.CountryId == territory || record.Mission?.Contact.Enemy == territory)) return true;
        if (record.Mission?.Contact.Underway == true) return false;
        if (regions?.Contains(record.Incident.RegionId) ?? record.Incident.RegionId == territory) return true;
        foreach (var shot in record.MissileFlight?.Engagements ?? [])
            if (regions?.Contains(shot.RegionId) ?? shot.RegionId == territory) return true;
        return false;
    }

    // Page by incident, since many raids can share a day. Later appends do
    // not change the boundary of the page the observer is reading.
    public static (ImmutableArray<StrategicIncidentRecord> Items, bool HasOlder) Page(
        ImmutableArray<StrategicIncidentRecord> history, DateOnly date, string territory,
        IReadOnlySet<string>? regions, string? before = null, int limit = 24)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(limit);
        var result = ImmutableArray.CreateBuilder<StrategicIncidentRecord>(Math.Min(history.Length, limit));
        var started = before == null;
        for (int i = history.Length - 1; i >= 0; i--)
        {
            var record = history[i];
            if (record.Incident.On > date) continue;
            if (!started)
            {
                started = record.Incident.Id == before;
                continue;
            }
            if (!Concerns(record, territory, regions)) continue;
            if (result.Count == limit) return (result.MoveToImmutable(), true);
            result.Add(record);
        }
        return (result.DrainToImmutable(), false);
    }
}
