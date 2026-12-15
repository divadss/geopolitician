using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class EconomicFinance
{
    // Conditional credit is a ceiling. Only a draw in the settled financing account becomes debt.
    private static double Tranche(TreasuryReport? treasury, double output) =>
        treasury is { ProgramMonths: > 0 } ? Math.Max(0, output) * .025 : 0;

    public static FiscalPolicy Review(FiscalPolicy plan, SovereignCredit credit, EconomicReport report, double output, double openingOutput = 0, BondMaturities? maturities = null, bool member = true)
    {
        var t = report.Treasury;
        var line = member ? Tranche(t, output) : 0;
        var rollover = BondMaturities.Reconcile(maturities, t)?.Due ?? (t.ShortBonds / 12 + t.MediumBonds / 60 + t.LongBonds / 180);
        var debt = t.ShortBonds + t.MediumBonds + t.LongBonds;
        // Maturities without market access are extended on existing terms.
        // The conditional line does not restore access to private refinancing.
        var stress = report.Funding?.Stress ?? 0;
        var limit = credit.Limit * (1 - .85 * stress);
        var access = Math.Clamp(limit / Math.Max(.001, output * SovereignCredit.NormalAccess), 0, 1);
        var repriced = debt > 0 ? access * Math.Min(1, rollover / debt) : 0;
        var risk = t.Rating switch { "D" => .07, "CCC" => .045, "B" => .018, "BB" => .008, _ => 0 };
        var currency = Math.Min(.03, Math.Max(0, report.External.ExchangePressure) * t.ForeignCurrency / Math.Max(.001, debt));
        var rate = Math.Min(.75, credit.NewRate + risk + currency + .05 * stress);
        var coupon = credit.OutstandingCoupon * (1 - repriced) + rate * repriced;
        if (t.Restructured > 0) coupon *= .86;
        var scale = openingOutput > 0 ? output / openingOutput : 1;
        var realGrowth = Math.Clamp(scale / Math.Max(.01, report.History[^1].Prices) - 1, 0, 4);
        var benefits = Math.Max(1, scale) * plan.FlexibleTransfers + scale * (report.Funding?.TransferShare ?? 0) / .03;
        return plan with
        {
            CivilFunding = plan.CivilFunding * (line > 0 ? .97 : 1) * (1 + .32 * realGrowth),
            FlexibleTransfers = benefits,
            Credit = credit with { Limit = limit + line, FundLimit = line, NewRate = rate, OutstandingCoupon = coupon }
        };
    }

    internal static double AnnualNominal(System.Collections.Immutable.ImmutableArray<EconomicPoint> history,
        double openingMonth, double? currentMonth = null)
    {
        var months = currentMonth.HasValue ? 11 : 12;
        var count = Math.Min(months, history.Length);
        var total = (currentMonth ?? 0) + (months - count) * openingMonth;
        for (var i = 1; i <= count; i++) total += history[^i].Nominal;
        return total;
    }

    // External sovereign claims use a single USD account. The same principal is
    // owed to foreign holders regardless of changes in the domestic quote.
    internal static CountryState Revalue(CountryState opening, CountryState settled,
        CurrencyState before, CurrencyState after, double fundDraw)
    {
        if (settled.Budget is not { } budget || opening.Institutions?.HasState == false) return settled;
        var prior = opening.EconomyReport?.Treasury;
        var old = opening.ForeignPrincipal;
        var openness = opening.Institutions?.Practice.Axes.InternationalOpenness ?? 55;
        var share = before.Id == "USD" ? 0 : (.08 + .003 * openness) * (.8 - .005 * openness);
        var rate = before.UnitsPerDollar;
        var openingForeign = old?.Principal * rate ?? (before.Id == "USD" ? 0 : prior?.ForeignCurrency ?? opening.Debt * share);
        var fund = old?.FundPrincipal * rate ?? (before.Id == "USD" ? 0 : prior?.FundBalance ?? 0);
        // Official loans are repaid first. Remaining redemptions are pro rata.
        var redemption = Math.Max(0, budget.PrincipalRepaid - fund);
        var retained = 1 - Math.Clamp(redemption / Math.Max(1e-8, opening.Debt - fund), 0, 1);
        var newFund = before.Id == "USD" ? 0 : Math.Max(0, fund - budget.PrincipalRepaid) + fundDraw;
        var balance = Math.Max(0, openingForeign - fund) * retained + newFund +
            Math.Max(0, budget.NewBorrowing - fundDraw) * share;
        var principal = Math.Clamp(balance, 0, Math.Max(0, settled.Debt)) / rate;
        var delta = principal * (after.UnitsPerDollar - rate);
        var account = new ForeignPrincipal("USD", principal, Math.Min(principal, newFund / rate), after.UnitsPerDollar, delta);
        return settled with { Debt = Math.Max(0, settled.Debt + delta), ForeignPrincipal = account };
    }

    public static TreasuryReport Treasury(CountryState country, TaxReceipts receipts, double output, double openingOutput,
        double education, double health, double research, double defense, double? annualNominal = null, bool member = true)
    {
        var prior = country.EconomyReport?.Treasury;
        var b = country.Budget;
        var debt = country.Debt;
        var ratio = debt / Math.Max(1e-8, annualNominal ?? output * 12);
        var line = member ? Tranche(prior, openingOutput) : 0;
        // Only exposed maturities suffer a funding stop. Forced extensions remain
        // in outstanding debt, without adding a second borrowing or a cash receipt.
        var stress = country.EconomyReport?.Funding?.Stress ?? 0;
        var marketLimit = Math.Max(0, (b?.BorrowingLimit ?? 0) - line);
        var access = Math.Clamp(marketLimit / Math.Max(.001, openingOutput * SovereignCredit.NormalAccess), 0, 1);
        var previousDebt = prior is null ? 0 : prior.ShortBonds + prior.MediumBonds + prior.LongBonds;
        var retired = Math.Min(previousDebt, b?.PrincipalRepaid ?? 0);
        var retained = previousDebt > 0 ? Math.Max(0, previousDebt - retired - (b?.DebtRelief ?? 0) +
            (country.ForeignPrincipal?.Revaluation ?? 0)) / previousDebt : 0;
        var maturities = BondMaturities.Reconcile(country.Maturities, prior);
        var shortDue = (maturities?.ShortTerm[0] ?? (prior?.ShortBonds ?? 0) / 12) * retained;
        var mediumDue = (maturities?.MediumTerm[0] ?? (prior?.MediumBonds ?? 0) / 60) * retained;
        var longDue = (maturities?.LongTerm[0] ?? (prior?.LongBonds ?? 0) / 180) * retained;
        // Foreign holders and a small share of domestic creditors may refuse renewal.
        // Official stabilization loans are outside this market.
        var foreignShare = previousDebt > 0 ? (prior!.ForeignHeld - prior.FundBalance) / previousDebt : 0;
        var exposed = shortDue * stress * (1 - access) * Math.Clamp(.12 + foreignShare, 0, 1);
        var liquid = (b?.Cash ?? 0) + Math.Max(0, (b?.BorrowingLimit ?? 0) - (b?.NewBorrowing ?? 0));
        // The retired principal is already excluded from shortDue.
        var forced = Math.Max(0, exposed - liquid);
        // An unpaid supplier invoice alone is not a sovereign default.
        var distressed = b is { PaymentArrears: > 0, Interest: > 0, InterestPaid: { } paid } &&
            paid < b.Interest * .95;
        var months = distressed || forced > .03 * output ? (prior?.DistressMonths ?? 0) + 1 : 0;
        var score = ratio + 3 * (b?.NewBorrowingRate ?? 0) + Math.Min(.8, months * .12);
        var rating = months >= 3 ? "D" : score switch
        {
            < .35 => "AAA",
            < .55 => "AA",
            < .75 => "A",
            < 1 => "BBB",
            < 1.25 => "BB",
            < 1.65 => "B",
            _ => "CCC"
        };
        var newDebt = b?.NewBorrowing ?? 0;
        var draw = new SovereignCredit(0, 0, b?.BorrowingLimit ?? 0, 0, line).Draw(newDebt);
        var position = country.ForeignPrincipal;
        var fund = position is { FundPrincipal: > 0 } ? Math.Min(debt, position.FundPrincipal * position.ExchangeRate)
            : Math.Min(debt, Math.Max(0, (prior?.FundBalance ?? 0) - (b?.PrincipalRepaid ?? 0)) + draw);
        var eligible = country.Assembly?.Caretaker != true && country.Institutions?.HasState != false;
        var program = !member ? 0 : eligible && months == 3 && prior?.ProgramMonths is not > 0 ? 12 : Math.Max(0, (prior?.ProgramMonths ?? 0) - 1);
        var shortTerm = (prior?.ShortBonds ?? 0) * retained;
        var medium = (prior?.MediumBonds ?? 0) * retained;
        var longTerm = (prior?.LongBonds ?? 0) * retained;
        var refinancing = shortDue + mediumDue + longDue - forced;
        var issued = Math.Max(0, debt - shortTerm - medium - longTerm + refinancing);
        shortTerm = shortTerm - shortDue + issued * Math.Clamp(.15 + score * .14, .15, .55);
        medium = medium - mediumDue + issued * .36;
        var extended = months == 3 || b?.DebtRelief > 0 ? .55 * shortTerm : 0;
        shortTerm = Math.Clamp(shortTerm - extended, 0, debt);
        medium = Math.Clamp(medium, 0, debt - shortTerm);
        var openness = country.Institutions?.Practice.Axes.InternationalOpenness ?? 55;
        var held = fund + (debt - fund) * (.08 + .003 * openness);
        var foreign = position == null ? fund + (held - fund) * (.8 - .005 * openness)
            : Math.Min(debt, position.Principal * position.ExchangeRate);
        held = Math.Max(held, foreign);
        var civilian = Math.Max(0, (b?.PublicConsumption ?? 0) - (b?.PublicMaintenance ?? 0) - defense);
        var schools = civilian * (.15 + education * .1);
        var hospitals = civilian * (.18 + health * .12);
        var subsidies = civilian * (country.Development?.Policy.Priority == "Innovation" ? .09 : .04);
        return new(receipts, country.SalesTaxCollected * .15, (country.Institutions?.Practice.Axes.Redistribution ?? 50) >= 50,
            MarketDynamics.Informality(country), schools, hospitals, civilian - schools - hospitals - subsidies,
            subsidies, research, held, foreign, shortTerm, medium, Math.Max(0, debt - shortTerm - medium), refinancing,
            rating, months, fund, draw, program, ratio, extended, forced, annualNominal, ExternalPrincipal: position);
    }

    public static FinancialSystem Finance(CountryState country, HousingMarket housing, double foreignAssets,
        double foreignFunding, double risk, double output)
    {
        var b = country.Banking?.Balance;
        var prior = country.EconomyReport?.Finance;
        var loans = b?.Loans ?? 0;
        var deposits = b?.Deposits ?? 0;
        var rate = country.Banking?.NewLoanRate ?? 0;
        var housingShare = Math.Clamp(.18 + .12 * housing.Price - .28 * rate, .1, .52);
        var mortgages = Math.Clamp((prior?.Mortgages ?? loans * housingShare) * .97 + loans * housingShare * .03, 0, loans * .6);
        var consumer = Math.Min(loans - mortgages, loans * Math.Clamp(.15 - rate * .2, .04, .16));
        var insurance = Math.Clamp((country.Institutions?.Practice.Axes.ExecutiveChecks ?? 60) / 140 + .2, .2, .9);
        var insolvent = b?.Equity < 0;
        var stress = Math.Clamp((b?.NonperformingShare ?? 0) - .12 + .3 * risk +
            (country.Banking?.LiquidityConstrained == true ? .08 : 0) + (insolvent ? .2 : 0), 0, 1);
        var run = Math.Min(.08, Math.Max(0, stress - .1) * (1 - insurance) * .28);
        var boom = loans > 10 * output && (country.Banking?.Flows?.NewLoans ?? 0) > .05 * output;
        var shock = Math.Clamp(.002 * risk + .005 * Math.Max(0, housing.MortgageBurden - .35) +
            (housing.Phase == "Correction" ? .001 : 0) + (prior?.CreditBoom == true && !boom ? .0006 : 0), 0, .02);
        return new(loans - mortgages - consumer, consumer, mortgages, deposits * insurance, foreignAssets, foreignFunding,
            risk, run, shock, boom, insolvent ? "Insolvent" : run > 0 ? "Deposit flight" :
            country.Banking?.CapitalConstrained == true ? "Capital constrained" : "Normal");
    }

    internal static double FinancialOpenness(CountryState country) =>
        (country.Institutions?.Practice.Axes.InternationalOpenness ?? 60) / 100 * (country.Access?.FinancialAccess ?? 1);

    public static ExternalAccounts External(CountryState country, double output, double exports, double imports, double income,
        double transfers, double inward, double outward, double? inflation, double openingInflation, bool peg, double energy, double developmentFinance = 0,
        double pegPolicySpread = 0)
    {
        var previous = country.EconomyReport?.External;
        var axes = country.Institutions?.Practice.Axes;
        var independence = (axes?.ExecutiveChecks ?? 60) / 100;
        var openness = FinancialOpenness(country);
        var target = Math.Clamp(.015 + .012 * (1 - independence) + .12 * Math.Max(0, openingInflation - .02), .012, .075);
        var credibility = Math.Clamp(.96 * (previous?.Credibility ?? (.5 + .4 * independence)) +
            .04 * Math.Max(0, .96 - 2 * Math.Abs((inflation ?? target) - target)), .12, 1);
        var risk = Math.Min(.08, (country.Budget?.PaymentArrears > 0 ? .035 : 0) +
            (country.Banking?.CapitalConstrained == true ? .012 : 0) + Math.Max(0, .65 - credibility) * .1);
        var balance = exports - imports + income + transfers + inward - outward + developmentFinance;
        var desired = -.78 * balance * openness - output * risk * openness;
        // For pegs the same rate pressure enters portfolio demand and reserve
        // intervention instead of moving the quote. Positive demand attracts funds.
        if (peg)
            desired -= output * MarketDynamics.InterestRateEffect(pegPolicySpread, openness) / MarketDynamics.ExchangePressureResponse;
        var stock = previous?.ReservesUsd ?? country.InheritedReservesUsd ?? Math.Max(imports * 4, output * (.3 + .6 * openness));
        var flow = balance + desired;
        var interventionShare = Math.Max(peg ? .95 : .35, 1 - (country.Access?.FinancialAccess ?? 1));
        var intervention = Math.Clamp(-flow * interventionShare, -Math.Max(0, (peg ? 12 : 2) * output - stock), stock);
        var reserves = stock - intervention;
        var portfolio = -balance - intervention;
        var pressure = Math.Clamp((portfolio - desired) / Math.Max(1e-8, output), -.25, .25);
        var floating = previous?.FloatingAfterCrisis == true || peg && reserves < .01 * output && pressure > .05 && risk > .02;
        var regime = inflation switch
        {
            null => "Building history",
            < 0 => "Deflation",
            > .08 when country.Development?.Observation.Employment < .9 => "Stagflation",
            > .08 => "High inflation",
            _ => "Moderate inflation"
        };
        return new(exports, imports, income, transfers, inward, outward, portfolio, reserves, intervention,
            target, independence, credibility, openness, pressure, floating, Math.Clamp(1 + .8 * (1 - energy), .8, 2), regime);
    }
}
