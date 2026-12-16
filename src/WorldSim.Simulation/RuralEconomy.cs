using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class RuralEconomy
{
    // Home produce leaves domestic stocks at the farm gate. It is not sold
    // through retailers and cannot be resold or counted as next month's wages.
    internal static (FoodAccess Access, double Purchases) Allocate(CountryState country, double demand,
        double available, double domestic, double aid, double purchasingCapacity, double ownShare)
    {
        var groups = country.EconomyReport?.Households.Groups;
        // Aid is consumed first. A surplus cannot turn into a second meal.
        var remaining = Math.Max(0, Math.Min(available, demand) - aid);
        var own = Math.Min(Math.Min(remaining, Math.Max(0, domestic)), demand * ownShare);
        var cash = Math.Max(0, purchasingCapacity);
        var market = Math.Max(0, available - aid - own);
        var lower = .09;
        var upper = .40;
        if (groups is { Length: 5 } incomes && incomes.Sum(g => g.Income) is > 0 and var total)
        {
            lower = Math.Clamp(incomes[0].Income / total, .025, .2);
            upper = Math.Clamp(incomes[4].Income / total, .2, .70);
        }
        // Households keep a larger share of their crops in the lower quintile.
        var low = Math.Min(.2 * demand, .31 * own);
        var mid = Math.Min(.6 * demand, .61 * own);
        var high = own - low - mid;
        double Claim(double need, double home, double income) =>
            Math.Min(Math.Max(0, need - home - aid * (need - home) / Math.Max(1e-12, demand - own)), cash * income);
        var a = Claim(.2 * demand, low, lower);
        var b = Claim(.6 * demand, mid, 1 - lower - upper);
        var c = Claim(.2 * demand, high, upper);
        var fill = Math.Min(1, market / Math.Max(1e-12, a + b + c));
        double Coverage(double share, double home, double claim) => Math.Clamp(
            (home + aid * (demand * share - home) / Math.Max(1e-12, demand - own) + fill * claim) / (share * demand), 0, 1);
        return (new(own, Coverage(.2, low, a), Coverage(.6, mid, b), Coverage(.2, high, c)), fill * (a + b + c));
    }

    internal static RuralConditions Services(RuralProfile? profile, RuralConditions? old, CountryObservation month,
        double health, double education, double investment, FoodAccess food, string? gateway, double access)
    {
        // Network extension uses the funded investment share. A connection is
        // distinct from the ability of the network to serve demand this month.
        double? Extend(double? last, double? opening, double quality)
        {
            if (last == null) return opening;
            var pace = Math.Clamp(investment, 0, .35) * (.02 + .08 * quality);
            return Math.Clamp(last.Value + (1 - last.Value) * pace / 12, 0, 1);
        }
        var electricity = Extend(old?.Electricity, profile?.Electricity, month.EnergyCoverage);
        if (old?.Electricity is { } connected && EconomicHistory.Development(month.CountryId) is { Connections: > 0 } plan)
        {
            var delivery = Math.Clamp(investment / (.18 + plan.ProjectShare), 0, 1) * month.EnergyCoverage;
            var expansion = plan.Connections * .83 * delivery * Math.Min(1, (1 - connected) / .2) / 12;
            electricity = Math.Min(1, Math.Max(electricity ?? connected, connected + expansion));
        }
        if (old?.Electricity is { } wired && EconomicHistory.Emerging(month.CountryId) is { Connections: > 0 } market)
        {
            var delivery = Math.Clamp(investment / .21, 0, 1) * month.EnergyCoverage;
            var expansion = market.Connections * delivery * Math.Clamp((1 - wired) / .16, 0, 1) / 12;
            electricity = Math.Min(1, Math.Max(electricity ?? wired, wired + expansion));
        }
        var water = Extend(old?.DrinkingWater, profile?.Water, .5 * (education + health));
        double? risk = null;
        long children = 0;
        if (profile?.Mortality is { Length: > 0 } series)
        {
            var year = Math.Clamp(month.Published.AddMonths(-1).Year - 2000, 0, series.Length - 1);
            // The life table already includes the opening service deficits.
            var change = .58 * (1 - food.Lower) + .25 * (1 - month.EnergyCoverage) +
                .45 * ((profile.Water ?? 0) - (water ?? 0)) + .3 * month.Shortfall;
            risk = Math.Clamp(series[year] * (1 + change), 0, .95);
            // Approximate a stationary cohort's monthly deaths, bounded by the
            // already settled ordinary deaths. Do not create a second mortality ledger.
            children = Math.Min(month.Deaths, (long)Math.Round(month.Births * risk.Value));
        }
        return new(electricity, water, children, risk, food.OwnConsumption, food.Lower, food.Middle, food.Upper, gateway, access);
    }
}
