using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class CampaignCommand
{
    // Mixed cohorts only affect standing formations without an explicit service type.
    internal static double StandingQuality(DefenseState force)
    {
        var conscripts = force.ServiceSystem?.Contains("conscript", StringComparison.OrdinalIgnoreCase) == true
            ? .60 : Math.Clamp((force.CommitmentMonths ?? 0) / 60d, 0, .45);
        return 1 - .28 * conscripts;
    }

    internal static CommandCycle Review(DefenseState force, FormationFront[] fronts, SecurityState state, DateOnly date, int seed, SecurityDefinition? definition = null)
    {
        var old = force.Command;
        var id = force.CountryId;
        if (old?.Until > date && fronts.Any(f => f.BattleId == old.Axis && f.Condition?.Isolation is not >= 10))
            return old;
        var resources = force.Sustainment;
        var intel = (state.Intelligence?.FirstOrDefault(s => s.CountryId == id)?.Quality ?? 40) / 100d;
        var practice = resources?.Lessons ?? 0;
        var staff = Math.Clamp(.28 * intel + .34 * force.Readiness / 100 + .28 * (resources?.Officers ?? .7) + .1 * practice, .1, 1);
        var command = Math.Clamp(.5 * (resources?.Officers ?? .6) + .4 * force.Readiness / 100 +
            .1 * (resources?.Training ?? 0), .1, 1);
        var items = definition == null ? [] : EquipmentRoster.DetailedAt(definition, id, date, force)
            .Concat(EquipmentRoster.PurchasesAt(force, date)).ToArray();
        // DetailedAt has already debited permanent losses and pending repairs.
        int Count(EquipmentCategory category) => items.Where(e => e.Category == category)
            .Sum(e => e.Groups?.Sum(g => g.ReadyCount ?? g.Count) ?? e.Count ?? 0);
        var doctrine = FieldOperations.Doctrine(force, Count(EquipmentCategory.Tanks) + Count(EquipmentCategory.ArmoredVehicles),
            Count(EquipmentCategory.Artillery), Count(EquipmentCategory.Aircraft), force.ActivePersonnel ?? 0);
        if (fronts.Any(f => f.Condition?.Isolation >= 10) && force.Reserves > 0) doctrine = "Defence in depth";
        var retraining = (int)(200 - 80 * practice - 60 * staff);
        var since = old?.DoctrineSince ?? old?.From ?? date;
        if (old != null && doctrine != old.Doctrine)
        {
            if (date < since.AddDays(retraining) || command < .35) doctrine = old.Doctrine;
            else since = date;
        }
        double Risk(FormationFront f)
        {
            var enemy = f.Contact / Math.Max(500d, f.Condition?.Committed ?? 0);
            return Math.Clamp(.14 * Math.Min(3, enemy) + .32 * (1 - (f.Condition?.Delivery ?? .75)) +
                .12 * (f.Condition?.Stress ?? 0) + .13 * (1 - command) + .1 * (1 - (resources?.ShellCoverage ?? 1)), 0, 1);
        }
        var ordered = fronts.OrderByDescending(f => (f.Objective ? 40 : 0) + (f.Reinforce ? 18 : 0) + 10 * f.Effort -
            (18 + 24 * practice) * Risk(f) + (1 - staff) * 15 * RandomEventCalendar.Sample(seed, date, id, f.BattleId))
            .ThenBy(f => f.BattleId, StringComparer.Ordinal).ToArray();
        var axis = ordered[0];
        var war = state.Disputes.FirstOrDefault(w => w.Involves(id) && w.Battles.Any(b => b.Id == axis.BattleId));
        var joint = war != null && war.Members().Any(p => p.CountryId == id || p.Ally == id);
        var delay = 1 + (int)(6 * (1 - staff) + 4 * (1 - command));
        var execute = date.AddDays(delay);
        // Allies work toward the same fortnightly window. A missed window costs time.
        if (joint && war?.WarSince is { } began)
            execute = execute.AddDays((14 - (execute.DayNumber - began.DayNumber) % 14) % 14);
        var diversion = staff >= .55 && ordered.Length > 1 && axis.Effort >= .45
            ? ordered.Skip(1).FirstOrDefault(f => !f.Objective && f.Condition?.Delivery > .5).BattleId : null;
        return new(date, date.AddDays(75 + (int)(45 * staff)), execute, axis.BattleId, diversion, doctrine,
            staff, command, Risk(axis), .25 + .10 * Risk(axis) + .05 * (1 - command), joint)
        { DoctrineSince = since };
    }

    internal static double Coordination(CommandCycle plan, string battle, DateOnly day)
    {
        if (battle != plan.Axis || day < plan.Execute || day > plan.Until) return 0;
        var since = day.DayNumber - plan.Execute.DayNumber;
        return (since % 28 < 7 ? 1 : .25) * plan.Headquarters * plan.LocalCommand * (plan.Joint ? 1 : .65);
    }
}
