using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class NorthSeaEconomy
{
    internal const double Parity = 7.46038, Lower = 7.29252, Upper = 7.62824;

    // With a functioning band the residual pressure is reflected in the
    // short rate and a bounded quote. Intervention has already cleared in USD.
    internal static CurrencyState Band(CurrencyState before, CurrencyState candidate,
        CurrencyState euro, double lastEuro, ExternalAccounts external, double parity = Parity, double width = .0225)
    {
        if (external.FloatingAfterCrisis || external.LiquidUsd <= 0) return candidate;
        var gap = before.UnitsPerDollar / lastEuro / parity - 1;
        var spread = .002 + .16 * gap + .055 * external.ExchangePressure;
        var rate = Math.Clamp(.32 * before.PolicyRate + .68 * (euro.PolicyRate + spread), 0, .18);
        var quote = Math.Clamp(parity * (1 + .68 * gap + .020 * external.ExchangePressure), parity * (1 - width), parity * (1 + width));
        return candidate with
        {
            PolicyRate = rate,
            TransmittedRate = .7 * (before.TransmittedRate ?? before.PolicyRate) + .3 * rate,
            UnitsPerDollar = quote * euro.UnitsPerDollar
        };
    }

    internal static double Bargaining(CountryState? country, RegionState state)
    {
        if (country == null || !EconomicHistory.Northern(country.Id)) return 1;
        var report = country.EconomyReport;
        var tightness = state.Employment - .94;
        var contract = .22 * (report?.AnnualGrowth ?? 0) + .18 * (report?.Inflation ?? 0) + .15 * tightness;
        return 1 + Math.Clamp(contract, -.025, .04);
    }

    internal static double Compliance(CountryState? country, RegionState state)
    {
        if (country == null || !EconomicHistory.Northern(country.Id)) return 1;
        var services = .5 * (state.HealthCoverage + state.EducationCoverage);
        return Math.Clamp(1 + .12 * (services - .75) + .0005 * (state.Satisfaction - 65), .91, 1 / Economy.TaxCollection);
    }

    internal static double Crossing(string a, string b, DateOnly month)
    {
        if ((a, b) is ("DK-84", "SE-M") or ("SE-M", "DK-84"))
        {
            var elapsed = (month.Year - 2000) * 12 + month.Month - 7;
            // A ferry service precedes the fixed link. Recruitment takes time.
            return elapsed < 0 ? .35 : 1.8 + 4.5 * (1 - Math.Exp(-elapsed / 40d));
        }
        return (a, b) is ("DK-84", "SE-K") or ("SE-K", "DK-84") or
            ("DK-81", "NO-10") or ("NO-10", "DK-81") ? .18 : 1;
    }
}
