using WorldSim.Core;

namespace WorldSim.Simulation;

// Ratios are fractions, bond positions are stocks in millions of local currency.
// All responses are lagged. No holder or QE purchase creates fiscal revenue.
internal static class MatureEconomy
{
    internal static bool Applies(CountryState country) => country.Development is { } d &&
        (d.Ages.Seniors >= .10 * Math.Max(1, d.Observation.Population) ||
         country.Banking is { } bank && (bank.Balance.NonperformingShare >= .065 ||
         country.EconomyReport is { Inflation: < .01 } or { BalanceSheet.Stagnation: > .12 } ||
         country.EconomyReport == null && EconomicHistory.OpeningFinance(country.Id).Stagnation > 0));

    internal static double Ageing(Development d) =>
        Math.Clamp((d.Ages.Seniors / Math.Max(1d, d.Observation.Population) - .1) / .075, 0, 1);
    internal static double SeniorPressure(Development d) =>
        Math.Clamp(d.Ages.Seniors / Math.Max(1d, d.Observation.Population) - d.Ages.InitialSeniorShare, 0, .22);

    internal static BalanceSheet Close(CountryState c, EconomicReport report, double rate, double quote, double openingRate, bool monetarySovereignty)
    {
        var old = c.EconomyReport?.BalanceSheet;
        var opening = c.EconomyReport == null ? EconomicHistory.OpeningFinance(c.Id) : null;
        var ageing = Ageing(c.Development!);
        var stress = report.Funding?.Stress ?? 0;
        var prices = report.Inflation ?? opening?.ExpectedInflation ?? .015;
        var expected = .88 * (old?.ExpectedInflation ?? prices) + .12 * prices;
        var weak = Math.Clamp((.018 - (report.AnnualGrowth ?? .012)) * 14 + Math.Max(0, -expected) * 25, 0, 1);
        var stagnation = .94 * (old?.Stagnation ?? opening?.Stagnation ?? 0) + .06 * weak;
        var bad = c.Banking?.Balance.NonperformingShare ?? 0;
        var discount = Math.Clamp(1 - rate / .018, 0, 1);
        var zombies = Math.Clamp(.96 * (old?.DistressedFirms ?? bad) + .04 * bad * discount * (1 + stagnation), 0, .3);
        var repair = Math.Clamp(.97 * (old?.Deleveraging ?? opening?.Repair ?? 0) +
            .03 * (Math.Max(0, bad - .025) * 6 + .4 * stagnation + stress), 0, 1);
        var appreciation = Math.Clamp(openingRate / Math.Max(.001, quote) - 1, -.25, .35);
        var exports = Math.Clamp(report.External.ExportsUsd / Math.Max(1, c.Development!.Observation.NominalOutputUsd), 0, .7);
        var relocation = Math.Clamp(.995 * (old?.OffshoreShare ?? 0) +
            .012 * exports * Math.Max(0, appreciation + report.Labour.SkillShortage / Math.Max(1, report.Labour.Workforce)), 0, .15);
        var delay = Math.Clamp(-expected * 2.2 + .08 * (report.Housing.RentBurden - .22) +
            .12 * Math.Max(0, 1 - c.Development.Health), 0, .13);
        var treasury = report.Treasury;
        var gross = treasury.ShortBonds + treasury.MediumBonds + treasury.LongBonds;
        var annual = Math.Max(.001, treasury.AnnualNominal ?? 12 * c.Development.Observation.NominalOutputUsd * quote);
        var domestic = Math.Max(0, gross - treasury.ForeignHeld);
        var savings = Math.Clamp((c.Banking?.Balance.Deposits ?? 0) / annual, 0, 2);
        // Only a monetary sovereign can set a national purchase programme.
        var easing = monetarySovereignty && gross > 0 && report.Inflation.HasValue && rate < .004 && expected < .004 && stagnation > .12;
        var prior = old?.CentralBank ?? domestic * (opening?.CentralShare ?? 0);
        var central = Math.Clamp(prior + (easing ? .003 * annual * stagnation * (1 - stress) :
            -prior * Math.Clamp(rate - .015, 0, .012)), 0, domestic * .5);
        var remaining = domestic - central;
        var banks = remaining * Math.Clamp(.17 + .15 * savings - .14 * stress, .08, .5);
        var pension = remaining * Math.Clamp((.13 + .11 * ageing) - .4 * SeniorPressure(c.Development), .06, .3);
        var insurance = remaining * (.12 + .06 * ageing);
        // Opening public financial assets exclude central-bank holdings.
        var assets = Math.Max(0, (old?.Assets ?? annual * (opening?.PublicAssets ?? .21)) + (c.Budget?.Cash ?? 0) - (old?.Cash ?? 0));
        return new(expected, stagnation, repair, zombies, appreciation, relocation, delay,
            banks, pension, insurance, central, remaining - banks - pension - insurance,
            central - prior, assets, (gross - assets) / annual, c.Budget?.Cash ?? 0, easing);
    }

    internal static double FamilyCost(EconomicReport report)
    {
        var cost = Math.Max(0, report.Housing.RentBurden - .21) + .4 * Math.Max(0, report.Housing.MortgageBurden - .21);
        return Math.Clamp(cost * .35 + .08 * report.Households.Vulnerable, 0, .10);
    }
}
