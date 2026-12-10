namespace WorldSim.Core;

public sealed record SectorAccounts(
    double Jobs, double AvailableHours, double WorkedHours,
    double GrossOutput, double IntermediateInputs, double Wages, double RealOutput = 0)
{
    public double ValueAdded => GrossOutput - IntermediateInputs;
}

public sealed record ProductionAccounts(
    SectorAccounts Industry, SectorAccounts Services,
    double Agriculture, double Energy, double PublicServices, double ProductTaxes, double Defense = 0)
{
    public double Gdp => Industry.ValueAdded + Services.ValueAdded + Agriculture + Energy + PublicServices + ProductTaxes + Defense;
}

public sealed record ExpenditureAccounts(
    double HouseholdConsumption, double GovernmentConsumption, double FixedInvestment,
    double InventoryChange, double Exports, double Imports)
{
    public double Gdp => HouseholdConsumption + GovernmentConsumption + FixedInvestment + InventoryChange + Exports - Imports;
}

public sealed record GoodsPrices(double Industry, double Services, double Food);

public sealed record MonthlyAccounts(
    DateOnly Month, ProductionAccounts Production, ExpenditureAccounts Expenditure, double RealGdp,
    double HouseholdIncome, double HouseholdSavings, double IncomeTax, double Transfers,
    double IndustryInventory, double ProductiveCapital, double Depreciation,
    double EnergyHouseholdUse, double EnergyIndustrialUse, GoodsPrices NextPrices, FoodAccounts? Food = null,
    TourismAccounts? Tourism = null, double? StapleCoverage = null, double DefensePersonnel = 0, double ConflictCapitalLoss = 0,
    CapitalRecoveryAccounts? CapitalRecovery = null, double? InvestmentBorrowing = null,
    double RecoveringServicePersonnel = 0, double VeteranBenefits = 0)
{
    public double StatisticalDiscrepancy => Production.Gdp - Expenditure.Gdp;
    public double GdpDeflator => RealGdp > 0 ? 100 * Production.Gdp / RealGdp : 0;
}

public sealed record CapitalRecoveryAccounts(double Unrestored, double Restored, double SettledSpending,
    double ExternalGrantSpending = 0);

public sealed record BudgetAccounts(
    double Revenue, double PublicConsumption, double Transfers, double Interest,
    double NewBorrowing, double PrincipalRepaid, double Cash, double BankEquityPurchase = 0,
    double PublicBankEquityCost = 0)
{
    public double PrimaryBalance => Revenue - PublicConsumption - Transfers;
    public double Balance => PrimaryBalance - Interest;
}
