using WorldSim.Core;

namespace WorldSim.Simulation;

public sealed record EnergyBalance(double HouseholdUse, double IndustrialUse, double ClosingStock)
{
    public double IndustrialCoverage(double demand) => demand > 0 ? IndustrialUse / demand : 1;
}

public static class Economy
{
    internal const double PublicWageShare = 0.60;

    internal static double ProcurementIndex(double priceIndex) => Math.Pow(priceIndex, .60);

    internal static double PublicServiceBudget(double referenceOutput, double priceIndex) =>
        referenceOutput * .20 * ProcurementIndex(priceIndex);

    internal static double ReferenceHouseholdIncome(double output, double referenceIncomeTaxRate, double payrollContributionRate,
        double wageMultiplier = 1, double? civilPurchasesShare = null)
    {
        var privateWages = 0.77 * 0.71 * wageMultiplier;
        var payroll = privateWages + (civilPurchasesShare ?? 0) * PublicWageShare;
        var otherIncome = civilPurchasesShare.HasValue ? 0.63 * Math.Max(0, 0.77 - privateWages) + 0.035 : 0.23;
        return output * (payroll * Math.Max(0, 1 - referenceIncomeTaxRate * TaxCollection - payrollContributionRate) + otherIncome);
    }

    public static BudgetAccounts SettleBudget(double revenue, double publicConsumption, double transfers, double interest,
        double openingDebt, double openingCash, double publicInvestment = 0)
    {
        var balance = revenue - publicConsumption - transfers - publicInvestment - interest;
        var cashBeforeFinancing = openingCash + balance;
        var borrowing = Math.Max(0, -cashBeforeFinancing);
        var repayment = Math.Min(openingDebt, Math.Max(0, balance));
        return new(revenue, publicConsumption, transfers, interest, borrowing, repayment,
            cashBeforeFinancing + borrowing - repayment, PublicInvestment: publicInvestment);
    }

    internal static BudgetAccounts SettleBudget(double revenue, double publicConsumption, double transfers, double interest,
        double openingDebt, double openingCash, double publicInvestment, SovereignCredit credit, double earmarkedBorrowing, double reserveSaving = 0,
        double? principalDue = null)
    {
        var balance = revenue - publicConsumption - transfers - publicInvestment - interest;
        var cashBeforeFinancing = openingCash + balance;
        var borrowing = Math.Min(Math.Max(0, -cashBeforeFinancing), Math.Max(0, credit.Limit - earmarkedBorrowing));
        // Outstanding invoices can be refinanced only from unused market access.
        // Leave conditional programme funds and earmarked issues untouched.
        var unused = Math.Max(0, credit.Limit - credit.FundLimit - earmarkedBorrowing - borrowing);
        var unpaid = Math.Max(0, credit.OpeningArrears - Math.Max(0, cashBeforeFinancing));
        borrowing += Math.Min(unpaid, .5 * unused);
        var interestPaid = Math.Min(Math.Max(0, interest), Math.Max(0, openingCash + revenue + borrowing));
        var cashAfterBorrowing = cashBeforeFinancing + borrowing;
        var repaidArrears = Math.Min(credit.OpeningArrears, Math.Max(0, cashAfterBorrowing));
        var remainingCash = cashAfterBorrowing - repaidArrears;
        // A surplus is not a right to call a bond before maturity.
        // Leave the unspent balance liquid for later deficits or maturities.
        var redemption = Math.Clamp(principalDue ?? openingDebt, 0, openingDebt);
        var available = principalDue.HasValue ? remainingCash : Math.Min(remainingCash, balance - repaidArrears);
        var principal = Math.Min(redemption, Math.Max(0, available - reserveSaving));
        var arrears = credit.OpeningArrears - repaidArrears + Math.Max(0, -remainingCash);
        var newDebt = borrowing + earmarkedBorrowing;
        var lastingPrincipal = openingDebt - principal;
        var totalDebt = lastingPrincipal + newDebt;
        var fundDraw = credit.Draw(newDebt);
        var interestOnIssues = (newDebt - fundDraw) * credit.NewRate + fundDraw * Math.Min(.04, credit.NewRate);
        var renewed = credit.RenewedPrincipal(principal, lastingPrincipal);
        var carryInterest = (lastingPrincipal - renewed) * credit.OutstandingCoupon + renewed * credit.NewRate;
        double? coupon = totalDebt > 0 ? (carryInterest + interestOnIssues) / totalDebt : null;
        return new(revenue, publicConsumption, transfers, interest, newDebt, principal,
            Math.Max(0, remainingCash - principal), PublicInvestment: publicInvestment,
            DebtCoupon: coupon, NewBorrowingRate: credit.NewRate, BorrowingLimit: credit.Limit, PaymentArrears: arrears,
            InterestPaid: interestPaid);
    }

    public const double TaxCollection = 0.9;
    public const double IncomeElasticity = 1.5;
    public const double BaseAdjustment = 0.1;

    public static EnergyBalance AllocateEnergy(double stock, double production, double imports,
        double exports, double essentialDemand, double industrialDemand)
    {
        var available = stock + production + imports - exports;
        var household = Math.Min(available, essentialDemand);
        var industry = Math.Min(available - household, industrialDemand);
        return new(household, industry, available - household - industry);
    }

    public static double TaxTargetRatio(double referenceRate, double rate, double elasticity)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(referenceRate);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(referenceRate, 1);
        ArgumentOutOfRangeException.ThrowIfNegative(rate);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(rate, 1);
        ArgumentOutOfRangeException.ThrowIfNegative(elasticity);
        return Math.Pow((1 - rate) / (1 - referenceRate), elasticity);
    }

    public static double Adjust(double current, double target, double speed) => current + (target - current) * speed;

    public static double TaxAtMonth(double taxBase, double referenceRate, double rate, double collection,
        double elasticity, double adjustment, int months)
    {
        var target = TaxTargetRatio(referenceRate, rate, elasticity);
        return taxBase * rate * collection * (target + (1 - target) * Math.Pow(1 - adjustment, months));
    }
}
