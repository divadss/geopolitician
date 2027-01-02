using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class FieldOperations
{
    // One operational staff per local belligerent and front, subject to the
    // national campaign decision. Only yesterday's contact is observable.
    private FieldForce Direct(DisputeState war, BattleState battle, FieldForce own, DefenseState? force,
        DefenseState? opponent, bool left, bool home, DateOnly date)
    {
        if (force == null || own.Committed == 0) return own;
        var last = left ? battle.Line?.Left : battle.Line?.Right;
        var other = left ? battle.Line?.Right : battle.Line?.Left;
        var share = left ? battle.Line?.ControlA : battle.Line?.ControlB;
        var member = WarStrategyCalendar.Mandate(war.Chronicle?.Strategy, force.CountryId, active: true);
        var limit = member?.Limits;
        var reaction = CampaignPolicy.Reaction(member);
        var restricted = reaction != null;
        var recover = reaction == "recover" && !home;
        var defend = !home && (reaction is "defend" or "talks" ||
            member != null && CampaignPolicy.Outside(member, battle.RegionId) ||
            limit?.Scope == "objective" && member?.Primary.Region is { } goal && goal != battle.RegionId);
        if (home) restricted = false;
        var command = force.Command;
        var active = Math.Max(force.Operations?.Orders.Length ?? 0, war.Battles.Count(b => b.ClosedOn == null && !b.Suspended));
        var overload = Unit((active - 1) / (3 + 9 * (command?.Headquarters ?? .5)));
        var staff = Unit(.38 * (command?.LocalCommand ?? .5) + .29 * (force.Sustainment?.Officers ?? .6) +
            .18 * own.Experience + .15 * force.Practice - .22 * overload);
        var intel = Observe(battle, own, last?.Intelligence, other, opponent, date, force.CountryId, staff,
            command?.Joint == true);
        var previous = last?.Order;
        var order = previous;
        if (previous == null || date >= previous.Review || previous.Restricted != (defend || restricted) ||
            own.Isolation == 1 || previous.Restricted && (previous.Mission == "Recover") != (recover && !defend) || previous.Restricted && (previous.Mission == "Defend") != defend)
        {
            var progress = (share ?? 0) - (previous?.Baseline ?? 0);
            var failures = previous?.Mission is "Advance" or "Counter" && progress < .004
                ? Math.Min(8, previous.Failures + 1) : Math.Max(0, (previous?.Failures ?? 0) - (progress > .01 ? 2 : 0));
            var friction = Unit((member?.PoliticalStrain ?? 0) / 140 + (restricted && !home ? .3 : 0) +
                .12 * failures + .15 * overload);
            var lag = 1 + (int)(3 * (1 - staff) + 2 * overload + 2 * friction + (intel.Blackout ? 4 : 0));
            var days = 6 + (int)(8 * (1 - staff) + 6 * overload + 5 * friction);
            var exhausted = own.Fatigue > .77 || own.Delivery < .24 || own.Ammunition < .18;
            var vulnerable = intel.Confirmed && intel.Confidence > .45 &&
                (intel.Supply < .34 || intel.Strength < own.Engaged * .65 || intel.Readiness < .27);
            var next = defend ? "Defend" : recover ? "Recover" : restricted ? "Contain" : exhausted ? "Recover" :
                home ? vulnerable && share < .95 ? "Counter" : "Defend" :
                intel.Alert && !vulnerable ? "Secure" : previous?.Next ?? "Prepare";
            if (!home && !defend && !restricted && failures >= 2 && previous?.Mission == "Advance") next = "Reform";
            var follow = next switch
            {
                "Prepare" or "Secure" => "Advance",
                "Advance" when progress > .01 && own.Fatigue < .5 => "Advance",
                "Advance" or "Counter" => "Secure",
                _ => "Prepare"
            };
            var axis = previous == null || failures >= 2
                ? Draw(battle.Id, date, "axis-" + force.CountryId) : previous.Focus;
            order = new(next, follow, date.AddDays(lag), date.AddDays(lag + days), staff, overload,
                share ?? (home ? 1 : 0), failures, friction, axis, defend || restricted);
        }
        var execute = order!.Execute <= date && !intel.Blackout;
        var posture = own.Posture;
        if (own.CutOffDays == 0 && own.Rest == 0 && (execute || order.Restricted))
            posture = order.Mission switch
            {
                "Defend" => "Entrench",
                "Contain" => "Conserve",
                "Reform" => "Reorganize",
                "Recover" => "Resupply",
                "Counter" => "Prepared offensive",
                _ => posture
            };
        var collapse = own.CutOffDays >= 7 && (own.Mutiny || own.Delivery <= .12 && own.Ammunition <= .18);
        var retreat = collapse ? "Collapse" : own.Mutiny || own.Fatigue > .84 && own.Delivery < .25 ? "Rout" :
            own.CutOffDays > 0 || own.Fatigue > .73 && own.Rest > 0 ? "Orderly" : null;
        return own with { Order = order, Posture = posture, Intelligence = intel, Withdrawal = retreat };
    }

    private FieldIntelligence Observe(BattleState battle, FieldForce own, FieldIntelligence? prior, FieldForce? other,
        DefenseState? enemy, DateOnly date, string id, double staff, bool joint)
    {
        double Roll(string key) => Draw(battle.Id, date, id + key);
        var trust = prior?.Reliability ?? .65;
        var blackout = Roll("-signal") < (.005 + .14 * (other?.Jamming ?? 0) + .06 * Unit(own.Isolation / 5d)) * (1 - .7 * staff);
        var chance = Unit(.16 + .53 * own.Recon + .18 * staff + (joint ? .15 * trust : 0));
        if (other == null || blackout || Roll("-observe") > chance)
        {
            if (prior == null) return new(date, false, 0, .5, .5, 0, trust, false, blackout, 0, 0);
            return prior with
            {
                Blackout = blackout,
                Confidence = prior.Confidence * .8,
                Confirmed = date.DayNumber - prior.Seen.DayNumber <= 2 && prior.Confirmed,
                Alert = prior.Alert && date.DayNumber - prior.Seen.DayNumber <= 3,
                Supply = .5 + .8 * (prior.Supply - .5),
                Readiness = .5 + .8 * (prior.Readiness - .5)
            };
        }
        var feint = enemy?.Command?.Diversion == battle.Id && enemy.Command.Execute <= date && date <= enemy.Command.Until;
        var mistake = Roll("-identity") < (1 - chance) * (feint ? .75 : .19);
        var alert = other.Posture is "Prepared offensive" or "Offensive preparation";
        var noise = (Roll("-strength") - .5) * (1 - chance);
        var estimate = (int)Math.Clamp(other.Engaged * (1 + noise) + (mistake ? .38 * other.Committed : 0), 0, int.MaxValue);
        // Verify the preceding report only on renewed physical contact.
        var check = prior is { Confirmed: true } && battle.Line?.FoughtOn(date.AddDays(-1)) == true;
        var error = check && (Math.Abs(prior!.Strength - other.Engaged) > .4 * Math.Max(100, other.Engaged) ||
            prior.Alert && !alert && other.OffensiveDays == 0);
        if (check) trust = .92 * trust + (error ? 0 : .08);
        return new(date, other.Engaged > 0 && !mistake, estimate, Unit(other.Delivery + noise),
            Unit((1 - other.Fatigue) * other.Ammunition + noise), chance, trust,
            mistake || alert && Roll("-warning") < chance, false,
            (prior?.Checks ?? 0) + (check ? 1 : 0), (prior?.Errors ?? 0) + (error ? 1 : 0));
    }

    internal static double Initiative(FieldForce force, double along, DateOnly date)
    {
        if (force.Order is not { } order) return 0;
        if (force.Intelligence?.Blackout == true) return -1.5;
        if (order.Execute > date) return -.5 * order.Overload;
        var weight = 1 - 2 * Math.Abs(along - order.Focus);
        return (order.Mission switch
        {
            "Counter" => 4 * weight,
            "Advance" => 3 * weight,
            "Recover" or "Reform" => -1,
            "Defend" when force.Intelligence?.Alert == true => 1.5,
            _ => 0
        }) * order.Staff - .7 * order.Friction;
    }

    internal static SectorWorks Dig(ContactSector prior, ContactSector now, FieldForce a, FieldForce b)
    {
        var old = prior.Local;
        var change = now.A - prior.A - now.B + prior.B;
        var quiet = Math.Abs(change) < .002;
        double Prepare(double value, FieldForce f, int troops, double moved) =>
            Unit(value + (troops == 0 ? -.08 : .045 * f.Delivery * (1 - now.Intensity)) - .18 * Math.Max(0, moved) -
                (moved > .002 ? .055 : 0));
        double Rear(double value, int troops, double works, double moved) =>
            Unit(value + (troops > 0 && quiet ? .013 * works : 0) + .9 * Math.Min(0, moved));
        double Strain(double value, double moved) => Unit(value + (moved > .001 ? .043 * now.Intensity +
            .35 * moved : -.036) + (quiet && now.Hours > 0 ? .006 : 0));
        return new(Prepare(old.PreparationA, a, now.EngagedA, change), Prepare(old.PreparationB, b, now.EngagedB, -change),
            Rear(old.RearA, now.EngagedA, now.WorksA, change), Rear(old.RearB, now.EngagedB, now.WorksB, -change),
            Strain(old.StrainA, change), Strain(old.StrainB, -change),
            Unit(old.Rubble + .00075 * now.Hours * now.Intensity - .0003), quiet ? old.StableDays + 1 : 0);
    }

    internal static double AdvanceRate(FieldForce attack, FieldForce defence, SectorWorks local, bool left)
    {
        var preparation = left ? local.PreparationA : local.PreparationB;
        var exhaustion = left ? local.StrainA : local.StrainB;
        var rear = left ? local.RearB : local.RearA;
        var fallback = defence.Withdrawal switch { "Rout" => 1.42, "Collapse" => 1.8, "Orderly" => 1.09, _ => 1 };
        var rate = (1 + .21 * preparation) * (1 - .43 * rear) * (1 - .76 * exhaustion) * fallback;
        if (local.StableDays > 7 && preparation < .45) rate *= .87;
        if (attack.Order is { Restricted: true } limit) return limit.Mission == "Defend" ? 0 : .23 * rate;
        return attack.Withdrawal == null ? rate : .3 * rate;
    }
}
