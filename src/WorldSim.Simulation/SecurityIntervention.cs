using WorldSim.Core;

namespace WorldSim.Simulation;

// An attempt by insiders to remove the executive is different from a
// demonstration, a police mutiny or an ordinary change of party leadership.
// In the absence of an army the security services may have a monopoly on
// coercion. Their capacity comes from the civilian security system.
internal static class SecurityIntervention
{
    internal const string Takeover = "Security forces seized power";
    internal const string Defeat = "Security coup attempt defeated";

    internal static double Attempt(RegimeState g, PoliticalSignals input, double personnel, double strain,
        double priorRisk, double propensity)
    {
        if (input.Army || input.Force is not { ActivePersonnel: 0 } || personnel < 1 ||
            MilitaryIntervention.Blocked(g, g.Reviewed) || g.Suspended) return 0;
        var vulnerability = Math.Clamp((110 - g.SecurityLoyalty - .75 * g.Resilience) / 85, 0, 1);
        // Exposure requires evidence of former networks, infiltration by an
        // armed faction, or an active domestic political crisis. Neither a
        // small population nor a disbanded army alone implies any such risk.
        var infiltration = ArmedControl(input) / 100;
        var crisis = Math.Clamp((strain - 35) / 65, 0, 1);
        var retained = priorRisk / MilitaryIntervention.NetworkRate;
        var networks = Math.Clamp(retained * retained / 3 + infiltration + crisis, 0, 1);
        var contested = MilitaryIntervention.AcuteRate * MilitaryIntervention.Divisions(g.InterventionAttempts, g.Reviewed);
        var motive = propensity * (MilitaryIntervention.Background(strain) + Math.Max(priorRisk, contested));
        return Math.Clamp(motive * vulnerability * networks * (1 + .3 * input.CoupWave), 0, 1);
    }

    internal static double Success(RegimeState g, PoliticalSignals input, double strain, double baseline)
    {
        var resistance = .0025 * g.Resilience + .002 * g.SecurityLoyalty + .001 * input.Intelligence;
        var backing = .0015 * strain + .001 * ArmedControl(input);
        var contested = .19 * MilitaryIntervention.Divisions(g.InterventionAttempts, g.Reviewed);
        return Math.Clamp(baseline + backing - resistance - contested, .03, .82);
    }

    private static double ArmedControl(PoliticalSignals input) =>
        input.Rebellion || input.RebelsWon || input.Conflict is { ResolvedOn: null }
            ? Math.Clamp(input.RebelProgress, 0, 100) : 0;
}
