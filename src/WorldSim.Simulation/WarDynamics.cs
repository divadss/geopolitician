using WorldSim.Core;

namespace WorldSim.Simulation;

// Monthly estimates from the current episode. Scales are fractions, except for
// government support, objective progress, territorial exposure and strain (0–100).
internal static class WarDynamics
{
    private static double Unit(double x) => Math.Clamp(x, 0, 1);

    internal static WarCharacter Character(DisputeState war, WarStrategy strategy, ConflictHistory history)
    {
        var actors = strategy.Members.Where(m => m.Left == null).ToArray();
        var lines = war.Battles.Where(b => b.ClosedOn == null && !b.Suspended && b.CeasefireUntil == null &&
            b.Line is { Unopposed: false }).Select(b => b.Line!).ToArray();
        var mode = WarCharacter.None;
        if (war.Campaign != null || actors.Any(m => m.Country != m.Side)) mode |= WarCharacter.Intervention;
        else if (lines.Length <= 1 && history.FrontDays < 90) mode |= WarCharacter.Border;
        if (actors.Any(m => m.Primary.Region != null)) mode |= WarCharacter.Territorial;
        if (actors.Any(m => m.Primary.Goal == "Regime change" || CampaignAims.Political(m.Primary.Goal))) mode |= WarCharacter.Ideological;
        if (actors.Any(m => m.Threat >= .65 || m.Primary.Goal == "National survival")) mode |= WarCharacter.Existential;
        if (strategy.Scale == "Total war") mode |= WarCharacter.Total;
        var strengths = actors.GroupBy(m => m.Side).Select(g => g.Sum(m => (double)m.Entry.Personnel)).ToArray();
        if (war.DomesticOpposition != null || strengths.Length == 2 && strengths.Max() > 5 * Math.Max(1, strengths.Min()))
            mode |= WarCharacter.Asymmetric;
        if (lines.Any(l => l.Phase is "Advance" or "Counterattack" or "Breakthrough")) mode |= WarCharacter.Manoeuvre;
        if (lines.Any(l => l.ConsecutiveContactDays >= 21 &&
            l.Sectors.Average(s => s.WorksA + s.WorksB) >= .55)) mode |= WarCharacter.Entrenched;
        if (history.FrontDays >= 90 && history.QuietDays < 30 &&
            ((mode & WarCharacter.Entrenched) != 0 || actors.Any(m => m.StalledMonths >= 3))) mode |= WarCharacter.Attrition;
        return mode;
    }

    internal static double Threat(double exposure, bool invaded, double weakening, bool survival, double danger) =>
        Unit(Math.Max(survival && invaded ? .7 : 0, exposure / 42 + (invaded ?
            .7 * Unit(weakening) + .12 * Unit(danger / 100) : 0)));

    internal static bool HoldOut(WarObjective goal, bool attacker, double progress, double threat, double exhaustion,
        double support, ConflictHistory history, double coverage) =>
        history.FirstContact != null && history.QuietDays < 60 && coverage >= .4 && exhaustion < 52 &&
        support >= 35 && progress < 85 && (attacker && goal.Priority >= 65 || threat >= .65);

    internal static double Messaging(WarMandate m, double threat, double tempo, double competition, int? instruction = null) =>
        Unit(.72 * m.Propaganda + .28 * tempo * (instruction / 100d ?? (.2 + .4 * (1 - Unit(competition / 100)) + .4 * threat)));

    internal static double Conversion(WarMandate m, double threat, ConflictHistory h, double coverage, double finances,
        double support, int? instruction = null)
    {
        var sustained = Unit((h.FrontDays - 60) / 210d);
        var target = h.QuietDays >= 30 || h.FirstContact == null ? 0 :
            (instruction / 100d ?? Math.Max(threat, sustained * (.45 + .55 * Unit(m.StalledMonths / 6d)))) *
            (.6 + .4 * Unit(coverage)) * (1 - .45 * Unit(finances / 100)) * Unit(support / 45);
        return Unit(m.WarEconomy + Math.Clamp(target - m.WarEconomy, -.12, .18));
    }

    // Cadre density is inferred from losses and rapid growth relative to the
    // opening professional force. Training capacity recovers over time.
    internal static double Shortage(WarMandate m, DefenseState? force, int days)
    {
        var dilution = (2 * m.Killed + .6 * m.Wounded + .8 * (force?.MobilizedPersonnel ?? 0)) /
            Math.Max(1d, m.Entry.Personnel);
        return Unit(.6 * m.OfficerShortage + .4 * Unit(dilution - .05 * days / 365));
    }
}
