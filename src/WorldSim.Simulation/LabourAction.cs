using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class LabourAction
{
    // This is the share of employment that can be reached by collective
    // action, not the share of workers actually absent on every working day.
    internal static double Reach(CountryState c, double organization)
    {
        if (c.Institutions == null) return 0;
        var economy = c.EconomyReport;
        var informal = economy?.Livelihoods is { } livelihoods ?
            livelihoods.InformalWorkers / Math.Max(1, economy.Labour.Workforce - economy.Labour.Unemployed) :
            economy?.Treasury.InformalShare ?? 0;
        var freedom = c.Institutions.Practice.Axes.CivilLiberties / 100;
        var unions = c.Politics?.Power.Interests?.Labour ?? freedom;
        var networks = .06 + .50 * unions + .20 * freedom + .24 * organization / 100;
        return Math.Clamp(networks * (1 - .72 * Math.Clamp(informal, 0, 1)), 0, 1);
    }

    internal static double LostHours(CountryState c, RegimeState order)
    {
        if (order.StrikeMonths <= 0) return 0;
        var reach = Reach(c, order.Organization);
        // Peak disruption takes time. Workarounds, depleted strike funds and
        // returning staff reduce losses during a protracted stoppage.
        var intensity = (.032 + .036 * Math.Clamp(order.Protest / 100, 0, 1)) *
            (1 + .14 * Math.Min(2, order.StrikeMonths - 1));
        return Math.Min(.085, reach * intensity / (1 + .14 * Math.Max(0, order.StrikeMonths - 3)));
    }

    internal static double Probability(CountryState c, RegimeState order, double protest, double organization, DateOnly on)
    {
        if (order.StrikeMonths == 0 && order.LastStrikeEnd > on.AddMonths(-2)) return 0;
        var reach = Reach(c, organization);
        var hardship = Math.Clamp(c.Development?.Pressure?.Severity ?? 0, 0, 1);
        if (order.StrikeMonths == 0)
            return Math.Clamp((.18 + .003 * protest) * (.44 + .90 * reach) + .04 * hardship, 0, .85);
        return Math.Clamp(.51 + .36 * reach + .22 * protest / 100 -
            .10 * Math.Max(0, order.StrikeMonths - 1) - .08 * hardship, .03, .96);
    }
}
