using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed class StrategicIncidentCalendar(SecurityDefinition definition)
{
    private readonly ILookup<DateOnly, StrategicIncident> _schedule = (definition.StrategicIncidents ?? []).ToLookup(item => item.On);
    private readonly Dictionary<(string Country, string Region), int> _reserves = (definition.NuclearReserves ?? [])
        .ToDictionary(item => (item.CountryId, item.RegionId), item => item.GameUnits);

    public SecurityState Advance(SecurityState state, DateOnly date, ImmutableArray<WorldEvent>.Builder events)
    {
        if (!_schedule.Contains(date)) return state;
        var records = (state.StrategicHistory ?? []).ToBuilder();
        foreach (var item in _schedule[date])
        {
            if (records.Any(row => row.Incident.Id == item.Id)) continue;
            var dispute = state.Disputes.First(row => row.Id == item.DisputeId);
            if (dispute.WarSince is null || dispute.PeaceOn is not null ||
                !dispute.Battles.Any(battle => battle.RegionId == item.RegionId &&
                    !battle.Suspended && battle.ClosedOn is null && battle.CeasefireUntil is null)) continue;
            var nuclear = item.Kind == StrategicIncidentKind.NuclearUse;
            if (nuclear && item.ReserveRegionId is { } reserveRegion)
            {
                var used = records.Count(row => row.Incident.CountryId == item.CountryId && row.Incident.ReserveRegionId == reserveRegion);
                if (used >= _reserves.GetValueOrDefault((item.CountryId, reserveRegion))) continue;
            }
            else if (nuclear) continue;

            var kind = nuclear ? "fictional_nuclear_use" : "fictional_bombardment";
            var title = nuclear ? "Fictional nuclear use" : "Fictional bombardment";
            var eventId = FormattableString.Invariant($"{date:yyyy-MM-dd}-{kind}-{item.Id}");
            events.Add(new(eventId, kind, date, item.CountryId, item.RegionId, title,
                "The laboratory scenario records a loss of civilian capacity and additional demand for care.", null));
            records.Add(new(item, eventId));
        }
        return state with { StrategicHistory = records.ToImmutable() };
    }
}
