using WorldSim.Core;

namespace WorldSim.Simulation;

public sealed record EnergyBalance(double HouseholdUse, double IndustrialUse, double ClosingStock)
{
    public double IndustrialCoverage(double demand) => demand > 0 ? IndustrialUse / demand : 1;
}

public static class Economy
{
    internal static double PublicServiceBudget(double referenceOutput, double priceIndex) =>
        referenceOutput * 0.20 * Math.Pow(priceIndex, 0.60);

    internal static double ReferenceHouseholdIncome(double output, double referenceIncomeTaxRate) =>
        output * (0.77 * 0.71 * (1 - referenceIncomeTaxRate * TaxCollection) + 0.23);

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
