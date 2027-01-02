using WorldSim.Core;

namespace WorldSim.Simulation;

// One instruction per war. It changes only the initiating cabinet's consent.
// Ratification, joint votes, ceasefires and compulsory surrender remain separate.
public static class WarTermination
{
    internal static bool Valid(string? mode) => mode is "automatic" or "manual" or "objective" or "urgent";

    public static string? Mode(DisputeState war, CountryState government)
    {
        if (war.Initiator != government.Id || war.WarSince == null || war.PeaceOn != null ||
            war.Surrender?.SignedOn != null || government.DeploymentMandate == null ||
            war.Chronicle?.Strategy is not { Accepted: false } strategy ||
            WarStrategyCalendar.Mandate(strategy, government.Id, active: true) is not { } member ||
            member.Consent?.Permitted == false) return null;
        return member.Term == government.GovernmentTerm ? member.PeaceMode ?? "automatic" : "automatic";
    }

    private static bool Achieved(DisputeState war, SecurityState security, WarObjective goal)
    {
        if (goal.Targets != null) return CampaignAims.Evaluate(war, security, goal).Progress >= 100;
        if (goal.Region is not { } target) return goal.Progress >= 100;
        // A promising battle report is not actual possession. A renewed contest
        // withdraws the offer until the claim is secured again.
        return !WarStrategyCalendar.ContestedObjective(war, target) &&
            security.ContestedControl?.Any(r => r.RegionId == target) != true &&
            (security.Occupations?.Any(o => o.RegionId == target && o.Controller == war.Initiator &&
                o.DisputeId == war.Id && o.WarId == (war.ActiveWarId ?? war.Id) && !o.Disrupted && o.WithdrawalOn == null) == true ||
             security.Administration?.Any(a => a.RegionId == target && a.Sovereign == war.Initiator &&
                a.Administrator == war.Initiator) == true);
    }

    internal static WarMandate Resolve(WarMandate member, DisputeState war, SecurityState security,
        CountryState government, DefenseState? force)
    {
        if (member.PeaceMode == null && member.Limits == null) return member;
        if (member.Term != government.GovernmentTerm || government.DeploymentMandate == null ||
            member.Country != war.Initiator || member.Left != null || member.Consent?.Permitted == false ||
            force?.Governance?.CanContinue == false || force?.ActivePersonnel == 0 ||
            government.Institutions?.HasState == false || war.Surrender?.SignedOn != null)
            return member with { PeaceMode = null, Limits = null, Issued = null,
                Review = member.Review is {} record ? record with
                {
                    ClearSince = null,
                    Current = record.Current with { Action = "normal", Reason = "mandate" }
                } : null };
        var delegated = member.PeaceMode == null && member.Limits != null && member.Review?.Current.Action == "talks";
        if (member.PeaceMode == null && !delegated) return member;
        var seek = delegated || member.PeaceMode == "urgent" || member.PeaceMode == "objective" && Achieved(war, security, member.Primary);
        if (!seek)
            return !member.OpenToPeace && member.Willingness == 0 ? member :
                member with { OpenToPeace = false, Willingness = 0, Position = "Continue fighting" };
        var minimum = member.PeaceMode == "urgent" ? 30 : 50;
        return member.OpenToPeace && member.Willingness == 100 && member.Minimum == minimum && member.ContinueUntil == null
            ? member : member with
            {
                OpenToPeace = true,
                Willingness = 100,
                Minimum = minimum,
                ContinueUntil = null,
                Position = delegated || member.PeaceMode == "urgent" ? "Seek a settlement" : "Objective reached"
            };
    }

    // An attacker seeking the earliest settlement can offer to stop on the existing
    // borders. The defender may reject it, retain a counterclaim or require a vote.
    internal static WarStrategy Reply(DisputeState war, SecurityState security, WarStrategy council,
        CountryState defender, DateOnly date)
    {
        if (council.Bids.IsEmpty || defender.DeploymentMandate != null || defender.Assembly?.Caretaker == true ||
            defender.Institutions?.HasState != true || war.Initiator == null ||
            WarStrategyCalendar.Mandate(council, war.Initiator, active: true)?.PeaceMode != "urgent" ||
            WarStrategyCalendar.Mandate(council, defender.Id, active: true) is not { } member ||
            member.Primary.Goal is not ("Defend territory" or "Restore borders" or "National survival" or "Reduce threat") ||
            security.Occupations?.Any(o => o.DisputeId == war.Id) == true ||
            security.ContestedControl?.Any(r => war.Battles.Any(b => b.RegionId == r.RegionId)) == true) return council;
        var benefit = Math.Clamp(65 + .22 * member.Exhaustion - .3 * member.Radicalization -
            .18 * (war.Chronicle?.Grievance ?? 0) + .1 * member.Threat, 0, 100);
        if (!TreatyBallots.Decide(defender, date, "Defense", benefit, benefit >= 50, true).Approved) return council;
        return council with
        {
            Members = council.Members.Replace(member, member with
            {
                OpenToPeace = true,
                Willingness = Math.Max(55, member.Willingness),
                Minimum = 50,
                Position = "Seek a settlement"
            })
        };
    }

    internal static WorldState Set(WorldState world, DisputeState war, CountryState government, string mode, CampaignLimits? limits = null)
    {
        var security = world.Security!;
        var council = war.Chronicle!.Strategy!;
        var prior = WarStrategyCalendar.Mandate(council, government.Id, active: true)!;
        var updated = prior with
        {
            PeaceMode = mode == "automatic" ? null : mode,
            Limits = limits,
            Issued = world.Date,
            OrderedByTerm = limits?.Directive?.Aim is "limit" or "defence" ? government.GovernmentTerm : prior.OrderedByTerm,
            OriginalTheatre = prior.OriginalTheatre ?? war.Battles.FirstOrDefault()?.RegionId,
            Review = prior.Review is {} old ? old with
            {
                ClearSince = null,
                Current = old.Current with { Action = "normal", Reason = "mandate" }
            } : null,
            Term = government.GovernmentTerm,
            OpenToPeace = false,
            Willingness = 0,
            Position = "Continue fighting"
        };
        updated = Resolve(updated, war, security, government, security.Defense.FirstOrDefault(f => f.CountryId == government.Id));
        var strategy = council with { Members = council.Members.Replace(prior, updated) };
        var next = war with { Chronicle = war.Chronicle with { Strategy = strategy } };
        return world with { Security = security with { Disputes = security.Disputes.Replace(war, next) } };
    }
}
