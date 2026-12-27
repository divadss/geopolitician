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
    internal static Dictionary<string, FormationFront[]> Request(ArraySegment<FormationFront>[] requests,
        IReadOnlyDictionary<string, DefenseState> forces, SecurityState security, DateOnly date)
    {
        // A wide coalition can submit tens of thousands of requests per day.
        // Group their positions instead of copying whole fronts twice. Keep
        // first-seen order both within each flank and across national plans.
        var sides = new Dictionary<(string, ConflictSide), List<(int Row, int Slot)>>();
        var remaining = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var row = 0; row < requests.Length; row++)
            for (var slot = 0; slot < requests[row].Count; slot++)
            {
                ref readonly var front = ref requests[row].AsSpan()[slot];
                // A disarmed principal can still request help. Keep its
                // diplomatic seat, but never task an ally with no troops.
                if (!front.Principal && forces.GetValueOrDefault(front.CountryId)?.ActivePersonnel == 0) continue;
                var key = (front.BattleId, front.Flank);
                if (!sides.TryGetValue(key, out var positions)) sides[key] = positions = [];
                positions.Add((row, slot));
                remaining[front.CountryId] = remaining.GetValueOrDefault(front.CountryId) + 1;
            }
        var fronts = new Dictionary<string, FormationFront[]>(remaining.Count, StringComparer.Ordinal);
        void Allocate(in FormationFront front)
        {
            var country = front.CountryId;
            var left = remaining[country];
            if (!fronts.TryGetValue(country, out var entries)) fronts[country] = entries = new FormationFront[left];
            entries[entries.Length - left] = front;
            remaining[country] = left - 1;
        }

        var intel = (security.Intelligence ?? []).ToDictionary(i => i.CountryId);
        var warnings = new Dictionary<(string, string?), double>();
        double Warning(string country, string? opponent)
        {
            if (warnings.TryGetValue((country, opponent), out var known)) return known;
            double? best = null;
            if (intel.TryGetValue(country, out var service))
                foreach (var r in service.Reports)
                    if (r.Subject == opponent && date.DayNumber - r.On.DayNumber is >= 0 and <= 10 &&
                        (r.Concerned == country || r.Treaty != null))
                        best = Math.Max(best ?? double.NegativeInfinity, r.Confidence / 100d);
            return warnings[(country, opponent)] = best ?? 0;
        }
        bool Ally(in FormationFront f) => !f.Principal && forces.GetValueOrDefault(f.CountryId)
            is { ActivePersonnel: > 0, Governance.CanAuthorize: not false } or { ActivePersonnel: > 0, Governance: null };
        foreach (var group in sides.Values)
        {
            ref readonly var first = ref requests[group[0].Row].AsSpan()[group[0].Slot];
            if (first.Condition is not { } own || first.Limited || !first.Reinforce)
            {
                foreach (var (row, slot) in group) Allocate(requests[row][slot]);
                continue;
            }
            // Count the same near-term arrivals as the national plan. A
            // blocked march or a distant convoy cannot close today's gap.
            var incoming = own.Report?.Units.Sum(u =>
                u.Days is > 0 and <= DeploymentLogistics.ReinforcementHorizon ? u.Incoming : 0) ?? 0;
            var need = Math.Max(0, first.Contact * 1.15 - own.Engaged - (own.Committed - own.Engaged) * .55 - incoming);
            var principal = false;
            var pool = 0d;
            foreach (var (row, slot) in group)
            {
                ref readonly var member = ref requests[row].AsSpan()[slot];
                principal |= member.Principal;
                if (Ally(member)) pool += forces[member.CountryId].ActivePersonnel ?? 0;
            }
            foreach (var (row, slot) in group)
            {
                ref readonly var f = ref requests[row].AsSpan()[slot];
                var pressure = Pressure(own, first.Contact, first.Retreat, Warning(f.CountryId, f.Opponent));
                var request = principal && pool > 0 && pressure >= .28 && Ally(f)
                    ? (int)Math.Floor(Math.Min(.035, need / pool) * (forces[f.CountryId].ActivePersonnel ?? 0)) : 0;
                Allocate(f with { Urgency = pressure, AidRequested = request });
            }
        }
        return fronts;
    }

    internal static bool Assemble(FormationFront f, int gap, double target, CampaignOrder? order)
    {
        if (!f.Reinforce || !f.Principal || !f.MayEnter || f.Limited || f.ActiveDays != 0 || f.Condition != null ||
            order is not { Phase: "Assemble" or "Combat", Shortfall: > 0 }) return false;
        // Use the ordinary dispatch threshold, capped at half of a small command.
        return gap > 0 && gap >= Math.Max(Math.Min(35, target * .5), target * (.065 - .035 * f.Effort));
    }

    internal static bool Urgent(FormationFront f) => f.Urgency >= .42 || f.AidRequested > 0;

    internal static bool Dispatch(FormationFront f, int gap, double target)
    {
        if (!f.Reinforce || f.Condition is not { Routes: > 0, Isolation: 0, Delivery: >= .3 } side) return false;
        var urgent = Urgent(f);
        var threshold = Math.Max(urgent ? 1 : 35, target * (urgent ? .005 :
            (.065 - .035 * f.Effort) * (1 + side.Congestion) * (1 - f.Urgency)));
        return gap >= threshold && (side.Rest == 0 || urgent || side.Fatigue >= .65);
    }
}
