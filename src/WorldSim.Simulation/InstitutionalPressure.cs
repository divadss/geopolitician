using WorldSim.Core;
using static WorldSim.Core.RegimeState;

namespace WorldSim.Simulation;

internal readonly record struct InstitutionalPressure(double Opening, double Consolidation)
{
    private static double Unit(double x) => Math.Clamp(x, 0, 1);

    // Relative opportunities to begin a programme. They change neither
    // the classification nor the ability to enact or reverse the measures.
    internal static InstitutionalPressure Assess(CountryState country, RegimeState g, PowerBalance power,
        PoliticalParty? leader, DateOnly on, double contested, double strain)
    {
        if (g.Suspended) return new(0, 0);
        var agenda = country.Politics?.Direction;
        var support = agenda == null ? 0 : Unit((agenda.Intent.Democracy - .45) * 3) * agenda.Power;
        var crisis = Unit((strain + g.Protest * .5 - 17) / 40);
        var dispute = Unit(g.ElectoralBias / 14);
        var organization = Unit((g.Organization + power.ReformPressure - 35) / 40);
        var backlash = Unit((contested - .83) / .64);
        var tenure = Unit((Incumbency.Months(country, leader?.Id, on) - 48) / 120d);
        var dominance = Unit(((leader?.Support ?? 0) - 28) / 42);
        // Legal opposition can survive an institutional setback. The
        // capacity to mobilise over captured rules is not the same as
        // winning the election held under those rules.
        var contest = country.Assembly is { Constituent: false, Provisional: false } &&
            g.PermitsElections(country) && g.Charter?.Executive is ExecutiveModel.Parliamentary or
                ExecutiveModel.AssemblyPresident or ExecutiveModel.Dual or ExecutiveModel.Presidential;
        var redress = dispute * Math.Max(organization, Math.Max(support, crisis));
        var opening = g.Level switch
        {
            Closed => 1 + organization * (1 + 3 * backlash + (contest ? 3 : 0)) +
                2 * redress + 2 * support + backlash,
            Restricted => 1 + .6 * backlash + 1.6 * redress + .45 * support + .5 * crisis,
            Electoral => 1 + backlash * redress + .6 * redress,
            _ => 1
        };
        // Executive self-restraint is strongest with effective pluralist
        // partners. Long uninterrupted control brings appointments and
        // opportunities to weaken oversight, especially under pressure.
        var restraint = support * (1 - crisis) * (1 - .5 * dispute);
        var leverage = tenure * (.50 + .45 * dominance + .45 * (agenda?.Power ?? 0));
        var erosion = 1 - .46 * restraint + .36 * crisis + (g.Level switch
        {
            Liberal => 1.6 * leverage,
            Electoral => .88 * leverage + .26 * backlash * dispute,
            _ => 0
        });
        return new(opening, erosion);
    }
}
