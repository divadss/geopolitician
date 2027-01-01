using WorldSim.Core;

namespace WorldSim.Simulation;

internal readonly record struct FiscalPolicy(double PayrollRate, double CivilFunding, double FlexibleTransfers, SovereignCredit? Credit = null, double SupplementaryShare = 0,
    double ExtraTransfers = 0, RevenuePlan? Taxes = null, double Renewal = 0)
{
    private static readonly int[] ReviewHorizons = [3, 12, 36];

    // Only the voted benefit is a share of the new annual base. Family
    // allowances and supplementary transfers already use regional units.
    internal double VotedBenefits { get; init; }
    internal double EnergyEquipmentShare { get; init; }
    internal double SupplementaryBenefitsShare { get; init; }
    internal double? PayShare { get; init; }

    // Keep up to one month's fixed obligations between bond auctions.
    // Operating cash can pay bills next month, unlike a statutory
    // fund. Never borrow to top it up or withhold cash from unpaid claims.
    internal static double CashBuffer(PublicAccounts? accounts, SovereignCredit? credit)
    {
        if (accounts is not { Months.Length: > 0, MonthsLate: 0 } ||
            credit is not { OpeningArrears: 0, MarketAccess: > 0 } terms) return 0;
        var period = accounts.Months[^1];
        if (accounts.Law.ReferenceOutput <= 0) return 0;
        var room = FundingCycle.Headroom(period.Debt / accounts.Law.ReferenceOutput);
        var last = period.Charges;
        var essential = last.Amount(BudgetChapter.Pensions) + last.Amount(BudgetChapter.Benefits) +
            last.Amount(BudgetChapter.Interest);
        foreach (var line in last.Chapters) essential += line.Wages;
        return essential * terms.MarketAccess * room;
    }

    // A customs pool can either credit the treasury or require remittance.
    // Taxes retained by territorial authorities finance local services.
    // Neither foreign grants nor past cash are recurring own income.
    internal static double OwnReceipts(BudgetAccounts bill) =>
        Math.Max(0, bill.CentralRevenue + bill.CustomsSettlement);

    // Bridge the next payroll with funds the treasury can use. Project aid,
    // regional transfers, restricted deposits and in-kind deliveries are not
    // interchangeable with operating grants. A windfall cannot enlarge the
    // appropriation. A missed disbursement removes the room immediately.
    internal static double OperatingRoom(BudgetAccounts last, FiscalMandate? law)
    {
        if (law == null) return Math.Max(0, last.CentralRevenue + last.CustomsSettlement + last.Cash);
        var support = Math.Max(0, last.DevelopmentAid) + last.CompactGrants;
        var regular = Math.Min(law.Current.Revenue.Grants / 12, support);
        var dues = last.EuropeanContribution + last.CompactContribution + Math.Max(0, -last.DevelopmentAid);
        return Math.Max(0, last.CentralRevenue + last.GrantCapacity + regular + last.CustomsSettlement - dues);
    }

    // Issuing a large tranche in a single month need not signal a rising
    // permanent deficit. Use closed months only (before FiscalEntries adds
    // this month), net of redemptions. Debt, arrears and access to credit
    // still constrain spending immediately.
    internal static double NetBorrowingShare(CountryState government, double output)
    {
        if (government.PublicAccounts is not { Months.Length: > 0 } book)
            return government.Budget is { } bill ? (bill.NewBorrowing - bill.PrincipalRepaid) / Math.Max(.001, output) : 0;
        var months = book.Months;
        double borrowing = 0, nominal = 0;
        for (int i = months.Length - 1; i >= Math.Max(0, months.Length - 3); i--)
        {
            var period = months[i];
            borrowing += period.Borrowing - period.Redemption;
            nominal += period.NominalOutput > 0 ? period.NominalOutput : output;
        }
        return borrowing / Math.Max(.001, nominal);
    }

    // Weigh closed periods by their output. Monetary union requires an
    // uninterrupted year. A new government can plan with a shorter history.
    internal static double? SettledDeficit(PublicAccounts? book, double slack, bool fullYear = false)
    {
        if (book is not { Months.Length: > 0 } || fullYear && book.Months.Length < 12) return null;
        double receipts = 0, balance = 0, nominal = 0;
        var start = Math.Max(0, book.Months.Length - 12);
        for (int i = start; i < book.Months.Length; i++)
        {
            var month = book.Months[i];
            if (fullYear && (month.Months != 1 || month.NominalOutput <= 0 ||
                i > start && book.Months[i - 1].Last.AddDays(1) != month.First)) return null;
            if (month.NominalOutput <= 0) continue;
            receipts += month.Charges.Revenue.Total;
            balance += month.Balance;
            nominal += month.NominalOutput;
        }
        return nominal > 0 ? (-balance - slack * receipts) / nominal : null;
    }

    public static FiscalPolicy For(CountryDefinition country, CountryState government, DateOnly month,
        double openingOutput, double currentOutput, double openingTaxShare, double policyRate, double openingCoupon)
    {
        var finances = government.Institutions;
        if (finances?.HasState == false) return default;
        var taxFinancing = openingTaxShare > 0 ? (finances?.Practice.Financing.Tax ?? openingTaxShare) / openingTaxShare : 0;
        // Plan total capacity here. Regional settlement splits its cost between taxpayers and customers.
        if (finances?.ContractReform is { Progress: > 0 and < 1 } reform)
            taxFinancing /= 1 - reform.Progress;
        if (country.Fiscal is not { } baseline) return new(0, taxFinancing, 1);
        if (finances?.UsesMoney == false)
            return new(0, 0, 0, new(government.Budget?.DebtCoupon ?? openingCoupon, policyRate, 0,
                government.Budget?.PaymentArrears ?? 0));

        var output = Math.Max(currentOutput, openingOutput * 0.35);
        var arrears = government.Budget?.PaymentArrears ?? 0;
        var debtRatio = (government.Debt + arrears) / (12 * output);
        var initialRatio = country.OpeningDebtMillions / (12 * openingOutput);
        var borrowingShare = NetBorrowingShare(government, output);
        var pressure = Math.Clamp((debtRatio - initialRatio - 0.06) * 0.9 + Math.Max(0, debtRatio - 0.85) * 0.5 +
            Math.Max(0, borrowingShare - 0.015) * 1.8 + Math.Min(1, arrears / output), 0, 1);
        var marketPreference = PartyPlatform.ForGovernment(country, government, month)?.EconomicFreedom ??
            finances?.Practice.Axes.MarketCoordination ?? 60;
        var spendingAdjustment = 0.24 + 0.24 * marketPreference / 100;
        var law = government.PublicAccounts?.Law;
        var serviceShare = law?.ServiceShare ?? baseline.CivilPurchasesShare;
        var funding = serviceShare / 0.20 * taxFinancing * (1 - pressure * spendingAdjustment);
        if (government.Politics?.Direction is { } d)
            funding *= 1 + .0016 * (d.Platform.Welfare - 50) * d.Power * (1 - pressure);
        if (law?.Suspended != true && Legislation.Ceiling(government) && government.Budget is { } last)
        {
            // Cyclically adjusted expenditure ceiling. Recessions permit a temporary deficit.
            var slack = Math.Clamp(.015 - (government.EconomyReport?.AnnualGrowth ?? .015), -.035, .08);
            var deficit = SettledDeficit(government.PublicAccounts, slack) ?? (-last.Balance - slack * last.Revenue) / output;
            var structuralGap = deficit - Legislation.Current(finances).DeficitLimit.GetValueOrDefault();
            funding *= 1 - Math.Clamp(2 * structuralGap, 0, .18);
        }
        var payrollRate = Math.Min(Math.Max(0.38, baseline.PayrollContributionRate), baseline.PayrollContributionRate + pressure * 0.045);
        if (law != null) payrollRate = law.Taxes.Social + law.Taxes.Health;
        var receipts = government.Budget is { BorrowingLimit: not null } budget
            ? Math.Clamp(OwnReceipts(budget) / output, 0.06, 0.42) : 0.20;
        var cutoff = 1.70 + receipts * 1.4;
        var access = Math.Clamp((cutoff - debtRatio) / (cutoff - 0.65), 0, 1);
        // A deep local savings market can absorb more than cross-border
        // investors alone. Let current deposits and inflation gradually
        // replace the opening broad money ratio as evidence accumulates.
        var domestic = 0d;
        if (law != null && baseline.Treasury is { } profile)
        {
            var depth = profile.BroadMoney;
            if (government.Banking is { } banks)
            {
                var history = Math.Min(12, government.EconomyReport?.History.Length ?? 0);
                var weight = .6 * history / 12;
                depth += weight * (banks.Balance.Deposits / (12 * output) - depth);
            }
            var inflation = government.EconomyReport?.Inflation ?? profile.Inflation;
            var risk = Math.Max(0, inflation - .035) * 5 + Math.Max(0, policyRate - .06) * 4 +
                .6 * (government.EconomyReport?.Funding?.Stress ?? 0);
            domestic = Math.Min(.105, .062 * Math.Max(0, depth - .45)) * Math.Clamp(1 - risk, 0, 1)
                * Math.Min(1, access * 2.5);
        }
        var newRate = policyRate + Math.Min(0.18, 0.006 + 0.022 * debtRatio +
            0.11 * Math.Pow(1 - access, 2));
        var headroom = Math.Max(0, cutoff * 12 * output - government.Debt - arrears);
        var legacyCoupon = FiscalBaseline.OpeningCoupon(openingCoupon);
        if (government.Budget?.DebtCoupon == null && law != null && country.OpeningDebtMillions > 0 &&
            Math.Abs(country.OpeningDebtMillions - government.Debt) <= country.OpeningDebtMillions * .000001)
        {
            // Annual interest is a flow on outstanding issues. It can be far
            // below the current short rate for concessional and fixed debt.
            var implied = Math.Pow(1 + law.Original.Amount(BudgetChapter.Interest) /
                (12 * country.OpeningDebtMillions), 12) - 1;
            var measured = baseline.Treasury?.InterestObserved == true;
            legacyCoupon = measured ? Math.Clamp(implied, .0001, .40)
                : Math.Min(legacyCoupon, Math.Max(.004, implied));
            if (!measured && baseline.Treasury?.Issues is { } stock)
            {
                var official = stock.Interest ?? legacyCoupon;
                legacyCoupon = Math.Max(0, 1 - stock.Official - stock.Unsettled) * legacyCoupon + stock.Official * official;
            }
        }
        // Captive domestic funding is repriced administratively. Keep already
        // issued coupons and the market component of the debt intact.
        if (government.Access is { } controls)
        {
            var captive = controls.Planning * (1 - controls.FinancialAccess);
            legacyCoupon = FiscalBaseline.ControlledCoupon(legacyCoupon, captive);
            newRate = FiscalBaseline.ControlledCoupon(newRate, captive);
        }
        var credit = new SovereignCredit(government.Budget?.DebtCoupon ?? legacyCoupon, newRate,
            Math.Min(headroom, output * (SovereignCredit.NormalAccess * access + domestic)), arrears);
        if (government.Budget is { BorrowingLimit: not null } previous && (access < 0.35 || arrears > 0))
        {
            var interest = government.Debt * (Math.Pow(1 + credit.OutstandingCoupon, 1.0 / 12) - 1);
            var seniorCosts = interest + previous.Transfers + Math.Min(previous.CentralConsumption, openingOutput * 0.02);
            var available = Math.Max(0, OperatingRoom(previous, law) + credit.Limit - seniorCosts);
            funding = Math.Min(funding, available / (openingOutput * 0.20));
        }
        var family = arrears > 0 ? 0 : Legislation.Current(finances).FamilySupport;
        var flexibility = 1 - pressure * spendingAdjustment;
        var benefits = 0d;
        var floor = 1d;
        if (law != null)
        {
            var retirement = law.Original.Amount(BudgetChapter.Pensions) / law.ReferenceOutput;
            floor = Math.Min(1, (retirement + law.BenefitShare) / .03);
            // The general income floor already covers the first slice of
            // retirement benefits. Pay the uncommitted remainder only once.
            benefits = Math.Max(0, law.BenefitShare - Math.Max(0, .03 * floor - retirement));
        }
        // A caretaker can finish signed contracts, but cannot commission a
        // discretionary fleet renewal. Elected cabinets execute the capital
        // allowance at different rates even with the same legal ceiling.
        var renewal = government.Assembly?.Caretaker == true ? 0 :
            (law?.CapitalShare ?? 0) * flexibility * taxFinancing * Math.Clamp(1.02 - .0015 * marketPreference, .82, 1);
        var voted = benefits * flexibility * taxFinancing;
        return new(payrollRate, funding, floor * flexibility, credit,
            ExtraTransfers: .10 * family + voted, Renewal: renewal)
        { VotedBenefits = voted };
    }

    // Update the appropriation from the last settled balance. Additional services
    // must still pass through public payroll, procurement and treasury settlement.
    internal static FiscalPolicy Services(FiscalPolicy plan, CountryState government, double output,
        double opening, double years)
    {
        if (years <= 5 || opening <= 0 || output <= 0 || plan.Credit == null ||
            government.Budget is not { } last || government.EconomyReport is not { History.Length: > 0 } report ||
            government.Institutions is { HasState: false } or { UsesMoney: false }) return plan;
        var stress = report.Funding?.Stress ?? 0;
        var room = Math.Clamp(1 - report.Treasury.DebtRatio / .95, 0, 1);
        var access = Math.Clamp(plan.Credit.Value.Limit / output / SovereignCredit.NormalAccess, 0, 1);
        var social = NationalPlanning.Weight(government.Progress?.Course, "Households");
        var prudence = NationalPlanning.Weight(government.Progress?.Course, "Solvency");
        var flexibility = Legislation.Ceiling(government) ? .1 : 1 - .5 * prudence;
        var deficit = (.035 + .009 * social - .014 * NationalReviewModel.Policy(government, "Solvency")) * room * access * flexibility * (1 - stress);
        // Expansion of services and benefits in a growing tax base. A
        // government can borrow only against recurring receipts and credit.
        var receipts = Math.Clamp(last.Revenue / output, 0, .35);
        var headroom = Math.Clamp(1 - report.Treasury.DebtRatio / .75, 0, 1);
        var investment = Math.Clamp(((government.Development?.InvestmentShare ?? .12) - .12) / .16, 0, 1);
        var scale = EconomicPeers.Group(government.Id) switch
        {
            "industrializing" => .14 + .09 * investment,
            "agrarian" or "mixed" => .08 + .06 * investment,
            "advanced" => .04 + .04 * investment,
            _ => 0
        };
        deficit += scale * receipts * headroom * access * flexibility * (1 - stress);
        var balance = (last.Balance - last.PaymentArrears) / output;
        var change = .12 * Math.Clamp(balance + deficit, -.06, .045);
        var ceiling = Math.Min(.21, (.6 + scale) * last.Revenue / output) * Math.Clamp((years - 5) / 4, 0, 1);
        // A low-debt treasury can gradually spend accumulated unrestricted
        // cash. Protect the stabilization fund and a quarter of public receipts.
        var surplus = Math.Max(0, last.Cash - last.StabilizationFund - 3 * last.Revenue);
        var release = Math.Min(.12, surplus / (60 * output)) * headroom *
            Math.Clamp((years - 25) / 5, 0, 1) * (1 - stress);
        var share = Math.Clamp(last.SupplementaryShare + change + .12 * release, 0, Math.Max(0, ceiling + release));
        if (last.PaymentArrears > 0 || access < .25 || stress > .5)
            share = Math.Min(share, .90 * last.SupplementaryShare);
        var unit = Economy.PublicServiceBudget(opening, Math.Max(.01, report.History[^1].Prices));
        // A voted service appropriation may still be underfunded after a
        // change in the price of supplies. Complete it out of the available
        // supplement first, then split the rest under the normal policy.
        var extra = share * output;
        var backfill = 0d;
        if (extra > 0 && last.PaymentArrears == 0 && government.Assembly?.Caretaker != true &&
            government.PublicAccounts?.Law is { Status: "Enacted", ProvisionalMonths: 0 } law)
        {
            var authorized = law.ServiceShare * (law.ReferenceOutput / 12);
            backfill = Math.Clamp(authorized - plan.CivilFunding * unit, 0, extra);
        }
        // Physical capacity still limits purchases. Unspent funds remain
        // household benefits, outside production and above the pension floor.
        var services = Math.Min(.30 * plan.CivilFunding, (backfill + (.28 - .10 * social) * (extra - backfill)) / unit);
        var benefits = Math.Max(0, share * output - services * unit);
        return plan with
        {
            CivilFunding = plan.CivilFunding + services,
            ExtraTransfers = plan.ExtraTransfers + benefits / opening,
            SupplementaryShare = share,
            SupplementaryBenefitsShare = benefits / output
        };
    }

    public static TaxDecision? ReviewIncomeTax(CountryDefinition country, CountryState government, DateOnly date,
        BudgetAccounts budget, double monthlyOutput, double purchasingPower)
    {
        var law = government.PublicAccounts?.Law;
        if (date.Month != (law?.Start.Month ?? 1) && law?.ProvisionalMonths is not > 0 ||
            country.Fiscal is null || country.IncomeTaxRate <= 0 && law == null || monthlyOutput <= 0 ||
            government.Institutions is { HasState: false } or { UsesMoney: false } ||
            government.GovernmentSupport < 35 || government.Assembly?.Caretaker == true) return null;

        var current = government.IncomeTaxRate;
        var lower = Math.Min(current, Math.Max(Math.Max(0.005, country.IncomeTaxRate - 0.035), current - 0.01));
        var upper = Math.Max(current, Math.Min(Math.Min(0.50, country.IncomeTaxRate + 0.05), current + 0.01));
        var deficit = Math.Max(0, -budget.Balance / monthlyOutput);
        var overdue = budget.PaymentArrears / monthlyOutput;
        var power = country.Opening?.PurchasingPower ?? OpeningStatistics.Default.PurchasingPower;
        var householdPressure = Math.Clamp(1 - purchasingPower / Math.Max(1, power), 0, 1);
        var market = (PartyPlatform.ForGovernment(country, government, date)?.EconomicFreedom ??
            government.Institutions?.Practice.Axes.MarketCoordination ?? 60) / 100;
        var fiscalWeight = 0.45 + 1.65 * Math.Clamp(deficit / 0.10 + overdue, 0, 1);
        var course = government.Progress?.Course;
        fiscalWeight += .22 * NationalPlanning.Weight(course, "Solvency");
        var householdWeight = 0.45 + 0.60 * market + householdPressure;
        var baseRatio = Math.Max(0.01, government.IncomeBaseRatio);
        // Introducing a new tax needs a fiscally credible reason. With
        // no observed receipts use a conservative formal payroll estimate.
        if (current == 0 && deficit < .08 && overdue <= 0) return null;
        var normalizedBase = current == 0 ? .25 * (law?.Taxes.TaxablePay ?? 0) :
            government.IncomeTaxCollected / Math.Max(current * baseRatio, 0.001) / monthlyOutput;
        var currentTarget = TaxBase(current);
        var best = (Rate: current, Score: 0d, Label: "keep the current rate");
        var nearest = (Score: double.NegativeInfinity, Label: best.Label);
        Evaluate(lower, "reduce the rate");
        Evaluate(upper, "raise the rate");
        return best.Rate == current ? null : new(best.Rate, nearest.Label);

        double TaxBase(double rate) => Economy.TaxTargetRatio(country.IncomeTaxRate, rate, Economy.IncomeElasticity);

        void Evaluate(double rate, string label)
        {
            var delta = rate - current;
            if (Math.Abs(delta) < 0.0001 || (delta < 0 && (overdue > 0 || deficit > 0.025))) return;
            var target = TaxBase(rate);
            double net = 0;
            foreach (var months in ReviewHorizons)
            {
                var weight = Math.Pow(1 - Economy.BaseAdjustment, months);
                var without = current * (currentTarget * (1 - weight) + baseRatio * weight);
                var with = rate * (target * (1 - weight) + baseRatio * weight);
                net += normalizedBase * (with - without) / ReviewHorizons.Length;
            }
            var pledge = course?.Mandate;
            var progress = pledge?.Term == government.GovernmentTerm ?
                Math.Abs(pledge.InitialTax + pledge.TaxChange - current) - Math.Abs(pledge.InitialTax + pledge.TaxChange - rate) : 0;
            var score = .07 * progress + fiscalWeight * net - householdWeight * delta * normalizedBase - 0.00035;
            if (score > best.Score)
            {
                nearest = (best.Score, best.Label);
                best = (rate, score, label);
            }
            else if (score > nearest.Score) nearest = (score, label);
        }
    }
}

internal readonly record struct SovereignCredit(double OutstandingCoupon, double NewRate, double Limit, double OpeningArrears,
    double FundLimit = 0)
{
    public const double NormalAccess = .065;
    public double Due { get; init; }
    public double MarketAccess { get; init; }

    // Pay this month's interest on the existing coupon first. Only the
    // maturing principal actually refinanced at auction changes next month.
    // Unplaced maturities are extended at the existing rate.
    public double RenewedPrincipal(double redeemed, double remaining) =>
        Math.Clamp(Due - redeemed, 0, remaining) * MarketAccess;

    public double Draw(double issued) => Math.Clamp(issued - Math.Max(0, Limit - FundLimit), 0, FundLimit);
}

internal readonly record struct TaxDecision(double Rate, string Alternative);
