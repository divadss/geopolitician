using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class AirBalance
{
    internal static AirDistrict? At(DefenseState force, string region) =>
        force.AirDistricts?.FirstOrDefault(d => d.Region == region);

    internal static AirDistrict? At(DefenseState force, AirContact contact) =>
        AirCampaignCalendar.Underway(contact) ? null : At(force, contact.Region);

    // The flight log records one attempt for each fighter that took off,
    // including failed interceptions and patrols against incoming missiles.
    internal static int InterceptorSorties(AirRaidOutcome? flight)
    {
        var total = 0;
        foreach (var engagement in flight?.Engagements ?? [])
            if (engagement.Source == InterceptionSource.Fighters)
                total = checked(total + engagement.Attempts);
        return total;
    }

    internal static ImmutableArray<AirDistrict>? Review(DefenseState force, ReadOnlySpan<StrategicIncidentRecord> raids, DateOnly date)
    {
        var id = force.CountryId;
        if (force.AirDistricts == null && raids.Length == 0) return null;
        var areas = new Dictionary<string, AirDistrict>();
        foreach (var old in force.AirDistricts ?? [])
        {
            var next = old with
            {
                Control = old.Control * .94,
                Suppressed = old.Suppressed * .97,
                Interference = old.Interference * .72,
                On = date
            };
            if (Math.Abs(next.Control) + next.Interference + next.Suppressed > .002) areas[old.Region] = next;
        }
        foreach (var raid in raids)
        {
            var mission = raid.Mission!;
            if (AirCampaignCalendar.Underway(mission.Contact)) continue;
            var own = raid.Incident.CountryId == id;
            if (!own && mission.Contact.Enemy != id) continue;
            var region = mission.Contact.Region;
            var old = areas.GetValueOrDefault(region) ?? new(region, date, 0, 0, 0);
            var engagement = raid.AirRaid ?? raid.MissileFlight;
            if (engagement == null) continue;
            var air = raid.AirRaid == null ? 0 : (engagement.Reached + mission.Escort * .5 +
                mission.InterceptorsLost * 4 - 3 * engagement.Intercepted) / 160d;
            var suppression = mission.Contact.Target == StrikeTarget.Airfield ? mission.Hits * .026 : 0;
            areas[region] = old with
            {
                Control = Math.Clamp(old.Control + (own ? air : -air), -1, 1),
                Suppressed = own ? old.Suppressed : Math.Min(.82, old.Suppressed + suppression +
                    (mission.ElectronicEscort && mission.Hits > 0 ? .022 : 0)),
                Interference = Math.Min(1, old.Interference + (!own && mission.ElectronicEscort ? .18 : 0))
            };
        }
        return areas.Count == 0 ? null : [.. areas.Values.OrderBy(d => d.Region, StringComparer.Ordinal)];
    }
}
