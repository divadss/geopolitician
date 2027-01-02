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

    private static readonly Dictionary<(string, string), string> Pairs = EconomicHistory.Restrictions
        .SelectMany(p => new[] { (From: p.Value.Issuer, To: p.Value.Target, p.Key),
            (From: p.Value.Target, To: p.Value.Issuer, p.Key) })
        .ToDictionary(p => (p.From, p.To), p => p.Key);

    private static string? Active(string seller, string buyer, DateOnly month, SecurityState? security)
    {
        if (!Pairs.TryGetValue((seller, buyer), out var key)) return null;
        var rule = EconomicHistory.Restrictions[key];
        if (month < rule.From || month >= rule.Until ||
            security?.LiftedRestrictions?.TryGetValue(key, out var lifted) == true && lifted <= month) return null;
        return key;
    }

    internal static bool CanLift(SecurityState? security, string issuer, string target, DateOnly on) =>
        Active(issuer, target, on, security) is { } key && EconomicHistory.Restrictions[key].Issuer == issuer;

    internal static SecurityState Lift(SecurityState security, string issuer, string target, DateOnly on)
    {
        if (Active(issuer, target, on, security) is not { } key ||
            EconomicHistory.Restrictions[key].Issuer != issuer) return security;
        return security with { LiftedRestrictions = (security.LiftedRestrictions ??
            System.Collections.Immutable.ImmutableDictionary<string, DateOnly>.Empty).SetItem(key, on) };
    }

    internal static double Fraction(string seller, string buyer, DateOnly month, TradeSector sector, SecurityState? security = null)
    {
        if (Active(seller, buyer, month, security) is not { } key) return 1;
        var rule = EconomicHistory.Restrictions[key];
        return sector switch
        {
            TradeSector.Services => rule.Services,
            TradeSector.Payments => rule.Payments,
            TradeSector.Energy => rule.Energy,
            TradeSector.Industry => rule.Industry,
            TradeSector.Investment => rule.Investment,
            _ => throw new ArgumentOutOfRangeException(nameof(sector))
        };
    }
}
