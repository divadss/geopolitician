using WorldSim.Core;

namespace WorldSim.Simulation;

internal readonly record struct FiscalPolicy(double PayrollRate, double CivilFunding, double FlexibleTransfers, SovereignCredit? Credit = null)
{
    private static readonly int[] ReviewHorizons = [3, 12, 36];

    public static FiscalPolicy For(CountryDefinition country, CountryState government, DateOnly month,
        double openingOutput, double currentOutput, double openingTaxShare, double policyRate, double openingCoupon)
    {
        var finances = government.Institutions;
        if (finances?.HasState == false) return default;
        var taxFinancing = openingTaxShare > 0 ? (finances?.Practice.Financing.Tax ?? openingTaxShare) / openingTaxShare : 0;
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
        if (country.Id == "CHE" && month.Year >= 2003 && government.Budget is { } last)
        {
            // Cyclically adjusted expenditure ceiling. Recessions permit a temporary deficit.
            var slack = Math.Clamp(.015 - (government.EconomyReport?.AnnualGrowth ?? .015), -.035, .08);
            var structuralGap = (-last.Balance - slack * last.Revenue) / output;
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
        return new(payrollRate, funding, 1 - pressure * spendingAdjustment, credit);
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
