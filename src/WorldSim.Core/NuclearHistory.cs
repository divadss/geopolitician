namespace WorldSim.Core;

// One audit entry per published attempt, in both the world and the laboratory.
// A warning, a diplomatic consultation or an unverified bulletin is not an attack.
public readonly record struct NuclearOutcome(string Actor, bool Confirmed, int Stopped, bool Breach)
{
    public static IEnumerable<NuclearOutcome> On(SecurityState state, DateOnly date)
    {
        if (state.NuclearAffairs?.Reports is { } reports)
            for (var i = reports.Length - 1; i >= 0 && reports[i].On >= date; i--)
            {
                var report = reports[i];
                if (report.On != date) continue;
                if (report.Action is { } action)
                    yield return new(action.Actor, action.Reached > 0, action.Stopped, action.Breach);
                else if (report.UsedBy is { } actor)
                    yield return new(actor, true, 0, false);
            }
        if (state.StrategicHistory is not { } records) yield break;
        for (var i = records.Length - 1; i >= 0 && records[i].Incident.On >= date; i--)
        {
            var record = records[i];
            if (record.Incident.Kind == StrategicIncidentKind.NuclearUse && record.Incident.On == date)
                yield return new(record.Incident.CountryId, record.MissileFlight is not { Reached: 0 },
                    record.MissileFlight?.Intercepted ?? 0, false);
        }
    }
}
