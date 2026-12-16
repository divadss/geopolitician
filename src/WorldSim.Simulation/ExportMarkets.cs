using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class ExportMarkets
{
    // Estimated sensitivity to commodity orders, not a share of national GDP.
    internal static double Exposure(string id) => id switch
    {
        "BRA" => .72,
        "ARG" => .78,
        "CHL" => .88,
        "PER" => .75,
        "COL" => .46,
        "ZAF" => .42,
        "IDN" => .33,
        "MEX" => .19,
        _ => 0
    };

    // Only part of a price shock changes the volume of deliverable exports.
    // Imported inputs and assembly for re-export attenuate this response.
    internal static double Elasticity(string id) => id switch
    {
        "BRA" => 1,
        "CHL" or "PER" or "ARG" => .66,
        "COL" or "ZAF" => .32,
        _ => .14
    };

    internal static double DemandWeight(string id) => id switch
    {
        "CHN" => 1,
        "USA" => .50,
        "JPN" => .32,
        "DEU" => .28,
        "IND" => .25,
        _ => 0
    };

    internal static ExportCycle Close(CountryState country, EconomicReport report, WorldState world,
        CommodityExchange prices, double quote, double openingRate, double output, DateOnly start)
    {
        var old = country.EconomyReport?.ExportCycle;
        var exposure = Exposure(country.Id);
        var years = Math.Max(0, (report.Month.DayNumber - start.DayNumber) / 365.25);
        var bank = report.External;
        var debt = Math.Clamp(report.Treasury.DebtRatio - .32, 0, .8);
        var deficit = Math.Clamp(-bank.CurrentUsd / Math.Max(1, output), 0, .25);
        var scarce = Math.Clamp(1 - bank.ReservesUsd / Math.Max(1, 5 * bank.ImportsUsd), 0, 1);
        var stress = report.Funding?.Stress ?? 0;
        var instability = Math.Clamp((60 - (country.Politics?.Power.Stability ?? 60)) / 60, 0, 1);
        double cycle = 0, orders = 0, sales = 0, contagion = 0;
        // Read only previously published partners, independent of parallel closure order.
        foreach (var partner in world.Countries)
        {
            if (partner.Id == country.Id || partner.EconomyReport is not { } last) continue;
            var growth = Math.Clamp(last.AnnualGrowth ?? .025, -.18, .16);
            var weight = DemandWeight(partner.Id);
            cycle += weight * (growth - .025);
            // The importer's settled invoices identify actual customers. A
            // larger diplomatic network must not amplify the same growth shock.
            foreach (var delivery in last.Suppliers)
            {
                if (delivery.Supplier != country.Id || delivery.DeliveredUsd <= 0) continue;
                orders += delivery.DeliveredUsd * (growth - .025);
                sales += delivery.DeliveredUsd;
            }
            if (country.Id is "BRA" or "ARG" or "CHL" or "PER" && partner.Id is "BRA" or "ARG")
                contagion = Math.Max(contagion, Math.Max(last.Crisis?.CurrencyStress ?? 0, last.Funding?.Stress ?? 0));
        }
        var commodity = Math.Clamp(.94 * (old?.CommodityCycle ?? 0) + .06 *
            (3.4 * cycle + .52 * (prices.MaterialCost - 1)), -.33, .54);
        var demand = .85 * (old?.Orders ?? 0) + .15 * Math.Clamp(orders / Math.Max(.001, sales), -.16, .16);
        var external = .82 * (old?.Risk ?? 0) + .18 * Math.Clamp(.68 * debt + 4 * deficit +
            .45 * scarce + stress + .40 * instability + .52 * contagion + .18 * (1 - bank.Credibility), 0, 1);
        var spread = .047 * external * exposure;
        var real = quote * Math.Pow(1.02, Math.Min(years, 30)) / Math.Max(.000001, openingRate * report.History[^1].Prices);
        var competitiveness = .88 * (old?.Competitiveness ?? 1) + .12 * Math.Clamp(real, .60, 1.70);
        // Temporary privatisation and acquisition flows in opening data fade as projects mature.
        var windfall = country.Id switch { "BRA" => .46, "ARG" => .48, _ => .06 };
        var income = Math.Clamp((report.AnnualGrowth ?? .025) - .025, -.15, .12);
        var projects = Math.Clamp((1 - windfall * (1 - Math.Exp(-years / 1.55))) *
            (1 + .8 * income + .45 * commodity * exposure - .53 * external), .10, 1.42);
        var flight = Math.Min(.07, exposure * (.008 * external + .065 * external * external + .022 * instability));
        // A risk shock reprices the real exchange rate. Once the premium has been
        // absorbed, the same spread cannot cause perpetual monthly depreciation.
        var premium = exposure * (1.25 * external + .20 * debt - .17 * commodity);
        // Do not force currencies in a low-exposure economy back to the
        // opening real rate. The domestic monetary model still clears the FX market.
        var sensitivity = country.Id switch
        {
            "BRA" or "ARG" => 1,
            "CHL" or "COL" => .52,
            "MEX" => .18,
            _ => .045
        };
        var adjustment = Math.Clamp(.092 * sensitivity * (1 + premium - real), -.017, .032);
        return new(exposure, external, spread, competitiveness, demand, commodity, projects, flight, adjustment);
    }
}
