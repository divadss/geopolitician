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

    // The charter, offices and election calendar become effective together.
    // Appointment checks can run before the next monthly regime review.
    internal static RegimeState Enact(RegimeState government, PoliticalAxes axes, DateOnly date) => government with
    {
        Authority = "Constitutional monarchy",
        Form = "Constitutional monarchy",
        System = RegimeState.Parliamentary,
        Charter = government.Charter is { } monarchy
            ? monarchy with { Executive = ExecutiveModel.Parliamentary, HeadPower = Math.Min(18, monarchy.HeadPower) } : null,
        Level = RegimeState.Electoral,
        Since = date,
        Offset = 64 - RegimeState.Index(axes)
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
        var practice = Reform(state.Practice);
        var order = state.Government;
        if (months == 78 && order != null) order = Enact(order, practice.Axes, date);
        return (power with
        {
            CharterMonths = months,
            CharterAdopted = months == 78 ? date : null,
            Regime = months == 78 ? "Constitutional monarchy" : power.Regime
        }, state with { Laws = Reform(state.Laws), Practice = practice, Government = order });
    }
}
