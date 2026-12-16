using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class PetroleumEconomy
{
    // Estimated opening shares, operating cost (million USD per TWh) and institutional exposure.
    internal sealed record Field(double Heavy, double Extra, double Cost, double State, double Exposure,
        double Life, double LifeGain);
    internal static Field? Profile(string id) => Profiles.GetValueOrDefault(id);
    private static readonly Dictionary<string, Field> Profiles = new()
    {
        ["VEN"] = new(.39, .21, 4.7, .91, .93, 72.388, .14),
        ["ECU"] = new(.50, .04, 4.0, .60, .46, 72.09, .40),
        ["COL"] = new(.29, .05, 4.3, .46, .22, 70.905, .41),
        ["MEX"] = new(.54, .02, 3.2, .99, .26, 72.562, .22),
        ["NGA"] = new(.07, 0, 3.3, .56, .54, 47.143, .46),
        ["AGO"] = new(.25, .02, 4.7, .38, .52, 46.501, .85),
        ["DZA"] = new(.03, 0, 2.6, .76, .35, 70.576, .44),
        ["IRN"] = new(.45, .02, 2.6, .95, .40, 70.166, .39),
        ["KAZ"] = new(.15, .02, 4.3, .35, .29, 63.793, .28),
        ["SAU"] = new(.20, .01, 1.6, .99, .14, 72.607, .34),
    };

    internal static double Take(string id, PetroleumAccount? account)
    {
        var rate = ExporterProfile.For(id)?.PublicTake ?? .09;
        if (account == null || Profile(id) is not { } field) return rate;
        return Math.Clamp(rate + .14 * (account.Ownership - field.State) +
            field.Exposure * (.055 * account.Control - .12 * account.Stress), .04, .55);
    }

    private static double Share(double x) => Math.Clamp(x, 0, 1);

    internal static PetroleumAccount Close(Field field, CountryState country, EconomicReport report,
        PowerSystem system, PowerAccount power, EnergyOrigin origin, double quote, double output,
        bool sovereign, double draw)
    {
        var prior = country.EconomyReport?.Petroleum;
        var crude = power.Fuels[0];
        var product = power.Fuels[3];
        var bank = report.External;
        var politics = country.Politics?.Power;
        var corruption = (politics?.Corruption ?? 40) / 100;
        var leader = politics?.Leader.Name ?? country.ExecutiveCycle?.Officeholder.Name;
        var personal = leader == "Hugo Chávez" ? (politics?.Leader.Appeal ?? 60) / 100 : 0;
        var vulnerability = field.Exposure;
        var yieldLoss = Share(1 - crude.Production * 12 / Math.Max(.01, origin.Extraction[0]));
        var shortage = product.Demand > 0 ? Share(1 - product.Used / product.Demand) : 0;
        var blackout = Share(power.Unserved / Math.Max(.01, power.Demand));
        var scarcity = Share(1 - bank.ReservesUsd / Math.Max(1, 3 * bank.ImportsUsd));
        var stress = .75 * (prior?.Stress ?? 0) + .25 * Share(1.34 * Math.Max(0, yieldLoss - .065) + .45 * scarcity +
            .45 * shortage + .22 * blackout + .26 * (report.Funding?.Stress ?? 0));
        var crisis = report.Crisis?.CurrencyStress ?? 0;
        var polarization = .92 * (prior?.Polarization ?? vulnerability * .53) + .08 *
            Share(.47 * vulnerability + .42 * personal + .36 * stress + .55 * crisis + .11 * corruption);
        var control = .96 * (prior?.Control ?? vulnerability * .35) + .04 *
            Share(.51 * personal + .51 * polarization + .30 * stress + .15 * corruption);
        var strike = Math.Max(0, (prior?.StrikeMonths ?? 0) - 1);
        var truce = Math.Max(0, (prior?.TruceMonths ?? 0) - 1);
        // Strikes require both mobilisation and a dispute. A settlement prevents immediate recurrence.
        if (truce == 0 && strike == 0 && polarization > .65 &&
            draw < polarization * (.016 + .90 * crisis + .12 * stress))
        {
            strike = 2 + (int)(2 * polarization);
            truce = strike + 30;
        }
        var purge = strike == 0 && prior?.StrikeMonths == 1 ? control * polarization : 0;
        var ownership = Share((prior?.Ownership ?? field.State) + .012 * vulnerability *
            (control > .58 ? control : stress < .2 && control < .28 ? -.2 : 0));
        var risk = Share(.90 * (prior?.InvestorRisk ?? 0) + .10 *
            (vulnerability * (.65 * control + .55 * polarization) + stress + (strike > 0 ? .8 : 0)) + .2 * purge);
        var controls = sovereign ? .90 * (prior?.ExchangeControls ?? 0) + .10 *
            Share(vulnerability * (1.1 * crisis + .95 * stress + .4 * Math.Max(0, control - .55))) : 0;
        var leakage = controls * corruption * .42;
        var supply = Share((country.Development?.InputCoverage ?? 1) * (country.Access?.FinancialAccess ?? 1));
        var access = Share(1 - .68 * scarcity - leakage - .33 * controls);
        var parts = supply * access;
        var medicine = Share((1 - .45 * scarcity - leakage) * (.8 + .2 * supply) - .3 * shortage);
        var diluent = 1 - (1 - parts) * Math.Min(1, 4 * field.Extra + .25 * field.Heavy);
        var maintenance = prior?.Maintenance ?? 1;
        var expertise = Share((prior?.Expertise ?? 1) + .004 * parts - .12 * purge -
            .008 * (prior?.DeparturePressure ?? 0) - .004 * risk);
        var quality = 1 - .08 * field.Heavy - .21 * field.Extra;
        var unit = field.Cost * (1 + .6 * (1 - maintenance) + .4 * (1 - expertise) + .3 * corruption);
        var volume = crude.Production;
        var revenue = volume * PowerMarket.FuelValue(0, system.Prices[0]) * quality;
        var cost = volume * unit;
        var claim = volume * PowerMarket.FuelValue(0, system.Prices[0]) * Take(country.Id, prior);
        var margin = revenue - claim - cost;
        var need = crude.Capacity * field.Cost * .43;
        var investment = Math.Min(need, Math.Max(0, margin) * (.78 - .31 * ownership * control));
        var renewal = Share(investment / Math.Max(.01, need)) * (.68 + .32 * parts) * (1 - .10 * corruption);
        maintenance = Share(.94 * maintenance + .06 * renewal);
        var efficiency = Share(1 - (.25 * field.Heavy + .9 * field.Extra) * (1 - diluent) -
            .27 * (1 - maintenance) - .24 * (1 - expertise) - .35 * blackout);
        var grid = Share(.72 * (prior?.GridStress ?? 0) + .28 *
            (blackout + vulnerability * (.18 * (1 - maintenance) + .35 * shortage)));
        var cap = Share(vulnerability * (.48 * ownership + .44 * control + .25 * stress));
        var subsidy = cap * (.003 + .006 * stress) * (1 - shortage);
        var informal = Share(cap * (.25 * stress + .6 * shortage + .15 * scarcity) + leakage);
        var budget = country.Budget;
        var deficit = Math.Min(budget?.NewBorrowing ?? 0, Math.Max(0, -(budget?.Balance ?? 0))) / quote;
        var finance = sovereign ? deficit * Share(control * vulnerability * (.55 * (1 - bank.Independence) + stress * stress)) : 0;
        var pressure = sovereign ? Share(.75 * (prior?.MoneyPressure ?? 0) + .25 *
            (finance / Math.Max(1, output) * (1 + 3 * stress * stress) + .32 * stress * (prior?.MoneyPressure ?? 0))) : 0;
        var dollars = sovereign ? .94 * (prior?.Dollarization ?? 0) + .06 *
            Share(.45 * Math.Max(0, report.Inflation ?? 0) + controls + .4 * crisis) : 0;
        var exit = Share(1.32 * Math.Max(0, stress - .10) + .46 * shortage + .4 * (1 - medicine)
            + .35 * Math.Max(0, (report.Inflation ?? 0) - .35));
        var dependence = Share(crude.Exports * PowerMarket.FuelValue(0, system.Prices[0]) / Math.Max(1, output));
        var dutch = Share(dependence * vulnerability * (1 - .5 * maintenance));
        var damage = Share((prior?.Scarring ?? 0) * (.98 + .019 * risk) +
            vulnerability * (.0036 * risk + .0016 * polarization + .005 * stress + .065 * purge));
        var zeros = prior?.RemovedZeros ?? 0;
        if (sovereign && quote / Math.Pow(10, zeros) >= 1e6 && zeros < 24) zeros += 3;
        return new(volume * (1 - field.Heavy - field.Extra), volume * field.Heavy, volume * field.Extra,
            diluent, efficiency, unit, revenue, cost, claim, investment, margin - investment,
            maintenance, expertise, ownership, risk, stress, polarization, control, strike, truce,
            damage, shortage, grid, cap, subsidy, informal, finance, pressure, dollars, controls,
            leakage, medicine, exit, dutch, zeros);
    }
}
