using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class CampaignPolicy
{
    internal static bool Allowed(DisputeState war, string id, string region, DateOnly on,
        DefenseState? force, bool replacing = false, int pending = 0)
    {
        if (DeploymentAuthorization.Restricted(war, id) || DeploymentAuthorization.DefenceOnly(war, id) ||
            force?.Governance is { CanAuthorize: false } or { CanContinue: false } ||
            GeneralStaff.Holding(force?.Council, on)) return false;
        var member = WarStrategyCalendar.Mandate(war.Chronicle?.Strategy, id, true);
        if (member?.Consent?.Permitted == false) return false;
        if (member?.Limits is not { } l) return true;
        if (l.Directive?.Aim == "defence") return false;
        if (l.Directive?.Boundary == "original" &&
            (war.Battles.Length > 0 && war.Battles[0].RegionId != region || pending > 0)) return false;
        if (Constrained(member) || Outside(member, region)) return false;
        var active = war.Battles.Count(b => b.ClosedOn == null && WarEffort.Commands(war, b, id)) + pending;
        if (l.Scope == "objective" && (war.Battles.Length > 0 || pending > 0)) return false;
        return l.Scope != "regional" || active < (replacing ? 3 : 2);
    }

    internal static bool Outside(WarMandate m, string region) =>
        m.Limits?.Directive?.Boundary switch
        {
            "targets" => m.Primary.Region != region && m.Primary.Targets?.Contains(region) != true,
            "original" => m.OriginalTheatre is { } initial && initial != region,
            _ => false
        };

    internal static string? Reaction(WarMandate? m)
    {
        if (m?.Limits is not {} limits) return null;
        if (limits.Directive?.Aim == "defence") return "defend";
        if (limits.Reached(m)) return limits.Response;
        return m.Review?.Current.Action is "defend" or "contain" or "recover" or "talks" ? m.Review.Current.Action : null;
    }

    internal static bool Constrained(WarMandate? m) => Reaction(m) != null;

    internal static bool RestoreBorders(DisputeState war) => war.Surrender?.SignedOn == null &&
        war.Initiator is {} actor && WarStrategyCalendar.Mandate(war.Chronicle?.Strategy, actor)?.Limits?.Directive
            is { Settlement: "borders" } or { Aim: "defence" };

    // National headroom is shared between wars, including columns already ordered abroad.
    // Lowering a ceiling never deletes a formation in transit or blocks a return.
    internal static int AbroadRoom(SecurityState state, DefenseState force,
        IEnumerable<ArmyFormation> formations, IReadOnlyDictionary<string, string> owners)
    {
        var ceiling = 100;
        foreach (var war in state.Disputes)
        {
            if (war.Initiator != force.CountryId || war.WarSince == null || war.PeaceOn != null ||
                WarStrategyCalendar.Mandate(war.Chronicle?.Strategy, force.CountryId, true)?.Limits?.Directive is not {} d) continue;
            ceiling = Math.Min(ceiling, Math.Min(100 - d.Home, d.Overseas));
        }
        if (ceiling == 100) return int.MaxValue;
        var room = (long)(force.ActivePersonnel ?? 0) * ceiling / 100;
        foreach (var unit in formations)
            if (owners.GetValueOrDefault(unit.RegionId) != force.CountryId ||
                unit.Mission?.Lift is { Returning: false } ||
                owners.GetValueOrDefault(unit.Mission?.RegionId ?? unit.Movement?.DestinationRegionId ?? unit.RegionId) != force.CountryId)
                room -= unit.Personnel;
        return (int)Math.Max(0, room);
    }

    // A brigade that has just fought cannot instantly start an unrelated offensive.
    // Other headquarters can operate independently if their command span allows.
    internal static int ParallelDelay(DefenseState? force, int active)
    {
        var staff = force?.Command?.Headquarters ?? .5;
        var shortage = 1 - (force?.Sustainment?.Officers ?? .6);
        return (int)Math.Clamp(24 - 17 * staff + 11 * shortage + 2 * active, 5, 35);
    }

    internal static int Consolidation(BattleState b, bool left)
    {
        var s = left ? b.Line?.Left : b.Line?.Right;
        if (s == null) return 10;
        return (int)Math.Clamp(Math.Round(3 + 7 * s.Fatigue + 5 * (1 - s.Delivery)
            + 3 * (1 - s.Ammunition) + 4 * s.Congestion + 3 * b.Line!.Damage +
            Math.Min(8, s.Isolation) - 2 * s.Experience), 3, 35);
    }
}
