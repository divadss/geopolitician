using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class RoyalReform
{
    internal static string? Milestone(int months) => months switch
    {
        1 => "The king commissioned a draft constitution.",
        42 => "Public consultations on the draft constitution began.",
        66 => "Political parties may register for elections.",
        78 => "The constitution was adopted and parliamentary elections were called.",
        _ => null
    };

    internal static (PowerBalance, InstitutionState) Advance(PowerBalance power, InstitutionState state, DateOnly date)
    {
        if (power.CharterAdopted != null || state.Transition != null || state.Statutes?.RoyalInitiative != true ||
            power.CrisisMonths > 0 || power.Stability < 40 || power.Loyalty < 38 || power.Legitimacy < 32 ||
            power.CharterMonths == 0 && power.ReformPressure < 25) return (power, state);
        var months = power.CharterMonths + 1;
        var progress = months / 78d;
        InstitutionRules Reform(InstitutionRules rules)
        {
            var a = rules.Axes;
            return rules with
            {
                Axes = a with
                {
                    Competition = Math.Max(a.Competition, 12 + 58 * progress * progress),
                    ExecutiveChecks = Math.Max(a.ExecutiveChecks, 29 + 42 * progress),
                    CivilLiberties = Math.Max(a.CivilLiberties, 29 + 35 * progress)
                }
            };
        }
        // The first election and its investiture must already use the new
        // confidence rules, even before the next regime review.
        if (months == 78 && state.Government is { Charter: { } charter } order)
            state = state with { Government = order with { Charter = charter.AdoptRoyalCharter() } };
        return (power with
        {
            CharterMonths = months,
            CharterAdopted = months == 78 ? date : null,
            Regime = months == 78 ? "Constitutional monarchy" : power.Regime
        }, state with { Laws = Reform(state.Laws), Practice = Reform(state.Practice) });
    }
}
