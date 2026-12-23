using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class ReliefPlanning
{
    internal static double Pressure(FieldForce own, int enemy, double retreat, double warning)
    {
        var ratio = Math.Clamp(enemy / Math.Max(1d, own.Engaged) - .8, 0, 1);
        return Math.Clamp(.38 * ratio + .30 * Math.Clamp(retreat * 5, 0, 1) + .21 * own.Fatigue +
            .16 * own.Stress + .24 * warning + (own.Isolation > 0 ? .25 : 0), 0, 1);
    }

    // Only participants with an existing mandate may respond. Divide one shortfall
    // among eligible partners before their national budgets and regional cap apply.
    internal static IEnumerable<FormationFront> Request(IEnumerable<FormationFront> source,
        IReadOnlyDictionary<string, DefenseState> forces, SecurityState security, DateOnly date)
    {
        var intel = (security.Intelligence ?? []).ToDictionary(i => i.CountryId);
        foreach (var group in source.GroupBy(f => (f.BattleId, f.Flank)))
        {
            var members = group.ToArray();
            var first = members[0];
            if (first.Condition is not { } own || first.Limited || !first.Reinforce)
            {
                foreach (var f in members) yield return f;
                continue;
            }
            var need = Math.Max(0, first.Contact * 1.15 - own.Engaged - (own.Committed - own.Engaged) * .55 -
                (own.Report?.Units.Sum(u => u.Incoming) ?? 0));
            var principal = members.FirstOrDefault(x => x.Principal).CountryId;
            var allies = members.Where(f => !f.Principal && forces.GetValueOrDefault(f.CountryId)
                is { ActivePersonnel: > 0, Governance.CanAuthorize: not false } or { ActivePersonnel: > 0, Governance: null }).ToArray();
            var pool = allies.Sum(f => (double)(forces[f.CountryId].ActivePersonnel ?? 0));
            foreach (var f in members)
            {
                var warning = intel.GetValueOrDefault(f.CountryId)?.Reports
                    .Where(r => r.Subject == f.Opponent && r.On <= date && r.On >= date.AddDays(-10) &&
                        (r.Concerned == f.CountryId || r.Treaty != null))
                    .Select(r => r.Confidence / 100d).DefaultIfEmpty().Max() ?? 0;
                var pressure = Pressure(own, first.Contact, first.Retreat, warning);
                var request = principal != null && allies.Contains(f) && pool > 0 && pressure >= .28
                    ? (int)Math.Floor(Math.Min(.035, need / pool) * (forces[f.CountryId].ActivePersonnel ?? 0)) : 0;
                yield return f with { Urgency = pressure, AidRequested = request };
            }
        }
    }

    internal static bool Dispatch(FormationFront f, int gap, double target)
    {
        if (!f.Reinforce || f.Condition is not { Routes: > 0, Isolation: 0, Delivery: >= .3 } side) return false;
        var urgent = f.Urgency >= .42 || f.AidRequested > 0;
        var threshold = Math.Max(urgent ? 1 : 35, target * (urgent ? .005 :
            (.065 - .035 * f.Effort) * (1 + side.Congestion) * (1 - f.Urgency)));
        return gap >= threshold && (side.Rest == 0 || urgent || side.Fatigue >= .65);
    }
}
