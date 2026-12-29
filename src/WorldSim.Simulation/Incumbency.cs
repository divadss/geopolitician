using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class Incumbency
{
    // A replacement of a coalition partner, a new head of state or a
    // renewed mandate is not a change of the party leading the government.
    // Use only the contiguous part of the observed cabinet history.
    internal static int Months(CountryState country, string? leader, DateOnly on)
    {
        if (leader == null || country.Politics?.PartiesDetail?.Cabinets is not { Count: > 0 } cabinets ||
            country.Institutions?.Government is not { Suspended: false, Military: false } order ||
            order.Charter?.Executive is ExecutiveModel.Directory or ExecutiveModel.Council or
                ExecutiveModel.Royal or ExecutiveModel.Transitional ||
            country.Assembly is { Caretaker: true } or { Provisional: true }) return 0;
        var since = on;
        for (var i = cabinets.Count - 1; i >= 0; i--)
        {
            var cabinet = cabinets[i];
            if (cabinet.Since > since || cabinet.Parties.Count == 0 || cabinet.Parties[0] != leader) break;
            since = cabinet.Since;
        }
        return 12 * (on.Year - since.Year) + on.Month - since.Month;
    }

    private static double Unit(double x) => Math.Clamp(x, 0, 1);

    // Time alone cannot change an election result. A credible alternative
    // matters more where voters can hear it and where delivery is disputed.
    internal static double Fatigue(CountryState country, PowerBalance power, DateOnly on,
        string? leader, bool opposition)
    {
        if (!opposition || country.Institutions?.Government is not { } g || !g.PermitsElections(country) ||
            g.Charter?.Executive == ExecutiveModel.Party || power.Competition <= 20) return 0;
        var months = Months(country, leader, on);
        if (months <= 36) return 0;
        var access = Unit((power.Competition - 20) / 50) * (1 - .55 * power.MediaControl / 100);
        var disputes = country.Politics?.PartiesDetail?.Pact.Disputes ?? 0;
        var grievance = Unit((62 - power.Approval) / 30 + .16 * disputes + .01 * g.Protest);
        var tenure = Unit((months - 36) / 108d);
        return (21 + 10 * grievance) * access * tenure;
    }
}
