using WorldSim.Core;

namespace WorldSim.Simulation;

internal readonly record struct FiscalPolicy(double PayrollRate, double CivilFunding, double FlexibleTransfers, SovereignCredit? Credit = null)
{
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
        var payrollRate = Math.Min(Math.Max(0.38, baseline.PayrollContributionRate), baseline.PayrollContributionRate + pressure * 0.045);
        var receipts = government.Budget is { BorrowingLimit: not null } budget
            ? Math.Clamp(budget.Revenue / output, 0.06, 0.42) : 0.20;
        var cutoff = 1.70 + receipts * 1.4;
        var access = Math.Clamp((cutoff - debtRatio) / (cutoff - 0.65), 0, 1);
        var newRate = policyRate + Math.Min(0.18, 0.006 + 0.022 * debtRatio +
            0.11 * Math.Pow(1 - access, 2));
        var headroom = Math.Max(0, cutoff * 12 * output - government.Debt - arrears);
        var credit = new SovereignCredit(government.Budget?.DebtCoupon ?? openingCoupon, newRate,
            Math.Min(headroom, output * 0.065 * access), arrears);
        if (government.Budget is { BorrowingLimit: not null } previous && (access < 0.35 || arrears > 0))
        {
            var interest = government.Debt * (Math.Pow(1 + credit.OutstandingCoupon, 1.0 / 12) - 1);
            var seniorCosts = interest + previous.Transfers + Math.Min(previous.PublicConsumption, openingOutput * 0.02);
            var available = Math.Max(0, previous.Revenue + previous.Cash + credit.Limit - seniorCosts);
            funding = Math.Min(funding, available / (openingOutput * 0.20));
        }
        return new(payrollRate, funding, 1 - pressure * spendingAdjustment, credit);
    }
}

internal readonly record struct SovereignCredit(double OutstandingCoupon, double NewRate, double Limit, double OpeningArrears);
