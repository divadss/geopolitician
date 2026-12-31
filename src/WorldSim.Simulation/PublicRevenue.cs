using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

// Compute the common tax brackets and the collectible share of previously
// assessed debt once per jurisdiction, before assessing regional cash flow.
internal sealed record RevenuePlan(double Liability, double Relief, double Collection, double StandardRate,
    double ReducedRate, double Excise, double RecoveryBase, TaxClaim Recovery, ImmutableArray<double> Fifths,
    double ImportDuty, bool UpperBandsOnly = false, double PublicMargin = 0, double ExportMargin = 0, MiningClaim Minerals = default, double RentUsd = 0)
{
    internal RetailTaxBasis? Basket { get; init; }

    // The calibrated index already includes the opening tax wedge. Use the same
    // legal exemptions and collection rate as the retail ledger, on its two
    // taxable items only. Excise is per physical unit, not ad valorem.
    internal double RetailPriceFactor(double publicShare, double goodsPrice)
    {
        if (Basket is not { } basis || publicShare <= 0) return 1;
        var before = 1 + (basis.Standard + basis.Reduced) * publicShare;
        var after = 1 + (StandardRate + ReducedRate) * publicShare;
        var goods = (after * goodsPrice + Excise * publicShare) /
            Math.Max(1e-10, before * goodsPrice + basis.Excise * publicShare);
        return .25 + .35 * goods + .40 * after / before;
    }

    // The trade account also settles exports outside the industrial, primary
    // and visitor ledgers. Only their operating margin can pay local bills.
    // Cap the addition at the part of a normal margin still unrepresented.
    internal double MerchantIncome(MonthlyAccounts? prior, double weight)
    {
        if (prior == null || ExportMargin <= 0) return 0;
        var gap = PublicRevenue.MarginShare * prior.Production.Gdp - prior.BusinessOperatingSurplus - prior.ProductionEntitlement;
        return Math.Min(Math.Max(0, gap), ExportMargin * weight);
    }

    // Producers distribute current value added between wages, the owner's
    // entitlement and retained operating income. Use the last observed
    // production envelope before allocating any of this month's wages.
    internal static double PayrollDeduction(double share, double grossPay, double opening, MonthlyAccounts? prior)
    {
        if (share <= 0 || grossPay <= 0) return 0;
        var available = PublicRevenue.MarginShare * opening;
        if (prior is { Production: var p })
            available = p.Industry.ValueAdded + p.Services.ValueAdded + p.FoodDistribution + p.Energy - grossPay;
        var fromMargin = Math.Max(0, available) * Math.Min(1, share / .55);
        return Math.Max(0, share - fromMargin / grossPay);
    }

    internal TaxClaim Garnish(double weight, double payroll, double business)
    {
        if (RecoveryBase <= 0) return default;
        var claims = Recovery.Scale(weight / RecoveryBase);
        return new(Math.Min(claims.Households, .035 * Math.Max(0, payroll)),
            Math.Min(claims.Firms, .10 * Math.Max(0, business)));
    }
}

internal static class PublicRevenue
{
    internal const double MarginShare = .185;

    internal static TaxSchedule Open(CountryDefinition country, CountryState government,
        PublicReceipts receipts, double payroll, double output)
    {
        var profile = country.Fiscal!.Treasury!;
        var redistribution = (government.Institutions?.Practice.Axes.Redistribution ?? 50) / 100;
        // The budget covers twelve months. January payrolls and the price
        // basis of local purchases differ from the annual average.
        var index = Math.Clamp(1 + .50 * profile.Inflation, .97, 1.08);
        payroll *= index;
        var scale = profile.PersonalScale is { } initial ? initial with { ReferenceRate = country.IncomeTaxRate } : null;
        var allowance = scale == null ? .10 + .30 * redistribution : scale.Exemption / scale.Pay;
        var progression = .06 + .55 * redistribution;
        var compliance = Math.Clamp(1 - .45 * MarketDynamics.Informality(government), .70, .98);
        Span<double> fifths = stackalloc double[5];
        var (rate, _, upper) = Brackets(country, null, allowance, progression, 0, scale, fifths);
        var liability = rate * (scale == null ? country.IncomeTaxRate : 1);
        // Keep subnational levies only to the extent that the observed
        // budget perimeter includes them. They are separate from marginal
        // central brackets and cannot be added twice to the target yield.
        if (scale != null && profile.LocalTax > 0)
        {
            var gap = Math.Max(0, receipts.Income / Math.Max(1e-10, payroll * compliance) - liability);
            var additional = Math.Min(profile.LocalTax, gap);
            scale = scale with { AdditionalRate = additional };
            liability += additional;
        }
        var basePay = liability == 0 ? 1 : Math.Clamp(receipts.Income / Math.Max(1e-10,
            payroll * liability * compliance), 0, 1);
        var missing = Math.Max(0, receipts.Income / Math.Max(1e-10, payroll * compliance) - liability);
        var surcharge = Math.Clamp(missing / Math.Max(.04, upper), 0,
            Math.Max(0, .60 - (scale?.Bands.Max(b => b.Rate) ?? country.IncomeTaxRate * (1 + progression))));
        var insurance = receipts.Social + receipts.Health;
        var contribution = Math.Clamp(insurance / Math.Max(1e-10, payroll), 0, .38);
        var medical = insurance > 0 ? contribution * receipts.Health / insurance : 0;
        var purchases = Math.Clamp((country.OpeningDemand?.ConsumptionShare ?? .60) - .018, .12, 1.4) * output * index;
        var net = Math.Max(.55 * purchases, purchases - receipts.Standard - receipts.Reduced - receipts.Excise);
        var visitorBase = Math.Min(.15 * output, .67 * profile.Visitors * output);
        var visitorLevy = Math.Min(.55 * receipts.Standard, visitorBase * (profile.Standard ?? country.SalesTaxRate) * compliance);
        var implied = (receipts.Standard + receipts.Reduced - visitorLevy) / (net * compliance);
        var standard = profile.Standard ?? Math.Max(country.SalesTaxRate, Math.Min(.24, implied * 1.15));
        var reduced = profile.Reduced ?? .42 * standard;
        var concession = Math.Clamp(.12 + .22 * redistribution, .05,
            Math.Max(.05, Math.Min(.38, (.96 * standard - implied) / Math.Max(.001, standard - reduced))));
        var exempt = Math.Clamp(1 - concession - (implied - concession * reduced) /
            Math.Max(.001, standard), .02, .98 - concession);
        var retail = visitorLevy + (standard * (1 - concession - exempt) + concession * reduced) * net * compliance;
        // Indirect revenue also includes taxes on production and non-retail
        // transactions. Never raise a published VAT rate to fill that gap.
        // With no consumer levy the whole non-excise line is a
        // producer turnover assessment. The small residual cap below
        // belongs only to a mixed retail and production account.
        var production = Math.Clamp((receipts.Standard + receipts.Reduced - retail) /
            (.80 * output), 0, standard == 0 && reduced == 0 ? 1 : .07);
        var goods = country.Regions.Sum(r => r.MonthlyOutputMillions * r.IndustrialShare) * 12 / output;
        var excise = Math.Clamp(receipts.Excise / (net * Math.Clamp(goods, .12, .8) * compliance), 0, .30);
        // Taxable operating surplus is net of debt service. Capital is a
        // physical stock, valued in months of productive investment.
        var deductions = .12 + .10 * (1 - redistribution);
        // The levy reduces taxable profit before collection losses.
        // Producers owe it on gross activity. The 80% realisation factor
        // used for budget receipts must not reduce the assessed expense.
        var surplus = Math.Max(.001, MarginShare - production) * output;
        var capital = Math.Max(.03, country.OpeningDemand?.InvestmentShare ?? .18) * output / .005;
        var effective = Math.Clamp(receipts.Company / (surplus * (1 - deductions) * .81), 0, .50);
        var company = profile.Company ?? effective;
        var profit = company > 0 ? Math.Clamp(effective / company, 0, 1) : 0;
        var duty = ImportLevy(receipts.Customs, output * profile.Imports, output);
        var property = Math.Clamp(receipts.Property / (capital * .81), 0, .002);
        var rights = (profile.Concession?.Share ?? 0) * receipts.Total;
        var fees = Math.Clamp((receipts.Fees - rights) / (.81 * output), 0, .045);
        // In predominantly public industry part of the production margin
        // goes directly to the owner. Only the remainder can be a dividend
        // on profits after expenses and debt service.
        var ownership = Ownership(government);
        var direct = receipts.Dividends * StateProduction(government) * .92;
        var margin = Math.Clamp(direct / (output * .49 * Math.Max(.005, ownership)), 0, .55);
        var dividends = Math.Clamp((receipts.Dividends - direct) / (surplus * .81 * Math.Max(.005, ownership)), 0, .65);
        return new(allowance, progression, contribution - medical, medical, standard, reduced,
            concession, exempt, excise, company, property, fees, deductions, .70, .7, 36, basePay, dividends, surcharge, production, duty, profit)
        { PersonalScale = scale, PublicMargin = margin };
    }

    // Primary and contractual deliveries have their own customs ledgers.
    // Infer only the charge on the remaining merchandise. Both constants
    // are opening cross-section estimates, not monthly revenue guarantees.
    internal static double ImportLevy(double receipts, double imports, double output)
    {
        if (imports <= 0 || output <= 0) return 0;
        var residual = Math.Max(0, receipts - .004 * imports);
        return Math.Min(.42, residual / Math.Max(.03 * output, .545 * imports));
    }

    internal static double StateProduction(CountryState government) =>
        Math.Clamp((Ownership(government) - .40) / .40, 0, 1);

    private static double Ownership(CountryState government)
    {
        var ownership = government.Institutions?.Practice.Ownership.Industry;
        return ownership == null ? .2 : Math.Clamp(ownership.Public / Math.Max(.001, ownership.Total), 0, 1);
    }

    // Marginal rates apply only to the part over a threshold. A deduction
    // reduces the base, a non-refundable credit reduces the final bill.
    internal static double Liability(EarningsScale scale, double annualPay, double multiplier, out double relief)
    {
        var taxable = Math.Max(0, annualPay - scale.Exemption);
        double total = 0, gross = 0;
        var bands = scale.Bands;
        for (var i = 0; i < bands.Length; i++)
        {
            var band = bands[i];
            if (annualPay <= band.Floor) break;
            var limit = i + 1 == bands.Length ? annualPay : bands[i + 1].Floor;
            var rate = Math.Clamp(multiplier * band.Rate, 0, .75);
            total += Math.Max(0, Math.Min(limit, taxable) - band.Floor) * rate;
            gross += (Math.Min(limit, annualPay) - band.Floor) * rate;
        }
        total = Math.Max(0, total - scale.Credit);
        relief = gross - total;
        return total;
    }

    internal static EarningsScale? Index(EarningsScale? previous, EconomicReport? report)
    {
        if (previous == null) return null;
        var prices = Math.Clamp(1 + (report?.Inflation ?? 0), .90, 2.5);
        var pay = Math.Clamp(1 + (report?.AnnualWageGrowth ?? prices - 1), .80, 2.5);
        return previous with
        {
            Pay = previous.Pay * pay,
            Credit = previous.Credit * prices,
            Exemption = previous.Exemption * prices,
            Bands = [.. previous.Bands.Select(b => b with { Floor = b.Floor * prices })]
        };
    }

    // Equal population fifths. Observed thresholds are in annual units.
    // Where the central schedule is incomplete, use relative pay instead.
    private static (double Liability, double Relief, double Upper) Brackets(CountryDefinition country, CountryState? state,
        double allowance, double progression, double surcharge, EarningsScale? scale, Span<double> fifths)
    {
        var shares = country.OpeningDemand?.IncomeShares;
        var observed = state?.EconomyReport?.Households.Groups;
        double total = 0;
        if (observed is { Length: 5 } groups)
            foreach (var group in groups) total += Math.Max(0, group.Income + group.DirectTax);
        double due = 0, relief = 0, premium = 0;
        for (var i = 0; i < 5; i++)
        {
            var share = shares is { Count: 5 } ? shares[i] : i switch
            {
                0 => .065,
                1 => .115,
                2 => .16,
                3 => .23,
                _ => .43
            };
            if (total > 0)
            {
                var g = observed!.Value[i];
                share = .70 * share + .30 * Math.Max(0, g.Income + g.DirectTax) / total;
            }
            var bottom = Math.Min(share, .2);
            premium += share - bottom;
            if (scale != null)
            {
                var policy = state?.IncomeTaxRate ?? scale.ReferenceRate;
                var factor = scale.ReferenceRate > 0 ? policy / scale.ReferenceRate : 1;
                var baseDue = Liability(scale, share * 5 * scale.Pay, factor, out var saved);
                var levy = (scale.AdditionalRate * factor + (scale.ReferenceRate == 0 ? policy : 0)) * share;
                fifths[i] = baseDue / (5 * scale.Pay) + levy + surcharge * (share - bottom);
                due += fifths[i];
                relief += saved / (5 * scale.Pay);
                continue;
            }
            var exempt = Math.Min(bottom, allowance * .2);
            var higher = Math.Max(0, share - .36);
            var bracket = (bottom - exempt) * (1 - progression) + share - bottom + higher * progression;
            fifths[i] = Math.Max(0, bracket + surcharge * (share - bottom));
            due += fifths[i];
            relief += exempt * (1 - progression);
        }
        if (due > 0)
            for (var i = 0; i < 5; i++) fifths[i] /= due;
        return (due, relief, premium);
    }

    internal static RevenuePlan Assess(CountryDefinition country, CountryState c, PublicAccounts accounts, double weight, double exchangeRate)
    {
        var s = accounts.Law.Taxes;
        Span<double> shares = stackalloc double[5];
        // A zero tax at the average wage may coexist with taxed upper bands.
        var upperOnly = s.PersonalScale?.ReferenceRate == 0 && c.IncomeTaxRate == 0;
        var marginal = s.PersonalScale != null ? (upperOnly || c.IncomeTaxRate > 0 ? s.UpperSurcharge : 0) :
            c.IncomeTaxRate > 0 ? s.UpperSurcharge / c.IncomeTaxRate : 0;
        var (due, relief, _) = Brackets(country, c, s.Allowance, s.Progression, marginal, s.PersonalScale, shares);
        if (s.PersonalScale != null && c.IncomeTaxRate > 0)
        {
            due /= c.IncomeTaxRate;
            relief /= c.IncomeTaxRate;
        }
        var enforcement = Capacity(c, s);
        var collection = Collection(c, enforcement);
        var standard = c.SalesRate(country.SalesTaxRate);
        var reform = 1 + .04 * c.Effect("Tax reform");
        var reduced = Math.Min(standard, s.Reduced * reform);
        RetailTaxBasis? basket = null;
        if (s.Basket is { } reference && c.Institutions is not ({ HasState: false } or { UsesMoney: false }))
        {
            var old = Math.Clamp(reference.Standard * reform, 0, 1);
            basket = new(old * (1 - s.ConcessionShare - s.ExemptShare) * collection,
                Math.Min(old, reference.Reduced * reform) * s.ConcessionShare * collection, reference.Excise * collection);
        }
        var balance = default(TaxClaim);
        if (accounts.Taxes is { } history)
            foreach (var claim in history.Claims) balance += claim;
        var recovery = Math.Clamp(.003 + .042 * Math.Pow(enforcement, 2) *
            (1 - .75 * (c.EconomyReport?.Funding?.Stress ?? 0)), .004, .09);
        // Other imports are cleared at the following close. Exclude services,
        // primary fuel, food and industrial bills already charged at delivery.
        var imports = c.EconomyReport?.External.Other is { } orders
            ? (orders.Equipment + orders.Inputs + orders.ConsumerGoods) * exchangeRate
            : weight * country.Fiscal!.Treasury!.Imports * .64;
        var levy = weight <= 0 ? 0 : c.EconomyReport?.Merchandise is { } market
            ? market.Duties * exchangeRate / weight : s.ImportLevy * Math.Max(0, imports) / weight;
        var mines = ResourceFinance.Mining(c);
        var sales = (c.EconomyReport?.External.Other?.Sales ?? 0) - mines.ExportSales;
        var rent = LicenceIncome.ResortRent(c, sales);
        // A re-export draws on foreign inventory. Its full invoice is a sale
        // but cannot also generate the margin of a domestic producer.
        var domestic = Math.Max(0, sales - rent - (c.EconomyReport?.Merchandise?.Reexports ?? 0));
        var margin = weight > 0 ? domestic * exchangeRate * MarginShare / weight : 0;
        return new(due * s.TaxablePay, relief * s.TaxablePay, collection,
            standard * (1 - s.ConcessionShare - s.ExemptShare) * collection,
            reduced * s.ConcessionShare * collection, s.Excise * collection,
            weight, balance.Scale(recovery), [.. shares], levy, upperOnly, s.PublicMargin * Ownership(c), margin, mines, rent)
        { Basket = basket };
    }

    internal static double Capacity(CountryState c, TaxSchedule s) =>
        Math.Clamp(s.Enforcement + .004 * ((c.Society?.Administration ?? 55) - 55)
            - .003 * ((c.Politics?.Power.Corruption ?? 35) - 35)
            - .22 * (c.PublicAccounts?.Delay(BudgetChapter.Administration) ?? 0), .1, 1);

    internal static double Collection(CountryState c, double enforcement) =>
        Math.Clamp(1 - (.80 - .50 * enforcement) * MarketDynamics.Informality(c), .45, .99);

    // Keep cohorts by assessment month. Recover first, then expire the remaining
    // balance of the oldest cohort. Never recognise uncollected amounts as cash.
    internal static TaxSettlement Close(DateOnly month, CountryState c, RevenuePlan plan,
        double collected, double relief, TaxClaim assessed, TaxClaim recovered)
    {
        var book = c.PublicAccounts!;
        var cohorts = book.Taxes?.Claims ?? [];
        var limit = book.Law.Taxes.LimitationMonths;
        var ledger = ImmutableArray.CreateBuilder<TaxClaim>(Math.Min(cohorts.Length + 1, limit));
        double writtenOff = 0, outstanding = assessed.Total;
        var left = recovered;
        for (var i = 0; i < cohorts.Length; i++)
        {
            var claim = cohorts[i];
            var remaining = new TaxClaim(Math.Max(0, claim.Households - left.Households), Math.Max(0, claim.Firms - left.Firms));
            left = new(Math.Max(0, left.Households - claim.Households), Math.Max(0, left.Firms - claim.Firms));
            if (cohorts.Length - i >= limit) writtenOff += remaining.Total;
            else
            {
                ledger.Add(remaining);
                outstanding += remaining.Total;
            }
        }
        ledger.Add(assessed);
        return new(month, c.IncomeTaxRate, c.SalesRate(book.Law.Taxes.Standard), collected + assessed.Total,
            collected, relief, recovered.Total, writtenOff, outstanding, plan.Fifths, ledger.MoveToImmutable(),
            book.BeforeTransfer is { } prior ? prior.Claims - (book.Taxes?.Outstanding ?? 0) : 0);
    }
}
