using WorldSim.Core;

namespace WorldSim.Simulation;

internal readonly record struct MiningClaim(double Assessed, double Withheld, double ExportSales)
{
    internal MiningClaim Scale(double factor) => new(Assessed * factor, Withheld * factor, ExportSales * factor);
}

internal readonly record struct FieldIncome(double InwardUsd, double OutwardUsd);

internal static class ResourceFinance
{
    // Property income from an externally operated field. Only current
    // production sold abroad can service the claims. Never create a second
    // barrel, customs declaration or export in the beneficiary's accounts.
    internal static FieldIncome[]? SharedOil(WorldState world, IReadOnlyDictionary<string, int> countries, PowerSystem? power)
    {
        if (power == null || power.Prices.Length == 0) return null;
        IReadOnlySet<string>? wars = null;
        List<(int Holder, int Operator, double Amount, double Available)>? claims = null;
        Dictionary<int, double>? requested = null;
        for (var i = 0; i < world.Countries.Length; i++)
        {
            var holder = world.Countries[i];
            if (holder.PublicAccounts?.Law.Taxes is not { SharedOil: { Length: > 0 } rights, ResourceRate: > 0 } terms ||
                holder.Institutions is { HasState: false } or { UsesMoney: false }) continue;
            wars ??= WarCoalition.HostilePairs(world.Security);
            foreach (var right in rights)
            {
                if (!countries.TryGetValue(right.Operator, out var j) || i == j ||
                    !power.Countries.TryGetValue(right.Operator, out var book) || book.Fuels.Length == 0 ||
                    book.Trade is not { SalesUsd: > 0 } trade || wars.Contains(BilateralDiplomacy.Key(holder.Id, right.Operator)))
                    continue;
                var producer = world.Countries[j];
                if (producer.Institutions is { HasState: false } or { UsesMoney: false }) continue;
                var oil = book.Fuels[0];
                var price = PowerMarket.FuelValue(0, power.Prices[0]);
                var market = Math.Min(oil.Exports * price, trade.SalesUsd);
                var value = oil.Production * price;
                if (value <= 0 || market <= 0) continue;
                var blocked = Math.Max(holder.Exposure?.PaymentBlock ?? 0, producer.Exposure?.PaymentBlock ?? 0);
                var access = TradeAccess.Fraction(producer.Id, holder.Id, world.Date, TradeSector.Payments, world.Security);
                var claim = value * right.Fraction * terms.ResourceRate.Value * Math.Clamp(access * (1 - blocked), 0, 1);
                if (claim <= 0) continue;
                var take = OilRate(producer.Id, producer.EconomyReport?.Petroleum, producer.PublicAccounts?.Law.Taxes.ResourceRate);
                var available = Math.Min(market, value * (1 - take));
                if (available <= 0) continue;
                (claims ??= []).Add((i, j, claim, available));
                requested ??= [];
                requested[j] = requested.GetValueOrDefault(j) + claim;
            }
        }
        if (claims == null || requested == null) return null;
        var paid = new FieldIncome[world.Countries.Length];
        // Prorate shortages across all owners before debiting the operator.
        foreach (var (i, j, claim, available) in claims)
        {
            var amount = claim * Math.Min(1, available / requested[j]);
            paid[i] = paid[i] with { InwardUsd = paid[i].InwardUsd + amount };
            paid[j] = paid[j] with { OutwardUsd = paid[j].OutwardUsd + amount };
        }
        return paid;
    }

    private static double OilRate(string country, PetroleumAccount? account, double? share) =>
        share.HasValue ? Math.Clamp(share.Value + (PetroleumEconomy.Take(country, account) -
            PetroleumEconomy.Take(country, null)), 0, .85) : PetroleumEconomy.Take(country, account);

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
            return OilRate(country, accountOil, share) * Value(0) + share * (Value(1) + Value(2));
        }
        if (country != null && ExporterProfile.For(country) is { } exporter)
            return PetroleumEconomy.Take(country, accountOil) * Value(0) + exporter.PublicTake * Value(1) + .03 * Value(2);
        return (country == null ? .09 : PetroleumEconomy.Take(country, accountOil)) * Value(0) + .065 * Value(1) + .03 * Value(2);
    }

    // The following settlement clears royalties on the last recorded
    // output of non-fuel mines. Value in USD millions, with no second sale
    // of ore or of the manufactured goods that contain it.
    internal static MiningClaim Mining(CountryState country)
    {
        if (country.PublicAccounts?.Law.Taxes.MineralTake is not > 0 || country.Progress is not { } activity)
            return default;
        double gross = 0, exported = 0;
        foreach (var m in activity.Minerals)
        {
            if (m.Extracted <= 0 || m.MinePrice <= 0) continue;
            gross += m.Extracted * m.MinePrice;
            // Inventory sold in a later period was already assessed on extraction.
            exported += Math.Clamp(m.Exported, 0, m.Extracted) * m.MinePrice;
        }
        // Trade and physical deliveries have different settlement boundaries.
        // Match only the overlapping part of actual paid sales, never orders.
        var sales = Math.Min(exported / 1e6, Math.Max(0, country.EconomyReport?.External.Other?.Sales ?? 0));
        var take = country.PublicAccounts.Law.Taxes.MineralTake;
        return new(gross / 1e6 * take, sales * take, sales);
    }

    internal static double Weight(RegionDefinition region) =>
        region.MonthlyOutputMillions * (RegionalProfile.Specialization(region.Id) switch { "Mining" => 3, "Energy" => 1.4, _ => 1 });

    // Only the passage of an annual budget can create a saving rule. Test
    // dependency against actual own-source receipts, including dividends from
    // public extractors but excluding grants and unrelated enterprise income.
    internal static ReservePolicy? Review(CountryState c, ReservePolicy? prior, FiscalPeriod? last,
        DateOnly date, bool crisis)
    {
        if (last is not { Months: 12 } || c.Institutions is { HasState: false } or { UsesMoney: false } ||
            c.Budget is not { } budget || c.PublicAccounts?.Endowment == true) return prior;
        var receipts = last.Charges.Revenue;
        var own = receipts.Total - receipts.Grants;
        var exposure = own <= 0 ? 0 : (receipts.Extraction + last.ResourceDividends) / own;
        var margin = own <= 0 ? -1 : (own - last.Charges.Spending) / own;
        var impaired = crisis || budget.PaymentArrears > 0 || last.Overdue?.Sum() > 0;
        if (prior == null)
        {
            if (exposure < .15 || impaired || margin < .01 || c.Assembly?.Caretaker == true) return null;
            var saving = Math.Clamp(.25 + .45 * exposure + .25 * margin, .25, .75);
            var access = Math.Clamp(c.Access?.FinancialAccess ?? .5, 0, 1);
            return new(date.Year, Math.Round(saving, 3), Math.Round(.2 + .6 * access, 3), .02);
        }
        // Distinct thresholds to pause and to resume. A bad year does not
        // destroy the portfolio or repeal its statutory withdrawal limit.
        var paused = impaired || (prior.Paused ? exposure < .08 || margin <= 0 : exposure < .05 || margin < -.05);
        return paused == prior.Paused ? prior : prior with { Paused = paused };
    }

    internal static double Saving(FiscalMandate? law, DateOnly month, double collected, double revenue)
    {
        if (law?.Reserve is not { Paused: false } rule || law.ProvisionalMonths > 0 ||
            law.Status is "Provisional" or "Shutdown" || law.EmergencyUntil > month) return 0;
        return rule.Share * Math.Max(0, collected - .02 * revenue);
    }

    // Value the foreign portfolio once, then release only the uncovered cash
    // requirement, including past invoices, before asking creditors for funds.
    internal readonly record struct Portfolio(double AssetsUsd, double Sale);
    internal static Portfolio Liquidate(double openingUsd, double drawLimit, double shortfall,
        double unitsPerDollar, double annualReturn)
    {
        if (openingUsd <= 0) return default;
        var assets = openingUsd * Math.Pow(1 + Math.Clamp(annualReturn, -.15, .12), 1d / 12);
        var sale = Math.Min(assets * unitsPerDollar * drawLimit, Math.Max(0, shortfall));
        return new(assets, sale);
    }

    // The treasury has already received the proceeds of any sale. Ring-fenced
    // deposits come only from the month's actual surplus after arrears.
    internal static BudgetAccounts Invest(BudgetAccounts budget, BudgetAccounts? prior, Portfolio portfolio,
        double saving, double abroad, double unitsPerDollar)
    {
        var liquid = Balance(prior?.StabilizationFund ?? 0, saving, budget, prior?.PaymentArrears ?? 0);
        var funded = Math.Min(saving, Math.Max(0, budget.Balance - (prior?.PaymentArrears ?? 0)));
        var deposit = portfolio.Sale > 0 || budget.PaymentArrears > 0 ? 0 : Math.Clamp(abroad, 0, 1) * Math.Min(liquid, Math.Max(0, funded));
        var purchase = deposit - portfolio.Sale;
        return budget with
        {
            ForeignFundUsd = Math.Max(0, portfolio.AssetsUsd + purchase / unitsPerDollar),
            ForeignFundPurchase = purchase,
            Cash = budget.Cash - deposit,
            StabilizationFund = Math.Max(0, liquid - deposit)
        };
    }

    internal static double Balance(double opening, double saving, BudgetAccounts budget, double priorArrears)
    {
        var surplus = Math.Max(0, budget.Balance - priorArrears);
        return Math.Clamp(opening + Math.Min(saving, surplus), 0, budget.Cash);
    }
}
