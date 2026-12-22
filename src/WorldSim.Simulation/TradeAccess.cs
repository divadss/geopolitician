using WorldSim.Core;

namespace WorldSim.Simulation;

internal enum TradeSector { Energy, Industry, Services, Investment, Payments }

internal static class TradeAccess
{
    internal static ExchangeWindow? Rates(MonetaryMandate? mandate, ExternalAccounts? previous, double quote)
    {
        if (mandate is not { Official: > 0, Commercial: > 0 }) return null;
        var old = previous?.Rates;
        if (old == null) return new(mandate.Official.Value, Math.Max(quote, mandate.Commercial.Value), quote);
        var cover = Math.Clamp(previous!.LiquidUsd / Math.Max(.001, previous.ImportsUsd * 4), 0, 1);
        var progress = Math.Clamp(.12 * cover * previous.Credibility - Math.Abs(previous.ExchangePressure), 0, .1);
        var gap = 1 - old.Official / old.Commercial;
        if (gap < .025 || previous.FloatingAfterCrisis) return new(quote, quote, quote);
        var commercial = Math.Max(quote, old.Commercial + (quote - old.Commercial) * progress);
        return new(commercial * (1 - gap * (1 - progress)), commercial, quote);
    }

    // US primary restrictions (EO 12957, 12959 and 13059). Approximate
    // exceptions for licensed services; humanitarian flows settle separately.
    internal static double Fraction(string seller, string buyer, DateOnly month, TradeSector sector)
    {
        if (!(seller == "IRN" && buyer == "USA" || seller == "USA" && buyer == "IRN")) return 1;
        if (month < new DateOnly(1995, 5, 1)) return 1;
        return sector switch
        {
            TradeSector.Services => .08,
            TradeSector.Payments => .25,
            _ => 0
        };
    }
}
