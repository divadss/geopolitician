using WorldSim.Core;

namespace WorldSim.Simulation;

internal readonly record struct FiscalPolicy(double PayrollRate, double CivilFunding, double FlexibleTransfers, SovereignCredit? Credit = null, double SupplementaryShare = 0,
    double ExtraTransfers = 0)
{
    private static readonly int[] ReviewHorizons = [3, 12, 36];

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
        var borrowingShare = (government.Budget?.NewBorrowing ?? 0) / Math.Max(0.001, output);
        var pressure = Math.Clamp((debtRatio - initialRatio - 0.06) * 0.9 + Math.Max(0, debtRatio - 0.85) * 0.5 +
            Math.Max(0, borrowingShare - 0.015) * 1.8 + Math.Min(1, arrears / output), 0, 1);
        var marketPreference = PartyPlatform.ForGovernment(country, government, month)?.EconomicFreedom ??
            finances?.Practice.Axes.MarketCoordination ?? 60;
        var spendingAdjustment = 0.24 + 0.24 * marketPreference / 100;
        var funding = baseline.CivilPurchasesShare / 0.20 * taxFinancing * (1 - pressure * spendingAdjustment);
        if (government.Politics?.Direction is { } d)
            funding *= 1 + .0016 * (d.Platform.Welfare - 50) * d.Power * (1 - pressure);
        if (Legislation.Ceiling(government) && government.Budget is { } last)
        {
            // Cyclically adjusted expenditure ceiling. Recessions permit a temporary deficit.
            var slack = Math.Clamp(.015 - (government.EconomyReport?.AnnualGrowth ?? .015), -.035, .08);
            var structuralGap = (-last.Balance - slack * last.Revenue) / output - Legislation.Current(finances).DeficitLimit.GetValueOrDefault();
            funding *= 1 - Math.Clamp(2 * structuralGap, 0, .18);
        }
        var payrollRate = Math.Min(Math.Max(0.38, baseline.PayrollContributionRate), baseline.PayrollContributionRate + pressure * 0.045);
        var receipts = government.Budget is { BorrowingLimit: not null } budget
            ? Math.Clamp(budget.Revenue / output, 0.06, 0.42) : 0.20;
        var cutoff = 1.70 + receipts * 1.4;
        var access = Math.Clamp((cutoff - debtRatio) / (cutoff - 0.65), 0, 1);
        var newRate = policyRate + Math.Min(0.18, 0.006 + 0.022 * debtRatio +
            0.11 * Math.Pow(1 - access, 2));
        var headroom = Math.Max(0, cutoff * 12 * output - government.Debt - arrears);
        var legacyCoupon = FiscalBaseline.OpeningCoupon(openingCoupon);
        // Captive domestic funding is repriced administratively. Keep already
        // issued coupons and the market component of the debt intact.
        if (government.Access is { } controls)
        {
            var captive = controls.Planning * (1 - controls.FinancialAccess);
            legacyCoupon = FiscalBaseline.ControlledCoupon(legacyCoupon, captive);
            newRate = FiscalBaseline.ControlledCoupon(newRate, captive);
        }
        var credit = new SovereignCredit(government.Budget?.DebtCoupon ?? legacyCoupon, newRate,
            Math.Min(headroom, output * SovereignCredit.NormalAccess * access), arrears);
        if (government.Budget is { BorrowingLimit: not null } previous && (access < 0.35 || arrears > 0))
        {
            var interest = government.Debt * (Math.Pow(1 + credit.OutstandingCoupon, 1.0 / 12) - 1);
            var seniorCosts = interest + previous.Transfers + Math.Min(previous.PublicConsumption, openingOutput * 0.02);
            var available = Math.Max(0, previous.Revenue + previous.Cash + credit.Limit - seniorCosts);
            funding = Math.Min(funding, available / (openingOutput * 0.20));
        }
        var family = arrears > 0 ? 0 : Legislation.Current(finances).FamilySupport;
        return new(payrollRate, funding, 1 - pressure * spendingAdjustment, credit, ExtraTransfers: .10 * family);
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
        // Civil capacity cannot expand in proportion to nominal GDP during
        // hyperinflation. Pay the remaining allocation as household benefits,
        // outside public production and above the pension floor.
        var services = Math.Min(.30 * plan.CivilFunding, (.28 - .10 * social) * share * output / unit);
        var benefits = Math.Max(0, share * output - services * unit);
        return plan with
        {
            CivilFunding = plan.CivilFunding + services,
            ExtraTransfers = plan.ExtraTransfers + benefits / opening,
            SupplementaryShare = share
        };
    }

    public static TaxDecision? ReviewIncomeTax(CountryDefinition country, CountryState government, DateOnly date,
        BudgetAccounts budget, double monthlyOutput, double purchasingPower)
    {
        if (date.Month != 1 || country.Fiscal is null || country.IncomeTaxRate <= 0 || monthlyOutput <= 0 ||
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
        var normalizedBase = government.IncomeTaxCollected / Math.Max(current * baseRatio, 0.001) / monthlyOutput;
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

    public double Draw(double issued) => Math.Clamp(issued - Math.Max(0, Limit - FundLimit), 0, FundLimit);
}

internal readonly record struct TaxDecision(double Rate, string Alternative);
