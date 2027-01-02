using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class CampaignCommand
{
    // Mixed cohorts only affect standing formations without an explicit service type.
    internal static double StandingQuality(DefenseState force)
    {
        var conscripts = force.EffectiveService?.Contains("conscript", StringComparison.OrdinalIgnoreCase) == true
            ? .60 : Math.Clamp((force.CommitmentMonths ?? 0) / 60d, 0, .45);
        return 1 - .28 * conscripts;
    }

    internal static string Stage(CampaignReview op, WarMandate? mandate, bool invaded)
    {
        if (op.StandDown != null || op.Posture == "Withdraw") return "Withdrawal";
        if (invaded) return "Defence";
        if (op.Talks != null || op.Phase == "Frozen") return "Containment";
        if (mandate?.Primary.Progress >= 85) return "Consolidation";
        if (mandate?.Exhaustion >= 70 || op.IdleDays >= 42) return "Reorganize";
        return op.Phase switch
        {
            "Transit" => "Transfer",
            "Combat" or "Deployed" => "Engagement",
            "Stalemate" => "Containment",
            _ => "Preparation"
        };
    }

    internal static double Outlook(WarObjective goal, double baseScore, CampaignReview? op,
        DefenseState? force, bool invaded)
    {
        var staff = force?.Command?.Headquarters ?? force?.Sustainment?.Officers ?? .5;
        var isolation = Math.Clamp(((op?.IdleDays ?? 0) - 14) / 76d, 0, 1);
        var grant = goal.Goal switch
        {
            "National survival" or "Defend territory" when invaded => 8,
            "Territorial control" or "Control passage" or CampaignAims.Annex or CampaignAims.Several or CampaignAims.Historic or
                CampaignAims.Partition or CampaignAims.Liberate => -isolation * 32 - (op?.RivalClaim == true ? 6 : 0),
            "Maritime dominance" => force == null || OverseasCalendar.Fleet(force) <= 0 ? -25 : 0,
            "Limited action" => 5 - isolation * 8,
            _ => -isolation * 15
        };
        return Math.Clamp(baseScore + grant * (.5 + .5 * staff), 0, 100);
    }

    internal static bool CanExpand(DisputeState war, DefenseState? force)
    {
        if (war.Initiator is { } actor && DeploymentAuthorization.Restricted(war, actor)) return false;
        if (force?.Deployment == null) return true;
        var plan = force.Deployment.Theatres.FirstOrDefault(t => t.War == ForcePlanning.Key(war));
        if (plan == null) return true;
        var width = 0d;
        foreach (var battle in war.Battles)
            if (battle.ClosedOn == null && !battle.Suspended && battle.Line != null &&
                WarEffort.Commands(war, battle, force.CountryId)) width += battle.Line.WidthKm;
        var needed = width * 12 + 1200;
        var free = plan.Allocated - plan.Waiting - plan.Travelling;
        return free >= needed && plan.Exhaustion < 75 && force.Stores?.Availability is not < .35;
    }

    internal static CommandCycle Review(DefenseState force, FormationFront[] fronts, SecurityState state, DateOnly date, int seed, SecurityDefinition? definition = null)
    {
        var old = force.Command;
        var id = force.CountryId;
        var priority = force.Orders?.Front is { } selected && fronts.Any(f => f.BattleId == selected) ? selected : null;
        var continuing = old?.Until > date && (priority == null || priority == old.Axis) &&
            fronts.Any(f => f.BattleId == old.Axis && f.Condition?.Isolation is not >= 10 &&
                (date.DayNumber - old.From.DayNumber < 14 || f.Condition is not
                    ({ Order.Failures: >= 2 } or { Ammunition: < .18 } or { Cohesion: < .35 })) &&
                (date.DayNumber - old.From.DayNumber < 28 || f.Condition is not { Delivery: < .25 })) &&
            !fronts.Any(f => f.BattleId != old.Axis && f.Urgency >= .9 && f.AidRequested > 0 && date.DayNumber - old.From.DayNumber >= 10);
        var instruction = force.Orders?.Doctrine;
        var issued = force.Orders?.DoctrineOrderedOn;
        var pending = instruction != null && instruction != old?.Doctrine && issued != null;
        if (continuing && !pending) return old!;
        var resources = force.Sustainment;
        var intel = (IntelligenceCalendar.Service(state, id)?.Quality ?? 40) / 100d;
        var practice = Math.Max(resources?.Lessons ?? 0, force.Practice);
        var staff = Math.Clamp(.28 * intel + .34 * force.Readiness / 100 + .28 * (resources?.Officers ?? .7) + .1 * practice, .1, 1);
        var command = Math.Clamp(.5 * (resources?.Officers ?? .6) + .4 * force.Readiness / 100 +
            .1 * (resources?.Training ?? 0), .1, 1);
        if (force.Council is { } council)
        {
            staff = Math.Clamp(.75 * staff + .0025 * council.Planning - .001 * council.Tension, .1, 1);
            command = Math.Clamp(.8 * command + .002 * council.Professionalism - .001 * council.Tension, .1, 1);
        }
        var capacity = resources?.Capacity;
        command *= 1 - .3 * (capacity?.Friction ?? 0);
        // Retrain from the date of the order. The age of the previous doctrine
        // does not represent training for a new one. Staff can finish training
        // during an operation without resetting its axis or execution window.
        var retraining = (int)(200 - 80 * practice - 60 * staff - 25 * (resources?.Lessons ?? 0));
        var trained = !pending || command >= .35 && date.DayNumber - issued!.Value.DayNumber >= retraining;
        if (continuing && !trained) return old!;
        var defensive = fronts.Any(f => f.Condition?.Isolation >= 10) && force.Reserves > 0 ||
            capacity is { GroundTraining: < .55 } && force.MobilizedPersonnel > 0;
        if (continuing)
            return defensive && instruction != "Defence in depth" ? old! :
                old! with { Doctrine = instruction!, DoctrineSince = date };
        var items = definition == null ? [] : EquipmentRoster.DetailedAt(definition, id, date, force)
            .Concat(EquipmentRoster.PurchasesAt(force, date)).ToArray();
        // DetailedAt has already debited permanent losses and pending repairs.
        int Count(EquipmentCategory category) => items.Where(e => e.Category == category)
            .Sum(e => e.Groups?.Sum(g => g.ReadyCount ?? g.Count) ?? e.Count ?? 0);
        var doctrine = FieldOperations.Doctrine(force, Count(EquipmentCategory.Tanks) + Count(EquipmentCategory.ArmoredVehicles),
            Count(EquipmentCategory.Artillery), Count(EquipmentCategory.Aircraft), force.ActivePersonnel ?? 0);
        if (instruction != null) doctrine = trained ? instruction : old?.Doctrine ?? doctrine;
        if (defensive) doctrine = "Defence in depth";
        var since = old?.DoctrineSince ?? old?.From ?? date;
        if (old != null && doctrine != old.Doctrine)
        {
            var started = doctrine == instruction ? issued ?? since : since;
            if (date.DayNumber - started.DayNumber < retraining || command < .35) doctrine = old.Doctrine;
            else since = date;
        }
        double Risk(FormationFront f)
        {
            var enemy = f.Contact / Math.Max(500d, f.Condition?.Committed ?? 0);
            return Math.Clamp(.14 * Math.Min(3, enemy) + .32 * (1 - (f.Condition?.Delivery ?? .75)) +
                .12 * (f.Condition?.Stress ?? 0) + .13 * (1 - command) + .1 * (1 - (resources?.ShellCoverage ?? 1)), 0, 1);
        }
        var experience = state.Disputes.Where(w => w.Involves(id) && w.WarSince != null && w.PeaceOn == null)
            .SelectMany(w => w.EarlierWars ?? []).Where(e => e.EndedOn < date && e.Chronicle?.ServiceDeaths > 0)
            .Sum(e => Math.Exp(-(date.DayNumber - e.EndedOn.DayNumber) / 3650d));
        practice = Math.Min(1, practice + .15 * Math.Min(2, experience));
        // Compare a relief effort, a fresh axis and continuing the current operation
        // using only information local commands have passed on.
        double Alternative(FormationFront f)
        {
            if (f.Condition is not { } line) return 0;
            var failed = Math.Min(4, line.Order?.Failures ?? 0);
            var held = line.Withdrawal != null || line.Isolation > 0;
            var relief = held ? 24 * f.Urgency : 0;
            var advance = 9 * (line.Cohesion - .5) + 6 * (line.Ammunition - .5) -
                5 * failed - 10 * line.Fatigue - 7 * line.Wear;
            var opportunity = line.Intelligence is { Confirmed: true, Blackout: false } seen ?
                8 * seen.Confidence * (1 - seen.Readiness) : 0;
            return staff * (held ? relief : advance + opportunity);
        }
        var ordered = fronts.OrderByDescending(f => f.BattleId == priority && f.Condition?.Isolation is not >= 10)
            .ThenByDescending(f => (f.Objective ? 40 : 0) + (f.Reinforce ? 18 : 0) + 10 * f.Effort + 32 * f.Urgency + Alternative(f) -
            (18 + 24 * practice + 14 * (resources?.Lessons ?? 0)) * Risk(f) + (1 - staff) * 15 * RandomEventCalendar.Sample(seed, date, id, f.BattleId))
            .ThenBy(f => f.BattleId, StringComparer.Ordinal).ToArray();
        var axis = ordered[0];
        var war = state.Disputes.FirstOrDefault(w => w.Involves(id) && w.Battles.Any(b => b.Id == axis.BattleId));
        var joint = war != null && (war.Members().Any(p => p.CountryId == id || p.Ally == id) || CampaignViability.Partners(war, id).Any());
        var overload = Math.Clamp((fronts.Length - 1) / (4 + 12 * staff), 0, 1);
        var delay = 1 + (int)(6 * (1 - staff) + 4 * (1 - command) + 4 * overload);
        var execute = date.AddDays(delay);
        // Allies work toward the same fortnightly window. A missed window costs time.
        if (joint && war?.WarSince is { } began)
            execute = execute.AddDays((14 - (execute.DayNumber - began.DayNumber) % 14) % 14);
        var diversion = staff >= .55 && ordered.Length > 1 && axis.Effort >= .45 && war != null
            ? SelectDiversion(war, axis, ordered.AsSpan(1), force.AirCampaign?.Contacts ?? [], date) : null;
        return new(date, date.AddDays(75 + (int)(45 * staff + 20 * overload - 30 * Math.Clamp(Risk(axis), 0, 1))), execute, axis.BattleId, diversion, doctrine,
            staff, command, Risk(axis), .25 + .10 * Risk(axis) + .05 * (1 - command), joint)
        { DoctrineSince = since };
    }

    // Staff may target a known opponent or a reported contingent on an
    // allied front. Do not give the planner access to the enemy roster.
    internal static string? SelectDiversion(DisputeState war, FormationFront axis, ReadOnlySpan<FormationFront> candidates,
        ImmutableArray<AirContact> contacts, DateOnly date)
    {
        if (!axis.Principal) return null;
        foreach (ref readonly var front in candidates)
        {
            if (front.Objective || front.BattleId == axis.BattleId || front.Flank != axis.Flank ||
                front.Condition is not { Delivery: > .5 }) continue;
            if (front.Opponent != axis.Opponent)
            {
                var reported = false;
                foreach (var contact in contacts)
                    if (contact.War == war.Id && contact.Region == front.RegionId && contact.Enemy == axis.Opponent &&
                        contact.Target is StrikeTarget.FieldArmy or StrikeTarget.Column or StrikeTarget.Assembly or StrikeTarget.Landing &&
                        AirCapabilities.Freshness(contact, date) >= .16)
                    {
                        reported = true;
                        break;
                    }
                if (!reported) continue;
            }
            foreach (var battle in war.Battles)
                if (battle.Id == front.BattleId && battle.ClosedOn == null && battle.CeasefireUntil == null &&
                    !battle.Suspended) return front.BattleId;
        }
        return null;
    }

    internal static double Coordination(CommandCycle plan, string battle, DateOnly day)
    {
        if (battle != plan.Axis || day < plan.Execute || day > plan.Until) return 0;
        var since = day.DayNumber - plan.Execute.DayNumber;
        return (since % 28 < 7 ? 1 : .25) * plan.Headquarters * plan.LocalCommand * (plan.Joint ? 1 : .65);
    }

    // A report may induce an order, but it takes real contact to draw
    // troops away. Either army can be an auxiliary on the second front.
    internal static double Feint(CommandCycle? plan, DisputeState war, BattleState axis, FieldForce left, FieldForce right,
        DateOnly date)
    {
        if (plan?.Diversion is not { } diversion || diversion == axis.Id) return 0;
        var strength = Coordination(plan, axis.Id, date);
        if (strength == 0) return 0;
        var a = axis.LocalParties?.SideA ?? war.SideA;
        var b = axis.LocalParties?.SideB ?? war.SideB;
        if (!Present(left, a, a) || !Present(right, b, b)) return 0;
        foreach (var battle in war.Battles)
        {
            if (battle.Id != diversion) continue;
            if (battle.ClosedOn != null || battle.CeasefireUntil != null || battle.Suspended ||
                battle.Line is not { } line || line.On < plan.From || date.DayNumber - line.On.DayNumber is < 1 or > 3 ||
                !line.FoughtOn(line.On)) return 0;
            return Present(line.Left, a, battle.LocalParties?.SideA ?? war.SideA) &&
                Present(line.Right, b, battle.LocalParties?.SideB ?? war.SideB) ? 3 * strength : 0;
        }
        return 0;

        static bool Present(FieldForce side, string country, string principal)
        {
            if (side.Engaged == 0) return false;
            if (side.Report == null) return country == principal;
            foreach (var unit in side.Report.Units)
                if (unit.Country == country && unit.Present > 0) return true;
            return false;
        }
    }
}
