using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class RoyalReform
{
    internal const string King = "Jigme Singye Wangchuck";
    internal const string Heir = "Jigme Khesar Namgyel Wangchuck";

    internal static Politician Age(Politician leader, DateOnly date)
    {
        DateOnly? birth = leader.Name switch
        {
            King => new(1955, 11, 11),
            Heir => new(1980, 2, 21),
            _ => null
        };
        if (birth is not { } born) return leader;
        var age = date.Year - born.Year;
        return leader with { Age = age - (born.AddYears(age) > date ? 1 : 0) };
    }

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
        return (power with
        {
            CharterMonths = months,
            CharterAdopted = months == 78 ? date : null,
            Regime = months == 78 ? "Constitutional monarchy" : power.Regime
        }, state with { Laws = Reform(state.Laws), Practice = Reform(state.Practice) });
    }
}
