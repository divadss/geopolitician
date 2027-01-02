using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class CampaignObservations
{
    // Sample the same observations available to headquarters. No access to opposing ledgers.
    internal static CampaignRecord Close(DisputeState war, WarMandate m, StaffReport report, CountryState? country)
    {
        var on = report.On;
        var previous = m.Review;
        var last = previous?.Current;
        int committed = 0, engaged = 0, fronts = 0, cut = 0, enemy = 0, relief = 0, worn = 0, errors = 0;
        double delivery = 0, readiness = 0, equipment = 0, trust = 0;
        DateOnly? seen = null;
        foreach (var b in war.Battles)
        {
            if (b.Line is not {} line || line.On != on) continue;
            var left = m.Side == (b.LocalParties?.SideA ?? war.SideA);
            if (!left && m.Side != (b.LocalParties?.SideB ?? war.SideB)) continue;
            var f = left ? line.Left : line.Right;
            var own = 0;
            if (f.Report is {} r)
            {
                foreach (var u in r.Units)
                    if (u.Country == m.Country) { own += u.Present; relief += u.Incoming; }
                foreach (var lot in r.Lots)
                    if (lot.Country == m.Country) worn += lot.Unserviceable;
            }
            if (own == 0 && m.Side == m.Country && !(f.Report?.Units.Length > 0)) own = f.Committed;
            if (own <= 0) continue;
            fronts++;
            if (f.Isolation > 0) cut++;
            committed += own;
            engaged += (int)Math.Round(own * Math.Min(1, f.Engaged / (double)Math.Max(1, f.Committed)));
            delivery += own * f.Delivery;
            readiness += own * Math.Clamp(.45 * (1 - f.Fatigue) + .35 * f.Ammunition + .2 * f.Cohesion, 0, 1);
            equipment += own * f.Equipment;
            if (f.Intelligence is not { } intel) continue;
            errors += intel.Errors;
            if (intel.Blackout || intel.Confidence <= 0 || on.DayNumber - intel.Seen.DayNumber > 14) continue;
            if (seen == null || intel.Seen > seen) seen = intel.Seen;
            enemy += intel.Strength;
            trust += own * intel.Confidence * intel.Reliability;
        }
        int Percent(double n) => (int)Math.Clamp(Math.Round(100 * n / Math.Max(1, committed)), 0, 100);
        var stalled = previous == null || last!.Progress + .001 < m.Primary.Progress ||
            report.Advances > m.Briefing?.Advances ? on : previous.StalledSince ?? on;
        var issued = m.Issued ?? previous?.Issued ?? m.Joined;
        var observation = new CampaignObservation(on, committed, engaged, Percent(delivery), Percent(readiness),
            Percent(equipment), report.Reported, m.Primary.Progress, "normal", "normal", fronts, cut, enemy,
            seen, Percent(trust), errors, report.ConfirmedOn == on ? report.Confirmed - (m.Briefing?.Reported ?? 0) : 0,
            (int)Math.Round(m.Secondary.Progress), m.CostUsd, relief, worn);
        var clear = previous?.ClearSince;
        if (m.Limits is {} limits)
        {
            var (action, reason) = Decide(m with { Briefing = report }, limits, observation, country,
                war, issued, stalled);
            var active = last?.Reason switch
            {
                "first" => limits.Directive?.First, "second" => limits.Directive?.Second, _ => null
            };
            if (active != null && previous?.Issued == issued &&
                (reason == "normal" || reason == "second" && last!.Reason == "first"))
            {
                clear ??= on;
                if (on.DayNumber - clear.Value.DayNumber < active.ResumeDays)
                    (action, reason) = (last!.Action, last.Reason);
                else clear = null;
            }
            else clear = null;
            observation = observation with { Action = action, Reason = reason };
        }
        var history = previous?.History ?? [];
        if (history.Length == 0 || on.DayNumber - history[^1].On.DayNumber >= 30)
            history = (history.Length < 36 ? history : history.RemoveAt(0)).Add(observation);
        var decisions = previous?.Decisions ?? [];
        if (last == null || observation.Action != last.Action || observation.Reason != last.Reason ||
            previous?.Issued != issued || report.Assessment != null)
            decisions = (decisions.Length < 32 ? decisions : decisions.RemoveAt(0))
                .Add(new(on, observation.Action, report.Assessment ?? observation.Reason, m.Primary.Region));
        return new(issued, clear, stalled, observation, history, decisions);
    }

    private static (string Action, string Reason) Decide(WarMandate m, CampaignLimits limits,
        CampaignObservation o, CountryState? government, DisputeState war, DateOnly issued, DateOnly stalled)
    {
        if (limits.Directive?.Aim == "defence") return ("defend", "mandate");
        if (limits.Reached(m)) return (limits.Response, "ceiling");
        if (limits.Directive is not {} d) return ("normal", "normal");
        var days = o.On.DayNumber - m.Joined.DayNumber;
        if (d.Days > 0 && days >= d.Days) return (limits.Response, "duration");
        if (d.Debt > 0 && government?.Development?.Observation is { NominalOutputUsd: > 0 } g &&
            100 * g.DebtUsd >= d.Debt * 12 * g.NominalOutputUsd) return (limits.Response, "debt");
        if (d.DelegatedDays > 0 && o.On.DayNumber - issued.DayNumber >= d.DelegatedDays)
            return ("defend", "expired");
        if (d.Acceptable > 0 && m.Primary.Progress >= d.Acceptable) return ("talks", "acceptable");
        if ((d.First != null || d.Second != null) && o.Fronts > 0 &&
            o.On.DayNumber - m.Briefing!.ConfirmedOn.DayNumber >= 14) return ("defend", "blind");
        bool Test(string metric, int n) => metric switch
        {
            "losses" => o.Losses >= n, "duration" => days >= n, "support" => m.Support <= n,
            "supply" => o.Fronts > 0 && o.Supply <= n, "readiness" => o.Fronts > 0 && o.Readiness <= n,
            "progress" => m.Primary.Progress >= n, "exhaustion" => m.Exhaustion >= n,
            "stalled" => o.On.DayNumber - stalled.DayNumber >= n,
            "cost" => m.Entry.Output > 0 && o.CostUsd >= .12 * n * m.Entry.Output,
            "opponents" => 1 + war.Members().Count(p => p.Ally != m.Side && p.On <= o.On) >= n,
            _ => false
        };
        bool Match(CampaignRule rule)
        {
            var first = Test(rule.Metric, rule.Value);
            return rule.Also == null ? first : rule.Either ? first || Test(rule.Also, rule.Threshold) :
                first && Test(rule.Also, rule.Threshold);
        }
        if (d.First is {} a && Match(a)) return (a.Action, "first");
        if (d.Second is {} b && Match(b)) return (b.Action, "second");
        return ("normal", "normal");
    }
}
