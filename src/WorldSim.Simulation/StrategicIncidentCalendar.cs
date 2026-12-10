using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed class StrategicIncidentCalendar(SecurityDefinition definition)
{
    private readonly ILookup<DateOnly, StrategicIncident> _schedule = (definition.StrategicIncidents ?? []).ToLookup(item => item.On);
    private readonly Dictionary<(string Country, string Region), int> _reserves = (definition.NuclearReserves ?? [])
        .ToDictionary(item => (item.CountryId, item.RegionId), item => item.GameUnits);

    public SecurityState Advance(SecurityState state, DateOnly date, CrisisDiplomacy diplomacy, ImmutableArray<WorldEvent>.Builder events)
    {
        if (!_schedule.Contains(date)) return state;
        var records = (state.StrategicHistory ?? []).ToBuilder();
        var disputes = state.Disputes.ToBuilder();
        foreach (var item in _schedule[date])
        {
            if (records.Any(row => row.Incident.Id == item.Id)) continue;
            var dispute = disputes.First(row => row.Id == item.DisputeId);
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
            var title = nuclear ? "Nuclear use" : "Bombardment";
            var eventId = FormattableString.Invariant($"{date:yyyy-MM-dd}-{kind}-{item.Id}");
            events.Add(new(eventId, kind, date, item.CountryId, item.RegionId, title,
                "Civilian capacity falls and demand for care rises.", null));
            records.Add(new(item, eventId));
            if (nuclear)
            {
                disputes[disputes.IndexOf(dispute)] = diplomacy.ReactToNuclearIncident(dispute, item.CountryId, date);
                var counterpart = dispute.SideA == item.CountryId ? dispute.SideB : dispute.SideA;
                events.Add(new(eventId + "-diplomatic-response", "nuclear_diplomatic_response", date, counterpart, item.RegionId,
                    "Government condemns nuclear use", "Relations between the parties deteriorate and the crisis assessment is updated.", eventId));
            }
        }
        return state with { StrategicHistory = records.ToImmutable(), Disputes = disputes.ToImmutable() };
    }
}
