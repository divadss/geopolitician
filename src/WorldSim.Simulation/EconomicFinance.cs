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
        // Foreign bids affect the auction once, before the government actually borrows.
        var demand = t.ForeignBidShare > 0 || report.Links != null ? t.ForeignBidShare - .20 : 0;
        if (report.BalanceSheet is { } holders && debt > 0)
            demand += Math.Clamp((holders.Banks + holders.PensionFunds + holders.Insurers) / debt * .36
                + 6 * holders.Purchases / debt - .4 * stress, -.15, .38);
        var limit = credit.Limit * (1 - .85 * stress) * (1 + .35 * demand);
        if (report.Links is { } links)
        {
            limit *= (.45 + .55 * links.Bonds.Access) * (1 + .06 * links.Defence.Conversion);
            demand += .08 * (links.Bonds.DomesticDemand - .65);
        }
        var access = Math.Clamp(limit / Math.Max(.001, output * SovereignCredit.NormalAccess), 0, 1);
        var risk = t.Rating switch { "D" => .07, "CCC" => .045, "B" => .018, "BB" => .008, _ => 0 };
        var currency = Math.Min(.03, Math.Max(0, report.External.ExchangePressure) * t.ForeignCurrency / Math.Max(.001, debt));
        var rate = Math.Clamp(credit.NewRate + risk + currency + (report.ExportCycle?.Spread ?? 0) + .05 * stress - .022 * demand, 0, .75);
        if (report.BalanceSheet is { Easing: true } && stress < .15)
            rate = Math.Max(.001, rate * .52);
        if (report.Links?.Bonds is { } curve && debt > 0)
            rate = .9 * rate + .1 * (curve.ShortRate * t.ShortBonds + curve.MediumRate * t.MediumBonds
                + curve.LongRate * t.LongBonds) / debt;
        var coupon = credit.OutstandingCoupon * (t.Restructured > 0 ? .86 : 1);
        var scale = openingOutput > 0 ? output / openingOutput : 1;
        var realGrowth = Math.Clamp(scale / Math.Max(.01, report.History[^1].Prices) - 1, 0, 4);
        var benefits = Math.Max(1, scale) * plan.FlexibleTransfers + scale * (report.Funding?.TransferShare ?? 0) / .03;
        return plan with
        {
            CivilFunding = plan.CivilFunding * (line > 0 ? .97 : 1) * (1 + .32 * realGrowth),
            FlexibleTransfers = benefits * (1 + .12 * (report.Links?.LivingPressure ?? 0)),
            Credit = credit with
            {
                Limit = limit + line,
                FundLimit = line,
                NewRate = rate,
                OutstandingCoupon = coupon,
                Due = Math.Min(rollover, debt),
                MarketAccess = access
            }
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
        // Foreign investors also buy local-currency bonds. Deep domestic
        // markets issue only a small fraction of new debt in dollars.
        if (before.Id != "USD" && EconomicHistory.Advanced(opening.Id) is { } issuer)
            share *= .45 * (1 - issuer.ReserveDemand);
        if (before.Id != "USD" && old == null && prior == null)
            share = EconomicHistory.OpeningFinance(opening.Id).ForeignCurrency ?? share;
        if (prior != null && before.Id != "USD" && opening.EconomyReport?.Links is { } history)
        {
            // New loans only. An exchange shock cannot change the currency
            // of principal already outstanding.
            share *= Math.Clamp(1 + .6 * (history.Bonds.ForeignDemand - .2)
                - .5 * history.Fx.Shortage, .35, 1.4);
            share = Math.Clamp(share, 0, 1);
        }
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

    // Cash redemption settles this month's maturities first. A separate
    // buyback larger than that instalment or a payment without a schedule
    // (legacy saves) is shared across the outstanding stock as before.
    internal static double CarryFactor(CountryState country, double openingDebt, BondMaturities? calendar, out double scheduled)
    {
        var retired = Math.Min(openingDebt, country.Budget?.PrincipalRepaid ?? 0);
        scheduled = calendar != null && calendar == country.Maturities && retired <= calendar.Due ? retired : 0;
        var basis = openingDebt - scheduled;
        return basis <= 0 ? 0 : Math.Max(0, openingDebt - retired - (country.Budget?.DebtRelief ?? 0)
            + (country.ForeignPrincipal?.Revaluation ?? 0)) / basis;
    }

    // The total carrying factor already includes debt relief. Remove
    // the pro rata share before charging a negotiated cancellation to
    // the surviving official instalments only.
    internal static double OfficialCarry(CountryState country, BondMaturities? calendar,
        double retained, double debtAfterScheduled)
    {
        if (country.Budget is not { OfficialRelief: > 0 } budget || calendar?.Official is not { } loans ||
            debtAfterScheduled <= 0) return retained;
        var remaining = loans.Roll(1, double.MaxValue, double.MaxValue)?.Total ?? 0;
        if (remaining <= 0) return 0;
        var share = Math.Min(1, remaining / debtAfterScheduled);
        return Math.Max(0, retained - (1 - share) * budget.OfficialRelief / remaining);
    }

    // Do not put official instalment loans on the same renewal cycle
    // as short tradable paper. Amortization approximates annual turnover
    // between five and fifteen years. Arrears are still outstanding.
    internal static (double Medium, double Long) OpeningLoans(OpeningIssues? profile, double stock)
    {
        if (profile == null || stock <= 0) return default;
        var longShare = Math.Clamp((.20 - profile.Amortization) / (.20 - 1d / 15), 0, 1);
        var longer = Math.Max(profile.Concessional, profile.Official * longShare);
        return (stock * Math.Max(0, profile.Official - longer), stock * (longer + profile.Unsettled));
    }

    public static TreasuryReport Treasury(CountryState country, TaxReceipts receipts, double output, double openingOutput,
        double education, double health, double research, double defense, double? annualNominal = null, bool member = true,
        OpeningIssues? opening = null)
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
        // A successor's first close has an inherited payment schedule but
        // no previous national flow report. Retain the original due dates.
        var inherited = prior == null && country.InheritedReservesUsd.HasValue ? country.Maturities : null;
        var shortOpening = prior?.ShortBonds ?? inherited?.ShortTerm.Sum() ?? 0;
        var mediumOpening = prior?.MediumBonds ?? inherited?.MediumTerm.Sum() ?? 0;
        var longOpening = prior?.LongBonds ?? inherited?.LongTerm.Sum() ?? 0;
        var previousDebt = shortOpening + mediumOpening + longOpening;
        var maturities = inherited ?? BondMaturities.Reconcile(country.Maturities, prior);
        var due = maturities?.Due ?? 0;
        var retained = CarryFactor(country, previousDebt, maturities, out var scheduled);
        var rolling = Math.Max(0, due - scheduled) * retained;
        var shortDue = due > 0 ? rolling * maturities!.ShortTerm[0] / due : 0;
        // Foreign holders and a small share of domestic creditors may refuse renewal.
        // Official stabilization loans are outside this market.
        var foreignShare = previousDebt > 0 && prior != null ? (prior.ForeignHeld - prior.FundBalance) / previousDebt : 0;
        var exposed = shortDue * stress * (1 - access) * Math.Clamp(.12 + foreignShare, 0, 1);
        var liquid = (b?.Cash ?? 0) + Math.Max(0, (b?.BorrowingLimit ?? 0) - (b?.NewBorrowing ?? 0));
        // The retired principal is already excluded from shortDue.
        var forced = Math.Max(0, exposed - liquid);
        // An unpaid supplier invoice alone is not a sovereign default.
        var distressed = b is { PaymentArrears: > 0, Interest: > 0, InterestPaid: { } paid } &&
            paid < b.Interest * .95;
        var months = distressed || forced > .03 * output ? (prior?.DistressMonths ?? 0) + 1 : 0;
        var score = ratio + 3 * (b?.NewBorrowingRate ?? 0) + Math.Min(.8, months * .12);
        var advanced = EconomicHistory.Advanced(country.Id);
        double bids = 0;
        if (advanced != null)
        {
            var confidence = country.EconomyReport?.External.Credibility ?? .88;
            var mismatch = Math.Clamp((prior?.ForeignCurrency ?? 0) / Math.Max(.001, previousDebt), 0, 1);
            var service = Math.Clamp((b?.Interest ?? 0) / Math.Max(.001, b?.Revenue ?? 0), 0, 1);
            var quality = Math.Clamp(confidence * (1 - stress) * (1 - mismatch), 0, 1);
            score = ratio * (1 - .60 * quality) + .68 * service + .35 * mismatch + .42 * stress +
                .15 * months + .65 * (b?.NewBorrowingRate ?? 0) - .14 * advanced.ReserveDemand * quality;
            var spread = (b?.NewBorrowingRate ?? 0) - (country.EconomyReport?.Inflation ?? .02);
            bids = Math.Clamp((.12 + .25 * advanced.ReserveDemand + .16 * quality + Math.Clamp(spread, -.05, .06))
                * quality * Math.Clamp(1.3 - .6 * score, .05, 1), .01, .7);
        }
        // Deep deposit markets can meet a larger share of domestic issuance.
        if (country.Banking is { } system && previousDebt > 0)
        {
            var savings = system.Balance.Deposits / Math.Max(1, output * 12);
            var homeBias = Math.Clamp((savings - .75) * .75, 0, .8) * (1 - stress);
            bids *= 1 - homeBias;
        }
        if (bids > 0 && country.EconomyReport?.Links is { } auction)
            bids = .85 * bids + .15 * auction.Bonds.ForeignDemand;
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
        var shortTerm = (shortOpening - (maturities?.ShortTerm[0] ?? 0)) * retained + forced;
        var medium = (mediumOpening - (maturities?.MediumTerm[0] ?? 0)) * retained;
        var refinancing = Math.Max(0, rolling - forced);
        var issued = Math.Max(0, debt - (previousDebt - due) * retained - forced);
        if (previousDebt == 0 && prior == null && inherited == null && opening != null)
        {
            var loans = OpeningLoans(opening, Math.Max(0, debt - newDebt));
            issued = Math.Max(0, issued - loans.Medium - loans.Long);
            medium += loans.Medium;
        }
        var slope = country.EconomyReport?.Links?.Bonds is { } yields
            ? Math.Clamp(yields.LongRate - yields.ShortRate - .012, -.05, .06) : 0;
        shortTerm += issued * Math.Clamp(.15 + score * .14 + slope, .15, .55);
        medium += issued * .36;
        var extended = months == 3 || b?.DebtRelief > 0 ? .55 * shortTerm : 0;
        shortTerm = Math.Clamp(shortTerm - extended, 0, debt);
        medium = Math.Clamp(medium, 0, debt - shortTerm);
        var openness = country.Institutions?.Practice.Axes.InternationalOpenness ?? 55;
        var held = fund + (debt - fund) * (.08 + .003 * openness);
        if (prior == null && EconomicHistory.OpeningFinance(country.Id).ForeignHeld is { } initialHeld)
            held = fund + initialHeld * (debt - fund);
        // Change ownership only as debt rolls or new bonds are issued. This
        // does not change denomination or add a second balance-of-payments flow.
        if (advanced != null && previousDebt > 0)
        {
            var continuing = Math.Max(0, debt - fund - issued);
            held = fund + continuing * Math.Clamp(foreignShare, 0, 1) + Math.Min(debt - fund, issued) * bids;
        }
        var foreign = position == null ? fund + (held - fund) * (.8 - .005 * openness)
            : Math.Min(debt, position.Principal * position.ExchangeRate);
        // The outstanding official book is a floor on external holdings.
        // Foreign ownership and foreign denomination are separate attributes.
        var official = opening != null && previousDebt == 0 ? opening.Official * Math.Max(0, debt - newDebt) :
            maturities?.Official?.Roll(OfficialCarry(country, maturities, retained, previousDebt - scheduled),
                medium, Math.Max(0, debt - shortTerm - medium))?.Total ?? 0;
        held = Math.Max(Math.Max(held, foreign), Math.Min(debt, official + fund));
        var civilian = Math.Max(0, (b?.PublicConsumption ?? 0) - (b?.PublicMaintenance ?? 0) - defense);
        var schools = civilian * (.15 + education * .1);
        var care = country.Progress?.Care;
        var hospitals = civilian * (.18 + health * .12 +
            (care == null ? 0 : .16 * care.Burden + .05 * care.Treatment * care.Hiv));
        var subsidies = civilian * (country.Development?.Policy.Priority == "Innovation" ? .09 : .04);
        var excise = country.SalesTaxCollected * .15;
        var progressive = (country.Institutions?.Practice.Axes.Redistribution ?? 50) >= 50;
        var administration = civilian - schools - hospitals - subsidies;
        if (country.PublicAccounts is { Months.Length: > 0 } ledger)
        {
            var amounts = ledger.Months[^1].Charges;
            schools = amounts.Amount(BudgetChapter.Education);
            hospitals = amounts.Amount(BudgetChapter.Healthcare);
            administration = amounts.Amount(BudgetChapter.Administration) + amounts.Amount(BudgetChapter.PublicOrder);
            subsidies = amounts.Amount(BudgetChapter.Economy);
            research = amounts.Amount(BudgetChapter.Research);
            excise = amounts.Revenue.Excise;
            progressive = ledger.Law.Taxes.Progression > .15;
        }
        return new(receipts, excise, progressive,
            MarketDynamics.Informality(country), schools, hospitals, administration,
            subsidies, research, held, foreign, shortTerm, medium, Math.Max(0, debt - shortTerm - medium), refinancing,
            rating, months, fund, draw, program, ratio, extended, forced, annualNominal, ExternalPrincipal: position)
        { ForeignBidShare = bids };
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
        var exposureRisk = country.Progress?.Review?.Affairs?.Production;
        var shock = Math.Clamp(.003 * (exposureRisk?.Defaults ?? 0) + .006 * (exposureRisk?.Correction ?? 0)
            + .002 * (exposureRisk?.Refinancing ?? 0) + .002 * risk + .005 * Math.Max(0, housing.MortgageBurden - .35) +
            (housing.Phase == "Correction" ? .001 : 0) + (prior?.CreditBoom == true && !boom ? .0006 : 0), 0, .02);
        if (foreignAssets + foreignFunding > 0)
        {
            var foreign = foreignAssets + foreignFunding;
            var mismatch = Math.Abs(foreignAssets - foreignFunding) / Math.Max(.001, foreign);
            var fx = Math.Abs(country.EconomyReport?.External.ExchangePressure ?? 0);
            var exposure = Math.Clamp(risk + mismatch * fx + (prior?.ForeignRisk ?? 0) * .15, 0, 1)
                * Math.Clamp(foreign / Math.Max(.001, output), 0, 1);
            run = Math.Min(.08, run + .035 * Math.Max(0, exposure - .08) * (1 - insurance));
            shock = Math.Min(.02, shock + .003 * exposure);
        }
        // For solvent, unconstrained banks, net movements below one basis
        // point of deposits fall within routine monthly churn. Outstanding
        // requests and dated withdrawals are settled separately in Prepare.
        if (run < .0001 && !insolvent && country.Banking is { CapitalConstrained: false, LiquidityConstrained: false })
            run = 0;
        return new(loans - mortgages - consumer, consumer, mortgages, deposits * insurance, foreignAssets, foreignFunding,
            risk, run, shock, boom, insolvent ? "Insolvent" : run > 0 ? "Deposit flight" :
            country.Banking?.CapitalConstrained == true ? "Capital constrained" : "Normal");
    }

    // At accession the old parity buffer can be exchanged for ordinary
    // portfolio assets. Keep liquid cover for external settlements. The
    // portfolio transaction offsets the sale, without changing net wealth.
    internal static ExternalAccounts JoinCurrencyArea(ExternalAccounts accounts, NationalYear? prior)
    {
        var imports = prior is { Months: 12, Imports: > 0 } ? prior.Imports / 12 : accounts.ImportsUsd;
        if (imports <= 0) return accounts;
        var sale = Math.Min(.70 * accounts.LiquidUsd, Math.Max(0, accounts.LiquidUsd - 1.5 * imports));
        return accounts with
        {
            ReservesUsd = accounts.ReservesUsd - sale,
            InterventionUsd = accounts.InterventionUsd + sale,
            PortfolioUsd = accounts.PortfolioUsd - sale
        };
    }

    internal static double FinancialOpenness(CountryState country) =>
        (country.Institutions?.Practice.Axes.InternationalOpenness ?? 60) / 100 * (country.Access?.FinancialAccess ?? 1);

    // Machinery and farm inputs ordered through established suppliers.
    // Annual receipts smooth the harvest. These orders still compete for
    // goods and financing, and do not enter trade until delivery.
    internal static double FarmOrders(double exports, double imports, double reserves, double share, double links)
    {
        if (imports <= 0 || share <= 0) return 0;
        var receipts = Math.Clamp((exports / imports - .35) / .40, 0, 1);
        var liquidity = Math.Clamp((12 * reserves / imports - 1) / 3, 0, 1);
        return links * receipts * liquidity * Math.Min(.26, .08 + 1.35 * share);
    }

    // Importers can expand when receipts cover their orders and reserves
    // are ample. Ration the discretionary basket before essential supplies.
    internal static double FarmImportScale(double exports, double imports, double reserves, double access,
        double importShare, double targetMonths, double? farmOutput, CalibrationParameters? parameters = null)
    {
        if (imports <= 0) return 1;
        var cover = 12 * reserves / imports;
        var earnings = Math.Clamp((exports / imports - .4) / .55, 0, 1);
        // An exceptional official buffer, e.g. for maturing dollar debt,
        // is not available to finance routine private purchases. Marketed
        // farm output limits how much equipment the sector can absorb.
        var freeCover = Math.Max(0, cover - Math.Max(0, targetMonths - 6));
        var scale = Math.Clamp((farmOutput ?? .22) / .22, .25, 1.5);
        var expansion = Math.Clamp((freeCover - 1.5) / 4, 0, 1) * (.20 + .80 * earnings) * scale;
        // Only a broad residual import basket has room for additional
        // cancellations beyond the normal liquidity and credit checks.
        var discretionary = Math.Clamp((importShare - .24) / .16, 0, 1);
        var rationing = discretionary * Math.Clamp((2.5 - cover) / 1.6, 0, 1) * (1 - .35 * earnings);
        var p = parameters ?? CalibrationParameters.Default;
        return 1 + access * (p.FarmExpansion * expansion - p.FarmRationing * rationing);
    }

    internal static double NetworkDepth(string group, double smallMarket, double turnover)
    {
        // A producer already processing a large imported basket has limited
        // room to add the same intermediate goods to another supply chain.
        var depth = 1.28 + .56 * smallMarket;
        var headroom = Math.Clamp(1 - turnover, 0, 1);
        return group switch
        {
            "advanced" => depth * (.65 + .5 * headroom),
            "industrializing" => depth * (.30 + .93 * headroom),
            "resources" or "agrarian" => depth * (1.05 + 1.45 * headroom),
            _ => depth * (.42 + 1.85 * headroom)
        };
    }

    // The two CFA central banks pool FX separately. One decision per
    // currency after national settlement, with no change to the parity.
    internal static void SettleReservePool(CountryState[] countries, int[] members)
    {
        if (members.Length < 2) return;
        static double Turnover(CountryState country)
        {
            var year = country.Progress?.Review?.Annual;
            return year is { Months: 12, Imports: > 0 } ? year.Imports / 12 : country.EconomyReport!.External.ImportsUsd;
        }
        double imports = 0, stock = 0, receipts = 0, net = 0;
        foreach (var i in members)
        {
            var a = countries[i].EconomyReport!.External;
            imports += Turnover(countries[i]);
            stock += a.LiquidUsd;
            receipts += a.ExportsUsd + a.InvestmentInUsd + Math.Max(0, a.TransfersUsd);
            net += a.TradeUsd + a.TransfersUsd + a.InvestmentInUsd - a.InvestmentOutUsd;
        }
        // Only a fraction of settled proceeds is converted. Use excess
        // cover to smooth a shortfall before drawing on working balances.
        var gap = 3 * imports - stock;
        var purchase = Math.Min(Math.Max(0, gap) / 36, Math.Min(.05 * receipts, Math.Max(0, net + .035 * receipts)));
        var sale = Math.Min(Math.Max(0, -net - .035 * receipts), Math.Max(0, stock - 2 * imports) / 24);
        if (purchase + sale <= 0) return;
        foreach (var i in members)
        {
            var report = countries[i].EconomyReport!;
            var a = report.External;
            // Allocate purchases by payment needs, sales by the outstanding
            // claim on the pool. Members cannot sell more than their share.
            var change = (imports > 0 ? purchase * Turnover(countries[i]) / imports : 0) -
                (stock > 0 ? sale * a.LiquidUsd / stock : 0);
            countries[i] = countries[i] with
            {
                EconomyReport = report with
                {
                    External = a with
                    {
                        ReservesUsd = a.ReservesUsd + change,
                        PortfolioUsd = a.PortfolioUsd + change,
                        InterventionUsd = a.InterventionUsd - change
                    }
                }
            };
        }
    }

    // The maturity ledger does not separate denominations. Apply the
    // share due within one year to the outstanding dollar principal.
    internal static double AnnualDollarRedemptions(TreasuryReport? treasury, BondMaturities? maturities)
    {
        if (treasury?.ExternalPrincipal is not { Currency: "USD", Principal: > 0 } position) return 0;
        var debt = treasury.ShortBonds + treasury.MediumBonds + treasury.LongBonds;
        if (debt <= 0) return 0;
        var schedule = BondMaturities.Reconcile(maturities, treasury)!;
        var due = treasury.ShortBonds;
        for (var i = 0; i < 12; i++)
            due += schedule.MediumTerm[i] + schedule.LongTerm[i];
        return position.Principal * Math.Clamp(due / debt, 0, 1);
    }

    // Use the short-term debt component of the IMF reserve adequacy
    // metric on the recorded dollar exposure. Once annual turnover is
    // available, aim to cover 30% even with limited market integration.
    // Limit the eligible exposure to a quarter of normal purchases.
    internal static double RedemptionCover(TreasuryReport? treasury, BondMaturities? maturities,
        double monthlyImports, bool hasTradeYear, double integration)
    {
        var share = hasTradeYear ? .30 + .70 * integration : integration;
        if (share <= 0 || monthlyImports <= 0) return 0;
        var due = AnnualDollarRedemptions(treasury, maturities);
        return share * Math.Min(3, due / monthlyImports);
    }

    // A liquidity target is not a source of funds. During a trade deficit
    // ring-fence the operating, seasonal and refinancing needs. Banks can
    // offer only the funded share of the remaining purchases for conversion.
    internal static double FundedCover(double target, double committed, double exportCover) =>
        target - Math.Max(0, target - committed) * (1 - Math.Clamp(exportCover, 0, 1));

    internal static double ClearedShare(double netted, double turnover) =>
        turnover > 0 ? Math.Clamp(netted / turnover, 0, 1) : 0;

    // A past price explosion alone cannot keep a currency impaired once
    // inflation, the parallel premium and confidence have normalised.
    internal static double OfficialWindow(FinancialCrisis? crisis, double confidence, bool shared)
    {
        if (shared || crisis == null) return 1;
        var collapse = Math.Clamp(Math.Log10(Math.Max(1, crisis.PriceMultiplier / 2)) / Math.Log10(50), 0, 1);
        var stress = crisis.Hyperinflation ? 1 : Math.Clamp(3 * crisis.MonthlyInflation +
            crisis.ParallelPremium + Math.Max(0, .55 - confidence) * 2, 0, 1);
        return 1 - .966 * collapse * stress;
    }

    public static ExternalAccounts External(CountryState country, double output, double exports, double imports, double income,
        double transfers, double inward, double outward, double? inflation, double openingInflation, bool peg, double energy, double developmentFinance = 0,
        double pegPolicySpread = 0, bool band = false, bool euroMember = false, double globalStress = 0,
        bool commonCurrency = false, double integration = 0, double bookedProfit = 0, bool currencyBoard = false,
        double fundPurchaseUsd = 0, DateOnly? calibratedMonth = null, double reserveDeposit = 0,
        CalibrationParameters? parameters = null, double fieldIncomeUsd = 0, DateOnly? settlementMonth = null,
        double internalTradeUsd = 0)
    {
        var previous = country.EconomyReport?.External;
        var axes = country.Institutions?.Practice.Axes;
        var independence = (axes?.ExecutiveChecks ?? 60) / 100;
        var openness = FinancialOpenness(country);
        var target = Math.Clamp(.015 + .012 * (1 - independence) + .12 * Math.Max(0, openingInflation - .02), .012, .075);
        var credibility = Math.Clamp(.96 * (previous?.Credibility ?? (.5 + .4 * independence)) +
            .04 * Math.Max(0, .96 - 2 * Math.Abs((inflation ?? target) - target)), .12, 1);
        var memory = country.EconomyReport?.Links?.Cycle;
        if (memory != null) credibility = Math.Max(.12, credibility - .016 * Math.Max(0, memory.Distrust - .03));
        var risk = Math.Min(.08, (country.Budget?.PaymentArrears > 0 ? .035 : 0) +
            (country.Banking?.CapitalConstrained == true ? .012 : 0) + Math.Max(0, .65 - credibility) * .1);
        // Profit booked through a financial centre changes taxable income,
        // but the matching private claim does not pass through the FX market.
        var cashIncome = income - bookedProfit;
        // Remove the directly deposited portion of the loan from private
        // currency supply. It remains in net borrowing on the financial account.
        // Payments within a currency area still settle the national current
        // account. They require no spot conversion, even if the two parties
        // have different capital controls or appetites for holding reserves.
        var balance = exports - imports - internalTradeUsd + cashIncome + transfers + inward - outward + developmentFinance - reserveDeposit;
        // Only settled Treasury purchases need currency. Reinvested returns
        // stay offshore. The net purchase is part of portfolio flows below.
        var privateFinancing = -.78 * balance * openness;
        var desired = privateFinancing - output * risk * openness - fundPurchaseUsd;
        if (memory != null)
        {
            var instability = Math.Clamp((40 - country.GovernmentSupport) / 40, 0, 1);
            // Only material distress motivates foreign transfers. Domestic
            // refinancing friction by itself need not move capital abroad.
            var flightRisk = instability * (1 - credibility) + Math.Max(0, memory.Distrust - .03)
                + Math.Max(0, memory.CreditScar - .05);
            desired -= output * Math.Min(.08, .045 * flightRisk) * openness;
        }
        // For pegs the same rate pressure enters portfolio demand and reserve
        // intervention instead of moving the quote. Positive demand attracts funds.
        var interestFlow = peg || band
            ? -output * MarketDynamics.InterestRateEffect(pegPolicySpread, openness) / MarketDynamics.ExchangePressureResponse
            : 0;
        desired += interestFlow;
        var stock = previous?.ReservesUsd ?? country.InheritedReservesUsd ?? Math.Max(imports * 4, output * (.3 + .6 * openness));
        // Capital flows respond to market access and risk. Accumulation is limited
        // by actual inflows and import cover, never a free addition to reserves.
        var emerging = EconomicHistory.Emerging(country.Id);
        var managed = emerging is { Capital: > 0 };
        if (managed)
            desired += output * emerging!.Capital * openness * credibility * Math.Max(0, 1 - 14 * risk);
        var advanced = EconomicHistory.Advanced(country.Id);
        var haven = !peg && !commonCurrency && !euroMember ? AlpineEconomy.Haven(country) : 0;
        desired += output * AlpineEconomy.HavenDemand(haven, globalStress, credibility * openness);
        if (advanced != null && !peg)
        {
            // Reserve issuers can finance deficits with domestic-currency liabilities.
            var confidence = credibility * openness * Math.Max(0, 1 - 14 * risk);
            // The same unmet payment cannot be financed in full by both
            // private investors and reserve managers. Portfolio demand for
            // reserve assets beyond the shortfall is independent of trade.
            desired += Math.Max(0, -balance - privateFinancing) * advanced.ReserveDemand * confidence;
            desired += output * .012 * advanced.ReserveDemand * confidence;
            // Managed floats attract short-term capital while building a
            // precautionary buffer. The incentive fades with import cover.
            var accumulation = Math.Max(0, advanced.Intervention - .5);
            var buffer = Math.Max(0, 1 - stock / Math.Max(1, 24 * imports));
            desired += output * .34 * accumulation * confidence * buffer;
        }
        if (country.EconomyReport?.Petroleum is { } oil)
            desired -= output * (.031 * oil.InvestorRisk + .018 * oil.Dollarization + .025 * oil.Stress) *
                (1 - .6 * oil.ExchangeControls + oil.Leakage);
        if (country.EconomyReport?.ExportCycle is { } cycle)
            desired -= output * cycle.FlightShare;
        var flight = Math.Min(1, (country.Progress?.Course?.Flight ?? 0) +
            .45 * (country.Politics?.Direction?.MarketShock ?? 0));
        desired -= output * .035 * flight;
        // Exporters and investors sell part of their FX receipts to rebuild a buffer.
        // Match purchases with a financial inflow, bounded by actual gross receipts.
        var confidenceFactor = credibility * (1 - flight) * Math.Clamp(1 - 20 * risk, 0, 1);
        var receipts = exports + inward + Math.Max(0, cashIncome) + Math.Max(0, transfers);
        var demand = .5 * (imports + (previous?.ImportsUsd ?? imports));
        // Import cover responds to the balance of trade and the volatility
        // of receipts. Rebuild more slowly when a deficit absorbs the inflow.
        var margin = (exports - imports) / Math.Max(.001, imports + exports);
        var volatility = Math.Clamp(Math.Abs((previous?.ExportsUsd ?? exports) - exports) /
            Math.Max(.001, demand), 0, 1);
        var monthsOfCover = 3.5 + EconomicPeers.CoverAdjustment(country.Id) + 2 * openness + (peg || managed ? 1.5 : 0) +
            .45 * volatility + .75 * NationalReviewModel.Policy(country, "Resilience");
        // A temporary collapse in imports need not eliminate the operating
        // buffer. Smooth the target with the last completed calendar year.
        var settled = country.Progress?.Review?.Annual;
        var normal = settled is { Months: 12, Imports: > 0 } ? settled.Imports / 12 : demand;
        var procurement = demand + (.4 + .25 * integration) * (normal - demand);
        var reliance = Math.Clamp(1 - procurement / Math.Max(.001, .32 * output), 0, 1);
        var precaution = integration * (managed ? .15 : 1) * (1 - flight);
        monthsOfCover += precaution * (1 + 3 * reliance);
        // An established managed float needs less additional cover once
        // short-term trade credit is available, particularly in closed markets.
        if (managed && !peg && !band)
            monthsOfCover -= integration * Math.Max(0, monthsOfCover - 5);
        // Keep some liquid assets for maturing dollar debt as access to
        // external financing develops. This changes targets, never receipts.
        var refinancing = !commonCurrency && !euroMember && procurement > 0
            ? RedemptionCover(country.EconomyReport?.Treasury, country.Maturities, procurement,
                settled is { Months: 12, Imports: > 0 }, integration)
            : 0;
        // Seasonal export earnings must also finance imports between
        // harvests. Use recorded farm employment as the exposure.
        var seasonal = EconomicPeers.Group(country.Id) == "agrarian" && !commonCurrency && !euroMember
            ? Math.Clamp((RuralProfile.For(country.Id)?.Farm ?? 0) * 1.5, 0, 1) : 0;
        // Below half the import bill, sustained export earnings leave
        // little room to carry additional liquid assets across years.
        // Look through individual harvest months when a full year exists.
        var exportFunding = settled is { Months: 12, Imports: > 0 } ? settled.Exports / settled.Imports :
            exports / Math.Max(.001, procurement);
        var fundingMargin = Math.Clamp(2 * exportFunding - 1, 0, 1);
        var fundedCover = FundedCover(monthsOfCover, 3, exportFunding);
        // Only a completed year can establish a persistent gap. Reduce the
        // discretionary target as access develops, before earmarking funds
        // for dollar maturities and seasonal purchases. Below half cover no
        // export earnings are free for further precautionary accumulation.
        if (settled is { Months: 12, Imports: > 0 } && monthsOfCover > 3)
            monthsOfCover -= (monthsOfCover - 3) * integration * (1 - fundingMargin);
        var freightCover = commonCurrency || euroMember ? 0 :
            InputSecurity.LiquidityMonths(country.Development?.Stocks, procurement) * fundingMargin;
        var seasonalCover = 2 * seasonal * integration * fundingMargin;
        monthsOfCover += refinancing + seasonalCover + freightCover;
        fundedCover = Math.Min(monthsOfCover, fundedCover + refinancing + seasonalCover + freightCover);
        // After the currency collapse, dollar notes circulating privately
        // cannot be treated as central bank reserves. Only a small operating
        // balance is convertible through the official window.
        var officialShare = OfficialWindow(country.EconomyReport?.Crisis, credibility, commonCurrency || euroMember);
        var dollarized = officialShare < 1;
        if (dollarized)
        {
            monthsOfCover *= officialShare;
            fundedCover *= officialShare;
        }
        var drawingRights = Math.Min(stock, previous?.DrawingRightsUsd ?? 0);
        var gasWindow = country.Id == "BOL" && calibratedMonth is { Year: >= 2005 } && !commonCurrency && !euroMember;
        var decline = gasWindow ? Math.Clamp((calibratedMonth.GetValueOrDefault().Year - 2014) / 4d, 0, 1) : 0;
        if (gasWindow)
        {
            monthsOfCover += 5 * (1 - decline);
            fundedCover += 5 * (1 - decline);
        }
        // Opposite invoices clear in both directions. They still count in gross
        // trade, but only the outstanding balance needs spot currency. Keep a
        // buffer against the loss of a counterparty or non-renewal next month.
        var netted = country.EconomyReport?.Merchandise?.Netted ?? 0;
        var matchedImports = ClearedShare(netted, previous?.ImportsUsd ?? 0);
        var matchedExports = ClearedShare(netted, previous?.ExportsUsd ?? 0);
        var reserveGoal = procurement * fundedCover * (1 - .55 * matchedImports) + drawingRights;
        var gap = Math.Max(0, reserveGoal - stock);
        var shortage = Math.Clamp(gap / Math.Max(.001, reserveGoal), 0, 1);
        // Before financial integration, trade credit needs collateral above
        // near-term bills. Managed programmes already attract capital above.
        // Using normal turnover limits the benefit of postponing orders.
        var collateral = stock / Math.Max(.001, Math.Max(normal, procurement));
        var initialAccess = managed ? 0 : .85 * Math.Clamp((collateral - 2) / 1.5, 0, 1);
        var access = Math.Clamp((initialAccess + (1 - initialAccess) * integration) * shortage *
            (country.Access?.FinancialAccess ?? 1), 0, 1);
        var capacity = Math.Min((.12 + .25 * access) * receipts, (.045 + .09 * access) * output) * confidenceFactor;
        var remainingCapacity = capacity;
        // Debt service and current purchases take priority over discretionary
        // reserve accumulation when import cover is poor. An exceptional
        // allocation or a hard parity is handled separately.
        var conversion = Math.Min(capacity, gap / (18 - 12 * access) * (1 + .35 * margin));
        if (!peg && !currencyBoard && !commonCurrency && !euroMember && procurement > 0)
            conversion *= .6 + .4 * Math.Clamp(stock / (3 * procurement), 0, 1);
        // Advanced floats already have a separate asset demand and intervention
        // rule. A member of a common currency has no national import-cover target.
        var buildBuffer = !commonCurrency && !euroMember && previous != null && (advanced == null || peg || band);
        // Track the revolving fraction of existing private financing. The
        // gross draw is already in desired, only repayments are incremental.
        var tradePrincipal = previous?.TradeCredit?.OutstandingUsd ?? 0;
        var repaid = Math.Min(tradePrincipal, Math.Max(tradePrincipal / 6, Math.Min(tradePrincipal, .12 * exports)));
        var drawn = 0d;
        if (buildBuffer)
        {
            // Credit covers part of an import deficit. Keep the principal in
            // the financial account, separate from the current trade balance.
            // Seasonal credit can bridge a lean season once the financial
            // market is established. The extension requires receipts and
            // expires as cover recovers. Stress also reduces actual access.
            var bridge = seasonal * integration * .25 * Math.Clamp((4 - collateral) / 2, 0, 1);
            var credit = Math.Min(Math.Max(0, -balance), Math.Min((.25 + bridge) * imports, (.5 + bridge) * receipts));
            if (gasWindow) conversion = Math.Min(gap, conversion + .08 * exports * confidenceFactor);
            conversion *= (1 - decline) * (dollarized ? officialShare : 1);
            var financing = .68 * access * confidenceFactor * credit * (1 - decline);
            desired += conversion + financing;
            remainingCapacity = Math.Max(0, remainingCapacity - conversion);
            if (parameters != null)
                drawn = Math.Min(Math.Max(0, receipts - tradePrincipal + repaid), parameters.CreditShare * financing);
        }
        desired -= repaid;
        desired -= output * .012 * (country.Exposure?.PaymentBlock ?? 0);
        var flow = balance + desired;
        var interventionShare = Math.Max(peg ? .95 : managed && flow > 0 ? .85 : .35, 1 - (country.Access?.FinancialAccess ?? 1));
        var ceiling = peg ? 12 * output : managed ? Math.Clamp(12 * imports, 2 * output, 4 * output) : 2 * output;
        var available = stock;
        if (!commonCurrency && !euroMember && exports > .15 * output)
        {
            // Reserve capacity grows with trade exposure, but only a
            // managed rate warrants routine large-scale FX intervention.
            var exposure = Math.Clamp((exports / Math.Max(.001, output) - .15) * 2, 0, 1);
            var management = Math.Clamp(1 - openness + (managed ? .55 : 0), 0, 1);
            ceiling += exposure * management * Math.Max(0, (peg ? 8 : 9) * imports - ceiling);
            if (!peg && !managed) interventionShare = Math.Max(interventionShare, .35 + .27 * exposure * management);
        }
        if (advanced != null && !peg)
        {
            interventionShare = advanced.Intervention;
            var opening = EconomicHistory.Commerce(country.Id)?.Reserves ?? 0;
            // Under a float, routine operations use a fraction of the existing
            // buffer. A funding shock can still force larger sales.
            // The initial dollar balance becomes a weaker guide as trade
            // expands. An issuer whose own currency is widely held abroad
            // can meet a larger share of payments without using reserves.
            var operating = procurement * (2 * (1 - advanced.ReserveDemand) * integration + refinancing);
            var protectedStock = Math.Max(opening, operating) * Math.Max(0, .8 - 10 * risk);
            available = Math.Min(stock, Math.Max(0, stock - protectedStock) * .15);
            if (!band && !commonCurrency && !euroMember && stock < operating)
            {
                var purchase = Math.Min(remainingCapacity, (operating - stock) / 18);
                remainingCapacity -= purchase;
                desired += purchase;
                flow += purchase;
                if (flow > 0) interventionShare = Math.Max(interventionShare, Math.Min(1, purchase / flow));
            }
            ceiling = Math.Max(ceiling, 12 * imports);
        }
        if (band)
        {
            var strain = Math.Abs(previous?.ExchangePressure ?? 0);
            interventionShare = Math.Clamp(.25 + 1.6 * strain + 4 * Math.Abs(pegPolicySpread), .25, .99);
            available = stock;
            ceiling = Math.Max(ceiling, 12 * imports);
        }
        // National central banks in a currency union cannot defend a
        // national exchange rate. The financial account absorbs the residual.
        if (!peg && !band && !euroMember && !commonCurrency && country.Progress?.Course is { } plan)
        {
            var cover = stock / Math.Max(.001, imports);
            var buffer = Math.Clamp((cover - 1) / 3, 0, 1);
            // Curtail routine sales before a temporary deficit wipes out operating reserves.
            // A run or acute funding stress can still exhaust the stock.
            if (flow < 0 && risk < .04 && flight < .5)
                available = Math.Min(available, .12 * Math.Max(0, stock - 1.25 * imports) + stock * (.005 + .08 * flight));
            if (flow < 0 && flight > 0)
                interventionShare = Math.Clamp(interventionShare + flight * (.42 * buffer - .16), .05, .95);
            if (flow > 0 && cover < 4)
                interventionShare = Math.Min(1, interventionShare + (1 - buffer) *
                    (.06 + .14 * NationalPlanning.Weight(plan, "Resilience")));
        }
        if (buildBuffer)
        {
            ceiling = Math.Max(ceiling, reserveGoal);
            if (flow > 0 && gap > 0)
                interventionShare = Math.Max(interventionShare, Math.Min(1, conversion / flow));
            // Depleted floats ration routine sales. Pegs continue to meet withdrawals
            // until the parity is abandoned. Acute runs can exhaust either buffer.
            if (!peg && !band && risk < .04 && flight < .5)
                available = Math.Min(available, .12 * Math.Max(0, stock - (.65 + .16 * precaution) * reserveGoal) +
                    stock * (.001 + .025 * flight));
        }
        // Below target, ordinary deficits do not automatically liquidate
        // strategic holdings. Preserve full access during a run or hard peg.
        if (buildBuffer && !peg && !band && flow < 0 && risk < .025 && flight < .35)
            available *= 1 - .85 * access;
        // Ordinary deficits should not exhaust the buffer before the next
        // harvest. Preserve emergency access during a run or banking crisis.
        if (seasonal > 0 && !peg && !band && flow < 0 && risk < .025 && flight < .35 && stock < 2 * procurement)
            available *= 1 - seasonal * .85;
        // Less diversified importers also need liquidity for equipment and
        // fuel when trade has fallen faster than domestic production.
        var liquidMonths = peg || band ? 6 + refinancing + seasonalCover : advanced != null ? .65 + 14 * advanced.Intervention + refinancing :
            Math.Min(6 + precaution * 2 * reliance + refinancing + seasonalCover, fundedCover);
        if (haven > 0 && flow > 0)
            interventionShare = Math.Min(1, interventionShare + haven *
                Math.Min(.5, .4 * globalStress + 4 * Math.Max(0, target - (inflation ?? target))));
        if (dollarized)
        {
            ceiling = Math.Min(ceiling, reserveGoal);
            if (flow > 0) interventionShare *= officialShare;
        }
        // Gas receipts are surrendered during development. As the fields
        // mature, the authority sells FX to cover part of the unfinanced
        // import bill. Low stocks force rationing even with continuing demand.
        if (gasWindow)
        {
            liquidMonths += 5 * (1 - decline);
            if (flow < 0 && balance < 0)
            {
                interventionShare = Math.Max(interventionShare, .68 * decline);
                available = Math.Max(available, decline * Math.Min(.10 * stock, .125 * procurement));
            }
        }
        if (!peg && !band && flow > 0 && procurement > 0 && integration > 0)
        {
            // Reserve issuers can meet more external obligations in their own
            // currency. Beyond normal cover let private portfolios absorb inflows.
            var excess = Math.Clamp(stock / (procurement * liquidMonths) - .8, 0, 1);
            interventionShare *= 1 - integration * excess;
        }
        // The monetary authority of a currency area defends its parity.
        // Individual members cannot sell their attributed reserve stock
        // independently. Their net settlement stays on the financial account.
        if (euroMember || commonCurrency) interventionShare = 0;
        // A hydrocarbon exporter with a large foreign workforce invests
        // surplus proceeds abroad once it has enough liquid import cover.
        // This is private portfolio demand, separate from budgeted fund saving.
        // A shared field sells through the operator. Count only the proceeds
        // belonging to this economy when sizing the surplus. The net payment
        // is already in cashIncome, so it never adds another dollar to flow.
        var surplus = exports - imports + fieldIncomeUsd;
        if (flow > 0 && surplus > 0 && procurement > 0 && !commonCurrency && !euroMember &&
            ExporterProfile.For(country.Id) is { ContractShare: > .30 })
        {
            var room = Math.Max(0, (4.5 + refinancing) * procurement - stock);
            // Allocate ordinary export proceeds independently of this month's
            // interest arbitrage. Otherwise an outflow is almost entirely
            // refunded by curtailing private saving, even under a hard peg.
            var retained = Math.Min(flow, Math.Clamp(flow - interestFlow - room, 0, surplus) * .96);
            flow -= retained;
            desired -= retained;
        }
        var frozen = Math.Clamp(previous?.FrozenUsd ?? 0, 0, Math.Max(0, stock - drawingRights));
        var account = country.EconomyReport?.Links;
        if (account != null && !commonCurrency && !euroMember && procurement > 0)
        {
            // Precautionary purchases require receipts and unused portfolio capacity.
            var targetCover = Math.Clamp(4 + refinancing + seasonalCover + 1.2 * (1 - openness), 3, 9);
            var structure = EconomicLinksModel.Structure(country);
            var precautionary = structure.Weight * structure.CatchUp;
            targetCover += 1.5 * precautionary;
            // Count the purchase already planned out of this month's inflows.
            var shortfall = Math.Max(0, procurement * targetCover - stock - Math.Max(0, flow * interventionShare));
            var participation = account.Integration * (1 - structure.Weight * structure.Established);
            participation += (1 - participation) * precautionary;
            var purchase = Math.Min(remainingCapacity, Math.Min(.085 * (exports + inward), shortfall / 24) *
                participation * (1 - flight) * (1 - account.Fx.Shortage));
            flow += purchase;
            desired += purchase;
            if (flow < 0 && !peg) interventionShare *= 1 - .45 * participation * Math.Clamp(shortfall / procurement, 0, 1);
            liquidMonths = Math.Max(liquidMonths, targetCover * participation);
        }
        available = Math.Min(available, Math.Max(0, stock - frozen - (account?.Fx.PledgedUsd ?? 0)));
        // Keep a fraction of routine FX sales in reserve for disrupted
        // supply. A defended parity, a common currency or a run takes
        // priority. The balancing entry remains on the financial account.
        if (flow < 0 && !peg && !band && !commonCurrency && !euroMember && risk < .025 && flight < .35)
            interventionShare *= 1 - InputSecurity.ImportBuffer(country.Development?.Stocks,
                previous?.Other?.Inputs ?? 0, procurement);
        // The mandate changes the fraction of a deficit covered by the bank.
        // Market depth, pledged reserves and common currency rules still bind.
        if (flow < 0 && !euroMember && !commonCurrency && !currencyBoard && country.Directives is { } order &&
            order.Term == country.GovernmentTerm && order.Safeguards?.Exchange > (settlementMonth ?? calibratedMonth))
            interventionShare = Math.Min(1, interventionShare + .35 * (1 - independence));
        // The bank can buy a smaller share of receipts when exporters settle
        // directly. Do not restrict FX sales needed to defend a parity.
        if (flow > 0 && !currencyBoard) interventionShare *= 1 - .55 * matchedExports;
        if (flow < 0 && !peg && !band) interventionShare *= 1 - .25 * matchedImports;
        // Do not sell pledged trade collateral a second time. A hard parity
        // consumes the usable buffer faster than a managed float.
        if (country.EconomyReport?.Links is { } priorLinks)
        {
            var usable = Math.Max(0, stock - frozen - priorLinks.Fx.PledgedUsd);
            available = Math.Min(available, usable);
            if (flow < 0 && !commonCurrency && !euroMember && priorLinks.Fx.Shortage > .1)
                interventionShare = peg ? 1 : Math.Min(1, interventionShare + .22 * priorLinks.Fx.Shortage);
        }
        if (flow > 0 && !peg && !currencyBoard && !commonCurrency && !euroMember && procurement > 0)
        {
            // Firms retain a fraction of receipts to settle pending imports.
            // Their deposits are not part of official reserves.
            var scarce = Math.Clamp(1 - stock / (3 * procurement), 0, 1);
            interventionShare *= 1 - .34 * scarce * (1 - credibility * openness);
        }
        var intervention = Math.Clamp(-flow * interventionShare, -Math.Max(0, ceiling - stock), available);
        var reserves = stock - intervention;
        var portfolio = -balance - intervention - internalTradeUsd;
        var rawPressure = (-balance - intervention - desired) / Math.Max(1e-8, output);
        var pressure = MarketDynamics.LimitExchangePressure(rawPressure);
        portfolio -= bookedProfit;
        // Move surplus liquidity to longer-term assets only after settlement.
        // A portfolio reclassification does not put pressure on the exchange rate.
        if (integration > 0 && !commonCurrency && !euroMember && settled is { Months: 12, Imports: > 0 } &&
            risk < .025 && flight < .35)
        {
            var transfer = .15 * integration * Math.Max(0, reserves - frozen - drawingRights - liquidMonths * Math.Max(normal, procurement));
            reserves -= transfer;
            intervention += transfer;
            portfolio -= transfer;
        }
        // IMF allocations create a matching external liability. Draws pay
        // part of the import bill directly. Neither leg is an export receipt
        // or a private FX order. Exclude the 2009 allocation held in escrow.
        if (dollarized || drawingRights > 0)
        {
            drawingRights = Math.Min(drawingRights, reserves);
            var allocation = (country.Id, calibratedMonth) switch
            {
                ("ZWE", { Year: 2009, Month: 8 }) when dollarized => 261.98 * 1.56,
                ("ZWE", { Year: 2021, Month: 8 }) when dollarized => 677.44 * 1.42,
                _ => 0
            };
            // Preserve a small working tranche as the first allocation
            // runs low. The later programme pays imports more rapidly.
            var drawShare = calibratedMonth is { Year: >= 2021 } ? .05 :
                .018 * Math.Clamp((drawingRights - 140) / 75, .12, 1);
            var draw = Math.Min(drawingRights, imports * drawShare);
            drawingRights += allocation - draw;
            reserves += allocation - draw;
            intervention -= allocation - draw;
            portfolio += allocation - draw;
        }
        reserves += reserveDeposit;
        intervention -= reserveDeposit;
        var run = risk > .02 || flight > .35 || (risk > 0 || flight > .1) &&
            previous?.ExchangePressure > .08 && pressure > .08;
        // A currency board separates the monetary base from Treasury financing.
        // Losing the peg also requires capital flight or a loss of confidence.
        var boardRun = !currencyBoard || flight > .35 || credibility < .5;
        var floating = previous?.FloatingAfterCrisis == true || (peg || band) && !euroMember && !commonCurrency &&
            reserves - frozen < .01 * output && pressure > .05 && run && boardRun;
        var regime = inflation switch
        {
            null => "Building history",
            < 0 => "Deflation",
            > .08 when country.Development?.Observation.Employment < .9 => "Stagflation",
            > .08 => "High inflation",
            _ => "Moderate inflation"
        };
        return new(exports, imports, income, transfers, inward, outward, portfolio, reserves, intervention,
            target, independence, credibility, openness, pressure, floating, Math.Clamp(1 + .8 * (1 - energy), .8, 2), regime)
        {
            BufferMonths = buildBuffer ? monthsOfCover : 0,
            DrawingRightsUsd = drawingRights,
            ExcessExchangePressure = commonCurrency || euroMember ? rawPressure - pressure : 0,
            FrozenUsd = frozen > 0 ? frozen : null,
            TradeCredit = drawn > 0 || tradePrincipal > 0 ? new(tradePrincipal - repaid + drawn, drawn, repaid) : null
        };
    }
}
