using System.Runtime.CompilerServices;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class WarEffort
{
    internal const string AwaitingForces = "One side lacks available participation";

    // Staff capacity is national. The two local commanders own a regional
    // front, even when other coalition forces supply or reinforce it.
    internal static bool Commands(DisputeState war, BattleState battle, string country) =>
        (battle.LocalParties?.SideA ?? war.SideA) == country ||
        (battle.LocalParties?.SideB ?? war.SideB) == country;

    // A gap in physical contact does not cancel an existing field mandate.
    // Political suspensions and ceasefires still require a fresh decision.
    internal static bool Regrouping(BattleState battle) =>
        battle is
        {
            Suspended: true, ClosedOn: null, CeasefireUntil: null, ActiveDays: > 0,
            Line: not null, PauseReason: AwaitingForces
        };

    // Do not keep issuing the same withdrawal/resupply order indefinitely
    // on the basis of a line report from before the last rotation.
    internal static FieldFront? PlanningReport(BattleState battle, DateOnly date) =>
        battle.Line is { } line && Regrouping(battle) && date.DayNumber - line.On.DayNumber > 7 ? null : battle.Line;

    // A home victory may secure a crossing without satisfying the campaign goal.
    // Allow one adjacent, previously uncontested direction while the mandate lasts.
    internal static bool RecoveredBorder(BattleState battle, string attacker, string sideA, DateOnly date) =>
        battle.Administrator == attacker && battle.LocalParties == null && battle.ActiveDays >= 35 &&
        battle.Line is { LimitedTheatre: false } && battle.ClosedOn is { } end &&
        date.DayNumber - end.DayNumber is >= 14 and <= 60 &&
        battle.Score == (attacker == sideA ? 100 : -100);

    internal static bool CanContinueCampaign(DisputeState war, DateOnly date, DefenseState? force) =>
        war.Initiator is { } id && force?.CountryId == id && force.ActivePersonnel > 0 &&
        force.Governance?.CanAuthorize != false && force.Governance?.CanContinue != false &&
        war is { PeaceOn: null, Surrender: null, Campaign: null, DomesticOpposition: null } &&
        Level(war) >= .6 && !WarStrategyCalendar.Paused(war) &&
        war.Chronicle!.Strategy!.Members.Any(m => m.Country == id && m.Left == null &&
            m.Consent is not { Permitted: false } && m.Primary.Progress < 85 && m.Support >= 35 && m.Exhaustion < 55 &&
            (m.Primary.Targets != null || m.Primary.Goal is "Weaken opponent" or "Territorial control" or "Control passage" or "Unification" or "Resource access" or "Regime change")) &&
        war.Battles.Any(b => RecoveredBorder(b, id, war.SideA, date));

    private const int MajorStrength = 400000;

    private static double[] SideStrength(IEnumerable<WarMandate> actors) => actors.GroupBy(m => m.Side)
        .Select(g => g.Sum(m => (double)m.Entry.Personnel * (m.Side == m.Country ? 1 : .25))).ToArray();

    // A joint declaration can put armies on opposite borders before there
    // have been enough days in contact to classify the war or convert industry.
    internal static bool JointMobilization(DisputeState war, DateOnly date)
    {
        if (war.Initiator == null || war.Chronicle?.Strategy is not { } strategy || LocalObjective(war)) return false;
        var declared = war.Members().Where(m => m.JointDeclaration && m.On <= date).ToArray();
        if (!declared.Any(p => p.Ally == war.Initiator)) return false;
        var signatories = declared.Select(p => p.CountryId).ToHashSet(StringComparer.Ordinal);
        var sides = SideStrength(strategy.Members.Where(m => m.Left == null &&
            (m.Country == m.Side || signatories.Contains(m.Country))));
        return sides.Length == 2 && sides.Min() >= MajorStrength;
    }

    internal static string Classify(WarStrategy council, int days, int fronts, bool existential)
    {
        var actors = council.Members.Where(m => m.Left == null).ToArray();
        var sides = SideStrength(actors);
        if (sides.Length != 2 || days < 7 || sides.Min() < 15000) return "Limited war";
        // National headcount alone cannot escalate a local punitive raid.
        // Re-evaluate the mandate, losses and geography every review.
        if (!existential && fronts == 1 && council.Character.HasFlag(WarCharacter.Border) &&
            actors.Length == 2 && actors.Any(m => m.Primary.Goal == "Weaken opponent") &&
            actors.All(m => m.Country == m.Side && m.Primary.Region == null &&
                m.Primary.Goal is "Weaken opponent" or "Defend territory" &&
                m.Threat < .35 && m.StalledMonths < 3 && m.Killed + m.Wounded < .01 * m.Entry.Personnel))
            return "Limited war";
        var stalled = actors.Any(m => m.Country == m.Side && m.StalledMonths >= 3 && !m.OpenToPeace);
        var large = sides.Min() >= MajorStrength && days >= 20 ||
            sides.Min() >= 90000 && days >= 60 && (fronts >= 2 || stalled);
        if (existential && days >= 90 && sides.Min() >= 90000) return "Total war";
        if (!large) return "Regional war";
        if (days >= 90 && (existential || actors.Any(m => m.Country == m.Side &&
            m.Killed + m.Wounded > .1 * m.Entry.Personnel && m.Support >= 45))) return "Total war";
        return "Major war";
    }

    internal static bool LocalObjective(DisputeState war)
    {
        if (war.Initiator == null || war.DomesticOpposition != null ||
            war.Chronicle?.Strategy is not { } strategy || strategy.Scale == "Total war") return false;
        var active = false;
        foreach (var battle in war.Battles)
        {
            if (battle.ClosedOn != null) continue;
            if (active) return false;
            active = true;
        }

        var limited = false;
        foreach (var member in strategy.Members)
        {
            if (member.Left != null || member.Joined > strategy.Reviewed) continue;
            if (member.Threat >= .6 || member.Primary.Goal == "National survival") return false;
            if (member.Country == war.Initiator)
            {
                limited = member.Primary is { Goal: "Limited action", Priority: <= 50 } && member.Threat < .4;
                if (!limited) return false;
            }
            // The initiator's narrow mandate cannot cap an entire major war
            // when a current co-belligerent has a wider objective of its own.
            // A pledge of protection alone does not broaden the campaign.
            else if (strategy.Scale == "Major war" && member.Side == war.Initiator &&
                member.Support >= 25 && member.Exhaustion < 65 && member.Primary.Priority > 50 &&
                member.Primary.Goal is not ("Protect ally" or "Defend territory" or "Limited action") &&
                war.Members().Any(p => p.CountryId == member.Country && p.Ally == member.Side && p.On <= strategy.Reviewed))
                return false;
        }
        return limited;
    }

    internal static bool LocalLandAction(DisputeState war) => war.Campaign == null &&
        war.Battles.Any(b => b.ClosedOn == null) && LocalObjective(war);

    internal static double Level(DisputeState war) => war.Chronicle?.Strategy?.Scale switch
    {
        "Total war" => 1,
        "Major war" => .7,
        "Regional war" => .25,
        _ => 0
    };

    // Some interstate wars are already under way at opening with no recorded
    // initiator. Their scale is observable without assigning blame or inventing goals.
    internal static bool InheritedFront(DisputeState war) => war is
    { WarSince: not null, PeaceOn: null, Initiator: null, DomesticOpposition: null, Chronicle.FirstContact: not null }
        && war.SideA != war.SideB && war.Battles.Any(b => b.ClosedOn == null &&
            b.Line is { LimitedTheatre: false, Unopposed: false, Left.Engaged: > 0, Right.Engaged: > 0 });

    // All participants evaluate the same immutable front and strategy.
    // A changed dispute (including a ceasefire) gets its own assessment.
    private sealed record Assessment(double Pressure);
    private static readonly ConditionalWeakTable<DisputeState, Assessment> Assessments = new();

    internal static double Pressure(DisputeState war) => war.Chronicle?.Strategy?.Members.Length >= 16
        ? Assessments.GetValue(war, static w => new(CalculatePressure(w))).Pressure
        : CalculatePressure(war);

    private static double CalculatePressure(DisputeState war)
    {
        if (war.PeaceOn != null || WarStrategyCalendar.Paused(war)) return 0;
        if (InheritedFront(war))
        {
            var history = war.Chronicle!;
            var strength = war.Battles.Where(b => b.ClosedOn == null && b.Line != null)
                .Sum(b => (double)Math.Min(b.Line!.Left.Engaged, b.Line.Right.Engaged));
            return Math.Clamp(strength / 18000, .08, .75) * Math.Clamp(history.FrontDays / 45d, .25, 1) *
                Math.Clamp(1 - history.QuietDays / 90d, 0, 1);
        }
        if (Level(war) == 0) return 0;
        if (LocalObjective(war)) return .15;
        var members = war.Chronicle!.Strategy!.Members;
        var stalled = members.Where(m => m.Left == null && !m.OpenToPeace && m.Support >= 35)
            .Select(m => m.StalledMonths).DefaultIfEmpty().Max();
        var conversion = members.Where(m => m.Left == null).Select(m => m.WarEconomy).DefaultIfEmpty().Max();
        return Math.Min(1, (Level(war) + .25 * conversion) * (1 + .06 * Math.Min(stalled, 6))) *
            Math.Clamp(1 - war.Chronicle.QuietDays / 90d, 0, 1);
    }

    internal static double LocalPause(double level, double exhaustion, bool agreed) =>
        agreed || level == 0 ? .28 : .28 * (1 - level) * Math.Clamp(exhaustion / 65, .05, 1);

    internal static double Unfinished(DisputeState war)
    {
        if (war.Initiator is not { } attacker || war.DomesticOpposition != null || war.PeaceOn != null ||
            war.Surrender != null || war.Chronicle?.Strategy is not { Accepted: false, FrozenSince: null } strategy ||
            WarStrategyCalendar.Secured(war)) return 0;
        var member = strategy.Members.FirstOrDefault(m => m.Country == attacker && m.Left == null);
        if (member == null || member.Primary.Progress >= 90) return 0;
        return Math.Clamp((70 - member.Exhaustion) / 45, 0, 1) * Math.Clamp((member.Support - 20) / 30, 0, 1)
            * Math.Clamp((90 - member.Primary.Progress) / 45d, 0, 1);
    }

    // Maintaining an existing defence at home does not grant a caretaker
    // permission to initiate hostilities or to authorize a different front.
    // A crossing already approved by its local initiator can meet a home
    // defence even when the host cabinet cannot authorize new offensives.
    // Occupied territory and negotiated truces require their own decisions.
    internal static bool HomeDefence(DisputeState war, BattleState battle, DefenseState? a, DefenseState? b)
    {
        if (battle is not { Dynamic: true, LocalParties: { } local, ClosedOn: null, CeasefireUntil: null } ||
            war.Initiator == null || war.DomesticOpposition != null || war.PeaceOn != null || war.Surrender != null ||
            a?.CountryId != local.SideA || b?.CountryId != local.SideB || !war.Opposes(local.SideA, local.SideB)) return false;
        var (host, entrant) = battle.Administrator == local.SideA ? (a, b) : (b, a);
        return host.CountryId == battle.Administrator && host.ActivePersonnel > 0 && entrant.ActivePersonnel > 0 &&
            host.Governance is { CanContinue: true, CanAuthorize: false } &&
            entrant.Governance?.CanAuthorize != false && entrant.Governance?.CanContinue != false;
    }

    internal static bool DefensiveRenewal(DisputeState war, BattleState battle, DefenseState? a, DefenseState? b, DateOnly date)
    {
        if (battle.CeasefireUntil is not { } end || date.DayNumber - end.DayNumber < 14 ||
            battle.ClosedOn != null || battle.ActiveDays < 7 || battle.Line is not { LimitedTheatre: false } ||
            war.Initiator == null || war.WarSince == null || Unfinished(war) <= 0 ||
            ConflictEvolution.Approved(war.Chronicle!) || a == null || b == null) return false;
        // On a counterstroke the original initiator or one of its allies
        // may be the country defending its own territory.
        var (attacker, defender) = battle.Administrator == a.CountryId ? (b, a) : (a, b);
        return battle.Administrator == defender.CountryId && attacker.Governance?.CanAuthorize != false &&
            attacker.Governance?.CanContinue != false && attacker.ActivePersonnel > 0 &&
            defender.Governance is { CanContinue: true, CanAuthorize: false } && defender.ActivePersonnel > 0 &&
            war.Opposes(attacker.CountryId, defender.CountryId);
    }

    internal static bool Renewed(DisputeState war, DefenseState? force, DateOnly date) =>
        force != null && force.Governance?.CanContinue != false && war.Surrender == null &&
        war.Chronicle is { Strategy.Accepted: false } history && !ConflictEvolution.Approved(history) &&
        history.Strategy.Members.Any(m => m.Country == force.CountryId && m.Left == null && m.ContinueUntil >= date &&
            m.Support >= 35 && m.Exhaustion < 75);

    // Naval engagements can keep QuietDays at zero for years after a lost
    // beachhead. A new approved destination or any open front cancels this
    // assessment. A setback alone does not imply consent to a settlement.
    internal static bool Stranded(DisputeState war, DateOnly date) =>
        war is
        {
            Initiator: not null, PeaceOn: null, Surrender: null,
            Campaign: { Theatre: { } theatre, LandingBattle: null, LandingDays: > 0 }
        } &&
        war.Battles.All(b => b.ClosedOn != null && date.DayNumber - b.ClosedOn.Value.DayNumber >= 90) &&
        war.Battles.Any(b => b.RegionId == theatre.Coast && b.LocalParties == null &&
            b.Score == (war.Initiator == war.SideA ? -100 : 100));

    // When all existing fronts have been waiting for a fresh mandate for
    // three months, reassess the government's negotiating position. No new
    // combat authority or automatic settlement follows from this review.
    internal static bool MandateStalled(DisputeState war, DefenseState? force, DateOnly date)
    {
        if (war is not
            {
                WarSince: not null, PeaceOn: null, Initiator: not null, DomesticOpposition: null,
                Chronicle: { FirstContact: not null, QuietDays: >= 90, Strategy.Accepted: false }
            } ||
            force?.Governance is not { CanAuthorize: false, CanContinue: true } ||
            force.CountryId != war.SideA && force.CountryId != war.SideB) return false;
        var open = war.Battles.Where(b => b.ClosedOn == null).ToArray();
        return open.Length > 0 && open.All(b => b.LocalParties == null && b.ActiveDays > 0 &&
            b.CeasefireUntil is { } end && date.DayNumber - end.DayNumber >= 90);
    }

    internal static double ResumeChance(DisputeState war, DateOnly expiry, DateOnly date, double effort, bool agreed)
    {
        if (date < expiry || WarStrategyCalendar.Paused(war)) return 0;
        if (agreed) return .012;
        var delay = Math.Clamp((date.DayNumber - expiry.DayNumber) / 90d, 0, 1);
        var unresolved = InheritedFront(war) ? 1 - Math.Min(war.Chronicle!.ConsentA, war.Chronicle.ConsentB) / 100 : Unfinished(war);
        return .12 + .25 * effort + (.12 + .38 * delay) * unresolved;
    }

    internal static double PauseChance(DisputeState war, BattleState battle, double level, bool agreed)
    {
        var chance = LocalPause(level, Math.Max(battle.ExhaustionA, battle.ExhaustionB), agreed);
        if (!agreed && InheritedFront(war))
            chance *= .25 + .75 * Math.Min(war.Chronicle!.ConsentA, war.Chronicle.ConsentB) / 100;
        if (!agreed && battle.LocalParties == null && battle.Line is { LimitedTheatre: false } &&
            war.Chronicle?.Strategy is { } council && council.Character.HasFlag(WarCharacter.Attrition) &&
            council.Members.Any(m => m.Country == war.Initiator && m.Left == null && !m.OpenToPeace &&
                m.Exhaustion < 40 && m.Support >= 35 && m.Primary.Progress < 75))
            chance *= .35;
        // A specific territorial objective should not prevent a local pause
        // on a different front. Broader campaigns may still affect all sectors.
        if (!agreed && battle.LocalParties == null && battle.Line is { LimitedTheatre: false } &&
            war.Initiator is { } lead && (WarStrategyCalendar.Target(war, lead) is not { } target ||
                target == battle.RegionId))
            chance *= 1 - .5 * Unfinished(war);
        if (agreed || battle.LocalParties != null || war.Initiator is not { } attacker ||
            battle.Line is not { LimitedTheatre: false, Unopposed: false } line ||
            WarStrategyCalendar.Target(war, attacker) != battle.RegionId) return chance;
        var mandate = war.Chronicle!.Strategy!.Members.First(m => m.Country == attacker && m.Left == null);
        if (mandate.OpenToPeace || mandate.Primary.Progress >= 90) return chance;
        // A government still pursuing this particular objective is less
        // inclined to sign a local pause while its units remain supplied.
        var side = attacker == war.SideA ? line.Left : line.Right;
        var resolve = Math.Clamp((55 - mandate.Exhaustion) / 55, 0, 1) * Math.Clamp(mandate.Support / 40, 0, 1);
        return chance * (1 - .85 * resolve * side.Delivery);
    }

    internal static bool Offensive(FieldForce? force, int days, bool limited) =>
        !limited && days >= 12 && force is { Isolation: 0, Rest: 0, Engaged: > 0, Fatigue: < .7 } &&
        (force.OffensiveDays > 0
            ? force.OffensiveDays < 5 + 9 * force.Delivery && force.Ammunition >= .32 && force.Fuel >= .3
            : force.PreparationDays >= 12 && force.Ammunition >= .55 && force.Fuel >= .5 &&
                (force.Delivery >= .5 || force is { Delivery: >= .26, Ammunition: >= .8, Fuel: >= .75 }));

    internal static double Tempo(BattleState battle, bool opposed, bool campaign, bool homeA,
        out bool push, out bool preparing)
    {
        var force = homeA ? battle.Line?.Right : battle.Line?.Left;
        push = campaign && Offensive(force, battle.ActiveDays, false);
        preparing = campaign && !push && battle.ActiveDays >= 5 &&
            force is { Isolation: 0, Rest: 0, Delivery: >= .26, Fatigue: < .75, Engaged: > 0 } &&
            (force.PreparationDays < 12 || force.Ammunition < .55 || force.Fuel < .5 ||
                force.Delivery < .5 && (force.Ammunition < .8 || force.Fuel < .75));
        var authorized = FieldOperations.Intensity(battle, opposed);
        if (!campaign || !opposed || authorized == 0 || force == null) return authorized;
        var available = Math.Min(force.Fuel, force.Ammunition) * (1 - .5 * force.Fatigue);
        var contact = Math.Max(force.Equipment, force.Recon) * available;
        if (push) return Math.Min(1, .32 + .62 * authorized + .24 * available);
        var pace = .72 * authorized + .28 * contact;
        return preparing ? .87 * pace : pace;
    }

    internal static double FrontExhaustion(double prior, FieldForce side, double intensity, double disadvantage)
    {
        var fresh = side.Rotated / Math.Max(1d, side.Engaged);
        var relief = .95 * side.Delivery * (1 - intensity) + (side.Rest > 0 ? 1 : 0);
        return Math.Clamp(prior * (1 - .32 * fresh) + intensity * (1 + side.Fatigue) * disadvantage - relief, 0, 100);
    }
}
