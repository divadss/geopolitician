using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class ExportMarkets
{
    // Estimated sensitivity to commodity orders, not a share of national GDP.
    internal static double Exposure(string id) => MerchandiseData.Profile(id).Exposure;
    internal static double Elasticity(string id) => .14 + .66 * Exposure(id);

    // Exposure describes the product mix. Scale its effect on capital flows
    // by the cash receipts at risk, with room for a reversal of prior offsets.
    internal static double CashExposure(double output, double exports, double imports, double netted)
    {
        if (exports <= 0) return 0;
        var offset = Math.Clamp(netted, 0, .65 * exports);
        return (exports - offset) / Math.Max(.001, output + exports + imports);
    }

    internal static ExportCycle Close(CountryState country, EconomicReport report, WorldState world,
        CommodityExchange prices, double quote, double openingRate, double output, DateOnly start)
    {
        var old = country.EconomyReport?.ExportCycle;
        var exposure = country.EconomyReport?.Merchandise?.Exposure ?? Exposure(country.Id);
        var years = Math.Max(0, (report.Month.DayNumber - start.DayNumber) / 365.25);
        var bank = report.External;
        var debt = Math.Clamp(report.Treasury.DebtRatio - .32, 0, .8);
        var deficit = Math.Clamp(-bank.CurrentUsd / Math.Max(1, output), 0, .25);
        var scarce = Math.Clamp(1 - bank.LiquidUsd / Math.Max(1, 5 * bank.ImportsUsd), 0, 1);
        var stress = report.Funding?.Stress ?? 0;
        var instability = Math.Clamp((60 - (country.Politics?.Power.Stability ?? 60)) / 60, 0, 1);
        double cycle = 0, orders = 0, sales = 0, contagion = 0, global = 0;
        // Read only previously published partners, independent of parallel closure order.
        foreach (var partner in world.Countries)
        {
            if (partner.Id == country.Id || partner.EconomyReport is not { } last) continue;
            var growth = Math.Clamp(last.AnnualGrowth ?? .025, -.18, .16);
            var weight = last.External.ImportsUsd;
            global += weight;
            cycle += weight * (growth - .025);
            // The importer's settled invoices identify actual customers. A
            // larger diplomatic network must not amplify the same growth shock.
            foreach (var delivery in last.Suppliers)
            {
                if (delivery.Supplier != country.Id || delivery.DeliveredUsd <= 0) continue;
                orders += delivery.DeliveredUsd * (growth - .025);
                sales += delivery.DeliveredUsd;
                contagion += delivery.DeliveredUsd * Math.Max(last.Crisis?.CurrencyStress ?? 0, last.Funding?.Stress ?? 0);
            }
        }
        cycle *= 2.35 / Math.Max(1, global);
        contagion /= Math.Max(.001, sales);
        var commodity = Math.Clamp(.94 * (old?.CommodityCycle ?? 0) + .06 *
            (3.4 * cycle + .52 * (prices.MaterialCost - 1)), -.33, .54);
        var demand = .85 * (old?.Orders ?? 0) + .15 * Math.Clamp(orders / Math.Max(.001, sales), -.16, .16);
        var external = .82 * (old?.Risk ?? 0) + .18 * Math.Clamp(.68 * debt + 4 * deficit +
            .45 * scarce + stress + .40 * instability + .52 * contagion + .18 * (1 - bank.Credibility), 0, 1);
        var spread = .047 * external * exposure;
        var real = quote * Math.Pow(1.02, Math.Min(years, 30)) / Math.Max(.000001, openingRate * report.History[^1].Prices);
        var competitiveness = .88 * (old?.Competitiveness ?? 1) + .12 * Math.Clamp(real, .60, 1.70);
        // Temporary privatisation and acquisition flows in opening data fade as projects mature.
        var windfall = Math.Clamp((EconomicHistory.Commerce(country.Id)?.Investment ?? 0) * exposure * 10, .06, .48);
        var income = Math.Clamp((report.AnnualGrowth ?? .025) - .025, -.15, .12);
        var projects = Math.Clamp((1 - windfall * (1 - Math.Exp(-years / 1.55))) *
            (1 + .8 * income + .45 * commodity * exposure - .53 * external), .10, 1.42);
        var traded = CashExposure(output, bank.ExportsUsd, bank.ImportsUsd, country.EconomyReport?.Merchandise?.Netted ?? 0);
        var flight = Math.Min(.07, .75 * traded * exposure * (.008 * external + .065 * external * external + .022 * instability));
        // A risk shock reprices the real exchange rate. Once the premium has been
        // absorbed, the same spread cannot cause perpetual monthly depreciation.
        var premium = .75 * traded * exposure * (1.25 * external + .20 * debt - .17 * commodity);
        // Do not force currencies in a low-exposure economy back to the
        // opening real rate. The domestic monetary model still clears the FX market.
        var sensitivity = .045 + traded * .63 * exposure * exposure;
        var adjustment = Math.Clamp(.092 * sensitivity * (1 + premium - real), -.017, .032);
        return new(exposure, external, spread, competitiveness, demand, commodity, projects, flight, adjustment);
    }
}
