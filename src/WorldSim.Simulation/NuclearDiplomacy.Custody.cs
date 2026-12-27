using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class NuclearDiplomacy
{
    // A broad breakdown in domestic military logistics can leave part of the
    // reserve unaccounted for. There is no map of nuclear storage facilities.
    // Review national custody once per episode, regardless of the number of raids.
    internal static NuclearDoctrine Custody(NuclearDoctrine prior, DateOnly date, bool disruption,
        bool authorityAtRisk, double draw)
    {
        if (!disruption || prior.Available == 0 ||
            prior.SafetyReview is { } reviewed && date.DayNumber - reviewed.DayNumber < 90) return prior;
        if (authorityAtRisk && draw < .08)
            return prior with { Reserve = prior.Reserve - 1, Lost = prior.Lost + 1, SafetyReview = date };
        if (draw < (authorityAtRisk ? .5 : .12))
            return prior with { Sealed = prior.Sealed + 1, SafetyReview = date };
        return prior with { SafetyReview = date };
    }

    internal SecurityState ReviewCustody(SecurityState state, IReadOnlyDictionary<string, CountryState> governments,
        DateOnly date, ImmutableArray<WorldEvent>.Builder events)
    {
        if (state.NuclearAffairs is not { } affairs || !scenario.GlobalCalibration) return state;
        var raids = StrategicIncidentCalendar.On(state.StrategicHistory, date);
        if (raids.IsEmpty) return state;
        foreach (var raid in raids)
        {
            if (raid.Mission is not { Hits: > 0, Contact: { Underway: false, Target: StrikeTarget.Depot or StrikeTarget.Pier } } mission ||
                mission.Supplies.Rounds.Tons <= 0) continue;
            var id = mission.Contact.Enemy;
            if (id == raid.Incident.CountryId ||
                !affairs.Countries.TryGetValue(id, out var position) ||
                position.Doctrine is not { Available: > 0 } previous ||
                !governments.TryGetValue(id, out var government)) continue;
            var region = raid.Incident.RegionId;
            var home = state.SovereignAt(region, date) is { } owner ? owner == id :
                _countries[id].Regions.Any(r => r.Id == region);
            if (!home) continue;
            var next = Custody(previous, date, home, CivicContinuity.AuthorityAtRisk(government),
                Roll(id, "reserve safety", date));
            if (ReferenceEquals(previous, next)) continue;
            affairs = affairs with { Countries = affairs.Countries.SetItem(id, position with { Doctrine = next }) };
            if (next.Available == previous.Available) continue;
            var key = FormattableString.Invariant($"{date:yyyyMMdd}/nuclear_custody/{id}");
            var result = next.Lost > previous.Lost ? "Reserve loss confirmed" : "Reserve isolated";
            const string reason = "Disruption of domestic logistics";
            events.Add(new(key, "nuclear_custody", date, id, null, result, reason, raid.EventId));
            affairs = affairs with { Minutes = Record(affairs.Minutes, new(key, date, id, null, null, result, reason)) };
        }
        return ReferenceEquals(state.NuclearAffairs, affairs) ? state : state with { NuclearAffairs = affairs };
    }
}
