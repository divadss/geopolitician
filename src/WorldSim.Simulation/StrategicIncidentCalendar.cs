using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed class StrategicIncidentCalendar(Scenario scenario, SecurityDefinition definition)
{
    // History is appended in date order. Walk the tail directly so each
    // short lookback can stop without buffering the entire campaign.
    internal static IEnumerable<StrategicIncidentRecord> NewestFirst(ImmutableArray<StrategicIncidentRecord> history)
    {
        for (var i = history.Length - 1; i >= 0; i--) yield return history[i];
    }

    // Settlement needs the original order within the day. Normally this is
    // the last day in the log, but a replay can ask for an earlier window.
    internal static ReadOnlySpan<StrategicIncidentRecord> On(ImmutableArray<StrategicIncidentRecord>? history, DateOnly date)
    {
        if (history is not { IsDefaultOrEmpty: false } records || records[^1].Incident.On < date) return [];
        var end = records.Length;
        while (end > 0 && records[end - 1].Incident.On > date) end--;
        var first = end;
        while (first > 0 && records[first - 1].Incident.On == date) first--;
        return records.AsSpan(first, end - first);
    }

    internal static bool HasFlights(SecurityState state, DateOnly date)
    {
        foreach (var record in On(state.StrategicHistory, date))
            if (record.AirRaid != null || record.MissileFlight != null) return true;
        return false;
    }

    private readonly ILookup<DateOnly, StrategicIncident> _schedule = (definition.StrategicIncidents ?? []).ToLookup(item => item.On);
    private readonly Dictionary<(string Country, string Region), int> _reserves = (definition.NuclearReserves ?? [])
        .ToDictionary(item => (item.CountryId, item.RegionId), item => item.GameUnits);
    private readonly Dictionary<(string Country, string Region), RegionalAirDefense> _defenses = (definition.AirDefenses ?? [])
        .ToDictionary(item => (item.CountryId, item.RegionId));
    private readonly IReadOnlyDictionary<string, string> _owners = ArmyFormations.RegionOwners(scenario);

    public SecurityState Advance(SecurityState state, DateOnly date, CrisisDiplomacy diplomacy, ImmutableArray<WorldEvent>.Builder events)
    {
        if (!_schedule.Contains(date)) return state;
        var records = (state.StrategicHistory ?? []).ToBuilder();
        var disputes = state.Disputes.ToBuilder();
        var controllers = ArmyFormations.Controllers(state);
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

            var counterpart = dispute.SideA == item.CountryId ? dispute.SideB : dispute.SideA;
            var flight = item.Flight is { } planned
                ? InterceptionModel.Resolve(item.Id, [planned.TechPower], MissileLayers(item, planned, counterpart, controllers)).Outcome
                : null;
            var intercepted = flight is { Reached: 0 };
            var kind = intercepted ? "intercontinental_missile_intercepted" : nuclear ? "fictional_nuclear_use" :
                scenario.Map == "fiction" ? "fictional_bombardment" : "intercontinental_missile_impact";
            var title = intercepted ? "Intercontinental missile intercepted" : nuclear ? "Nuclear use" :
                flight is not null ? "Intercontinental missile reaches its target" : "Bombardment";
            var eventId = FormattableString.Invariant($"{date:yyyy-MM-dd}-{kind}-{item.Id}");
            var resultRegion = intercepted
                ? flight!.Engagements!.Value.First(row => row.ShotDown > 0).RegionId : item.RegionId;
            events.Add(new(eventId, kind, date, item.CountryId, resultRegion, title,
                intercepted ? "The missile was shot down before reaching its target." : "Civilian capacity falls and demand for care rises.", null));
            records.Add(new(item, eventId, MissileFlight: flight));
            if (nuclear && !intercepted)
            {
                disputes[disputes.IndexOf(dispute)] = diplomacy.ReactToNuclearIncident(dispute, item.CountryId, date);
                events.Add(new(eventId + "-diplomatic-response", "nuclear_diplomatic_response", date, counterpart, item.RegionId,
                    "Government condemns nuclear use", "Relations between the parties deteriorate and the crisis assessment is updated.", eventId));
            }
        }
        return state with { StrategicHistory = records.ToImmutable(), Disputes = disputes.ToImmutable() };
    }

    private IEnumerable<InterceptionLayer> MissileLayers(StrategicIncident incident, IntercontinentalFlight flight,
        string defender, IReadOnlyDictionary<string, string> controllers)
    {
        foreach (var region in (flight.OverflightRegions ?? []).Append(incident.RegionId))
            if (controllers.GetValueOrDefault(region, _owners[region]) == defender &&
                _defenses.GetValueOrDefault((defender, region)) is { MissileDefenseSystems: > 0 } defense)
            {
                var level = scenario.GlobalCalibration ? AirSupport.MissileDefence(defender, incident.On.Year,
                    defense.MissileDefenseLevel, true) : defense.MissileDefenseLevel;
                if (level > 0) yield return new(region, InterceptionSource.MissileDefense, level, defense.MissileDefenseSystems);
            }
    }
}
