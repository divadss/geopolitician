using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class ResourceFinance
{
    // Physical fuel output is valued in million USD/TWh. Refined oil and power
    // are downstream products, so they never attract a second extraction levy.
    internal static double Assessment(PowerSystem power, PowerAccount account, string? country = null,
        PetroleumAccount? accountOil = null, double? resourceRate = null)
    {
        double Value(int i) => account.Fuels[i].Production * PowerMarket.FuelValue(i, power.Prices[i]);
        if (country != null && resourceRate is { } share)
        {
            // The effective opening share includes distributions and producer
            // taxes. Subsequent ownership and operating stress alter the take.
            var change = PetroleumEconomy.Take(country, accountOil) - PetroleumEconomy.Take(country, null);
            return Math.Clamp(share + change, 0, .85) * Value(0) + share * (Value(1) + Value(2));
        }
        if (country != null && ExporterProfile.For(country) is { } exporter)
            return PetroleumEconomy.Take(country, accountOil) * Value(0) + exporter.PublicTake * Value(1) + .03 * Value(2);
        return (country == null ? .09 : PetroleumEconomy.Take(country, accountOil)) * Value(0) + .065 * Value(1) + .03 * Value(2);
    }

    // The following settlement clears royalties on the last recorded
    // output of non-fuel mines. Value in USD millions, with no second sale
    // of ore or of the manufactured goods that contain it.
    internal static double Mining(CountryState country)
    {
        if (country.PublicAccounts?.Law.Taxes.MineralTake is not > 0 || country.Progress is not { } activity)
            return 0;
        double gross = 0;
        foreach (var m in activity.Minerals)
            gross += Math.Max(0, m.Extracted) * Math.Max(0, m.WorldPrice) / 1e6;
        return gross * country.PublicAccounts.Law.Taxes.MineralTake;
    }

    internal static double Weight(RegionDefinition region) =>
        region.MonthlyOutputMillions * (RegionalProfile.Specialization(region.Id) switch { "Mining" => 3, "Energy" => 1.4, _ => 1 });

    // Ring-fenced liquid reserves are included in Treasury cash, never counted
    // as a new receipt. Only banked taxes can be saved, after arrears and expenses.
    internal static double Saving(string id, DateOnly month, double collected, double revenue)
    {
        var rate = id switch
        {
            "RUS" when month.Year >= 2004 => .5,
            "KAZ" when month.Year >= 2001 => .5,
            "NOR" => .75,
            "AZE" when month.Year >= 2001 => .55,
            _ when ExporterProfile.For(id) is { } profile && month.Year >= profile.FundYear => .45,
            _ => 0
        };
        return rate * Math.Max(0, collected - .02 * revenue);
    }

    // Purchase a foreign portfolio only from this month's funded savings.
    // Reinvest its return in USD and record a sale as financing, never as tax.
    internal static BudgetAccounts Invest(string id, DateOnly month, BudgetAccounts budget, BudgetAccounts? prior,
        double saving, double unitsPerDollar, double annualReturn)
    {
        var opening = prior?.ForeignFundUsd ?? 0;
        var active = ExporterProfile.For(id) is { } profile && month.Year >= profile.FundYear;
        if (!active && opening == 0) return budget;
        var assets = opening * Math.Pow(1 + Math.Clamp(annualReturn, -.15, .12), 1d / 12);
        var deposit = active ? .6 * Math.Min(budget.StabilizationFund, Math.Min(saving,
            Math.Max(0, budget.Balance - (prior?.PaymentArrears ?? 0)))) : 0;
        // A sale replenishes the liquid buffer after a shortfall, available next month.
        var sale = Math.Min(assets * unitsPerDollar * .02, Math.Max(0, -budget.Balance - budget.Cash));
        return budget with
        {
            ForeignFundUsd = assets + (deposit - sale) / unitsPerDollar,
            ForeignFundPurchase = deposit - sale,
            Cash = budget.Cash - deposit + sale,
            StabilizationFund = budget.StabilizationFund - deposit + sale
        };
    }

    internal static double Balance(double opening, double saving, BudgetAccounts budget, double priorArrears)
    {
        var surplus = Math.Max(0, budget.Balance - priorArrears);
        return Math.Clamp(opening + Math.Min(saving, surplus), 0, budget.Cash);
    }
}
