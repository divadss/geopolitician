using WorldSim.Core;

namespace WorldSim.Simulation;

// The area is an administrative region. Combat is a reason for precaution,
// never a hit on a specific facility. All probabilities use independent streams.
internal static class PlantSafetyCalendar
{
    internal readonly record struct Exposure(bool War, bool Fighting, bool Strike, bool Blast,
        string? Controller, bool Protected);

    internal static Exposure Inspect(SecurityState? security, string owner, string region, DateOnly month)
    {
        if (security == null) return default;
        var end = month.AddMonths(1);
        var occupation = security.Occupations?.FirstOrDefault(o => o.RegionId == region && !o.Disrupted &&
            o.Since < end && o.CanNegotiate(security) && o.Controller != owner);
        var war = false;
        var fighting = false;
        foreach (var dispute in security.Disputes)
        {
            if (dispute.WarSince is not { } since || since >= end || dispute.PeaceOn < month) continue;
            if (dispute.SideA == owner || dispute.SideB == owner) war = true;
            foreach (var battle in dispute.Battles)
                if (battle.RegionId == region && battle.OpenedOn < end && !battle.Suspended &&
                    !(battle.ClosedOn < month) && !(battle.CeasefireUntil >= end)) fighting = true;
        }
        foreach (var civil in security.CivilConflicts ?? [])
            if (civil.ResolvedOn == null && civil.Phase is CivilTransition.CivilWar or CivilTransition.Uprising &&
                civil.Regions.Any(r => r.RegionId == region && r.Intensity >= 15)) fighting = true;
        var impact = security.CivilianImpacts?.FirstOrDefault(i => i.RegionId == region);
        var strike = false;
        var blast = false;
        foreach (var report in impact?.Reports ?? [])
        {
            if (report.On < month || report.On >= end) continue;
            if (report.Source == "nuclear") blast = true;
            if (report.Source is "air" or "sea" or "missile") strike = true;
        }
        blast |= security.NuclearAffairs?.Emergencies.Any(e => e.RegionId == region && e.On >= month &&
            e.On < end && e.Aftermath?.CapitalLossThisMonth > 0) == true;
        var protection = security.Defense.FirstOrDefault(d => d.CountryId == owner)?.Council?.Orders.Protection == "infrastructure";
        return new(war, fighting, strike, blast, occupation?.Controller, protection);
    }

    internal static NuclearStation Review(NuclearStation site, DateOnly month, Exposure exposure,
        double staffing, double expertise, double finance, double disruption, bool maintenance,
        long population, double routine, double incident, double severity, double leakage,
        Action<PowerMarket.PlantMonth>? observe = null)
    {
        var old = site.Safety;
        // Final records remain available after decommissioning without an operating staff.
        if (site.Capacity <= 0 && site.RecoveryMonths == 0 && old != null)
            return site with
            {
                Output = 0,
                Safety = old with
                {
                    Condition = old.Condition == "destroyed" ? "destroyed" : "retired",
                    Release = 0,
                    Staffing = 0,
                    Shutdown = false,
                    Controller = null,
                    ProtectedZone = false
                }
            };
        var date = month.AddMonths(1);
        var year = month.Year - (int)Math.Floor(site.Age);
        var generation = old?.Generation ?? (year < 1975 ? 1 : year < 2000 ? 2 : 3);
        var occupied = exposure.Controller != null;
        var danger = exposure.Fighting || exposure.Strike || exposure.Blast;
        var guard = exposure.Protected || old?.ProtectedZone == true;
        var available = Math.Clamp(staffing * (1 - (exposure.War ? .06 : 0) - (occupied ? .24 : 0)
            - (danger ? .22 : 0) - .15 * Math.Min(1, disruption)) + (guard ? .05 : 0), 0, 1);
        var standards = Math.Clamp(.11 * generation + .4 * expertise + .22 * finance +
            (guard ? .1 : 0) + (old?.Inspected >= date.AddMonths(-12) ? .06 : 0), 0, 1);
        var shutdown = danger || occupied || disruption >= .45 || available < .2;
        var inspect = !danger && available >= .2 && disruption < .45 &&
            (old?.Shutdown == true && !occupied || old?.ProtectedZone == true && !(old.Inspected > date.AddMonths(-6)) ||
             site.RecoveryMonths == 1);
        var zone = danger || occupied || shutdown || site.RecoveryMonths > 1;
        var damage = old?.WarDamage ?? 0;
        var destroyed = old?.Condition == "destroyed";
        var next = PowerMarket.ReviewStation(site, available, finance, disruption, maintenance || shutdown, routine, population,
            standards, generation, observe);
        var routineAccident = next.RecoveryMonths == 36 && site.RecoveryMonths == 0;
        var accident = routineAccident;
        var release = 0d;
        var kind = "";
        if (!destroyed && site.Capacity > 0)
        {
            var pressure = exposure.Blast ? 1 : (exposure.Strike ? .065 : 0) + (exposure.Fighting ? .08 : 0)
                + (occupied ? .012 : 0);
            var hit = exposure.Blast || incident < pressure * (1 - .5 * standards) * (guard ? .6 : 1);
            if (hit)
            {
                var increment = (exposure.Blast ? .58 : .09) + severity * severity * (exposure.Blast ? .65 : .55)
                    * (1 - .3 * standards);
                damage = Math.Min(1, damage + increment);
                destroyed = damage >= 1;
                // Repeated damage during one unresolved accident prolongs recovery.
                // Only an escalation to destruction starts a distinct emergency.
                var ongoing = old?.Condition == "serious" && site.RecoveryMonths > 0;
                if (ongoing && !destroyed)
                    next = next with { RecoveryMonths = Math.Min(36, next.RecoveryMonths + 6) };
                accident |= destroyed || !ongoing && damage >= .45;
                kind = "damage";
            }
            else if (!shutdown) damage = Math.Max(0, damage - .055 * available * finance);
            if (accident)
            {
                kind = destroyed ? "destroyed" : "accident";
                // The civilian severity draw is independent of the war damage ledger.
                var scale = routineAccident ? Math.Max(damage, severity * severity) : damage;
                var chance = (destroyed ? .85 : .22 + .36 * scale) * (1 - .5 * standards);
                if (leakage < chance) release = Math.Clamp(.22 + .55 * scale + .16 * (1 - available), 0, 1);
                var shelter = (long)Math.Min(.04 * population, site.Capacity * 12000);
                next = next with
                {
                    RecoveryMonths = destroyed ? 120 : 36,
                    Evacuated = Math.Max(next.Evacuated, shelter),
                    Capacity = destroyed ? 0 : next.Capacity
                };
            }
            else if (hit) next = next with { RecoveryMonths = Math.Max(3, next.RecoveryMonths) };
            if (damage >= .45 && !destroyed && next.RecoveryMonths == 0) next = next with { RecoveryMonths = 1 };
        }
        if (next.Evacuated > 0 && !accident &&
            !(old?.History.LastOrDefault(h => h.Kind is "accident" or "destroyed")?.Release > 0))
            next = next with { Evacuated = 0 };
        var condition = destroyed ? "destroyed" : damage >= .45 || next.RecoveryMonths > 3 ||
            old?.Condition == "serious" && next.RecoveryMonths > 0 ? "serious" :
            damage > 0 || next.RecoveryMonths > 0 ? "minor" : "normal";
        zone |= next.RecoveryMonths > 0;
        var history = old?.History ?? [];
        if (kind == "")
        {
            if (occupied && old?.Controller != exposure.Controller) kind = "occupation";
            else if (shutdown && old?.Shutdown != true && !destroyed) kind = "shutdown";
            else if (old?.Controller != null && !occupied) kind = "withdrawal";
            else if (inspect && old?.ProtectedZone == true) kind = "inspection";
        }
        if (kind != "") history = [.. history.TakeLast(31),
            new(date, kind, condition, damage, release, next.Evacuated, exposure.Controller)];
        return next with
        {
            Output = shutdown || destroyed ? 0 : next.Output * (1 - damage),
            Refuelling = !shutdown && next.Refuelling,
            Safety = new(generation, standards, available, damage, condition, exposure.Controller, zone,
                shutdown, inspect ? date : old?.Inspected, release, history)
        };
    }
}
