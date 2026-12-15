using WorldSim.Core;

namespace WorldSim.Simulation;

internal enum TradeSector { Energy, Industry, Services, Investment, Payments }

internal static class TradeAccess
{
    internal static readonly DateOnly Unification = new(2002, 3, 1);

    internal static ExchangeWindow? Rates(string id, DateOnly month, double quote)
    {
        if (id != "IRN") return null;
        if (month >= Unification) return new(quote, quote, quote);
        // Preferential allocations were pegged, non-priority purchases cleared
        // close to the exchange market. National accounts use their own divisor.
        return new(1765, Math.Max(quote, 7900), quote);
    }

    internal static double Convergence(DateOnly month) => month < Unification ? .003 : 0;

    // US primary restrictions (EO 12957, 12959 and 13059). Approximate
    // exceptions for licensed services; humanitarian flows settle separately.
    internal static double Fraction(string seller, string buyer, DateOnly month, TradeSector sector)
    {
        if (!(seller == "IRN" && buyer == "USA" || seller == "USA" && buyer == "IRN")) return 1;
        if (month < new DateOnly(1995, 5, 1)) return 1;
        return sector switch
        {
            TradeSector.Services => .08,
            TradeSector.Payments => month < new DateOnly(2008, 11, 1) ? .25 : .05,
            _ => 0
        };
    }
}
