using System.Text.Json.Serialization;

namespace WorldSim.Core;

public sealed record SectorAccounts(
    double Jobs, double AvailableHours, double WorkedHours,
    double GrossOutput, double IntermediateInputs, double Wages, double RealOutput = 0)
{
    public double ValueAdded => GrossOutput - IntermediateInputs;
}

public sealed record ProductionAccounts(
    SectorAccounts Industry, SectorAccounts Services,
    double Agriculture, double Energy, double PublicServices, double ProductTaxes, double Defense = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] double FoodDistribution = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] double PlayerOutput = 0)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double RealElectricity { get; init; }
    public double Gdp => Industry.ValueAdded + Services.ValueAdded + Agriculture + Energy + PublicServices + ProductTaxes + Defense + FoodDistribution + PlayerOutput;
}

public sealed record ExpenditureAccounts(
    double HouseholdConsumption, double GovernmentConsumption, double FixedInvestment,
    double InventoryChange, double Exports, double Imports, double PublicInvestment = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] double PrivateInvestmentServices = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] double EnergyValuation = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] double PlayerOutput = 0)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double LocalServices { get; init; }
    // A subset of public investment. The unspent grant remains in the
    // district, including when its fiscal authority changes.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double LocalInvestment { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double LocalGrantBalance { get; init; }
    public double Gdp => HouseholdConsumption + GovernmentConsumption + LocalServices + FixedInvestment + InventoryChange + Exports - Imports + EnergyValuation + PlayerOutput;
    public double PrivateInvestment => FixedInvestment - PublicInvestment;
}

public sealed record GoodsPrices(double Industry, double Services, double Food);

public sealed record CapitalPipeline(double EquipmentDue, double InTwoMonths, double InThreeMonths, double ServicesDue)
{
    [JsonIgnore]
    public double Total => EquipmentDue + InTwoMonths + InThreeMonths + ServicesDue;
}

public sealed record MonthlyAccounts(
    DateOnly Month, ProductionAccounts Production, ExpenditureAccounts Expenditure, double RealGdp,
    double HouseholdIncome, double HouseholdSavings, double IncomeTax, double Transfers,
    double IndustryInventory, double ProductiveCapital, double Depreciation,
    double EnergyHouseholdUse, double EnergyIndustrialUse, GoodsPrices NextPrices, FoodAccounts? Food = null,
    TourismAccounts? Tourism = null, double? StapleCoverage = null, double DefensePersonnel = 0, double ConflictCapitalLoss = 0,
    CapitalRecoveryAccounts? CapitalRecovery = null, double? InvestmentBorrowing = null,
    double RecoveringServicePersonnel = 0, double VeteranBenefits = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] double? EnergyHouseholdDemand = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] double PensionPayments = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] double PublicMaintenance = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] double PayrollContributions = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] double PublicServiceWages = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] double? BusinessCash = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] double InstitutionalInvestmentFunding = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] double IndustrialExports = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] double IndustrialImports = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] double? LaborForce = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] double DomesticEnergyNet = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] TaxReceipts? BusinessTaxes = null)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double DisasterCapitalLoss { get; init; }
    // Payroll withheld by a separate provider and paid to pensioners
    // directly. Its two legs cancel in aggregate household income.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double InsuredPensions { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double PensionArrearsChange { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double ContractOrders { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double ReducedTax { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double Excise { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double EarningsRelief { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double UnpaidTax { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double RecoveredTax { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double HouseholdArrearsChange { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double SupplierArrearsChange { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double UnpaidPurchases { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double SupplierCredit { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double CapitalRenewal { get; init; }
    // Projects paid after the production close. The full appropriation is
    // nominal, while only the installed equipment adds to real capital.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double DirectInvestment { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double DirectCapital { get; init; }
    // Paid efficiency equipment is part of capital renewal, never an extra charge.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double EnergyEquipment { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double IndustrialEnergySaving { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double ContractServices { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double ServiceEqualization { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public CapitalPipeline? PendingCapital { get; init; }
    // The two production ledgers already include all civilian branches.
    [JsonIgnore]
    public double EmployedPeople => Production.Industry.Jobs + Production.Services.Jobs + DefensePersonnel;
    // Installation value at this month's prices is a capacity signal only.
    [JsonIgnore]
    public double? InstalledInvestment { get; init; }
    // Only needed while aggregating this close. National group balances persist.
    [JsonIgnore]
    public System.Collections.Immutable.ImmutableArray<double> QuintileExpenses { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? DominantIndustry { get; init; }
    public double StatisticalDiscrepancy => Production.Gdp - Expenditure.Gdp;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double DistributableDividends { get; init; }
    public double GdpDeflator => RealGdp > 0 ? 100 * Production.Gdp / RealGdp : 0;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double ProductionEntitlement { get; init; }
    public double BusinessOperatingSurplus => Math.Max(0, Production.Industry.ValueAdded + Production.Services.ValueAdded +
        Production.Energy + Production.FoodDistribution - Production.Industry.Wages - Production.Services.Wages - ProductionEntitlement);
}

public sealed record IndustrialTradeLink(string FromRegionId, string ToRegionId, double MonthlyValueUsdMillions);

public sealed record CapitalRecoveryAccounts(double Unrestored, double Restored, double SettledSpending,
    double ExternalGrantSpending = 0);

public sealed record BudgetAccounts(
    double Revenue, double PublicConsumption, double Transfers, double Interest,
    double NewBorrowing, double PrincipalRepaid, double Cash, double BankEquityPurchase = 0,
    double PublicBankEquityCost = 0, double PublicInvestment = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] PensionAccounts? Pensions = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] double PublicMaintenance = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] double PayrollContributions = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] double? DebtCoupon = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] double? NewBorrowingRate = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] double? BorrowingLimit = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] double PaymentArrears = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] double? InterestPaid = null)
{
    // Ring-fenced items already included in Revenue and PublicConsumption.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public TerritorialAccounts? Local { get; init; }
    [JsonIgnore]
    public double CentralRevenue => Revenue - (Local?.Revenue ?? 0);
    [JsonIgnore]
    public double CentralConsumption => PublicConsumption - (Local?.Services ?? 0);

    // Non-cash write-down, excluded from receipts and principal payments.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double DebtRelief { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double OfficialRelief { get; init; }

    // Cross-border payments are separate from domestic taxes and household transfers.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double EuropeanGrants { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double EuropeanContribution { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double CompactGrants { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? CompactSponsor { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? CompactPhase { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double CompactProjects { get; init; }
    // Aid in kind, outside the recipient treasury.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double CompactMaterials { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public RegionalGrant CompactLocal { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double CompactContribution { get; init; }
    [JsonIgnore]
    public double CompactNet => CompactGrants + CompactProjects - CompactContribution;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double DevelopmentAid { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double SharedRoyalties { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double OutwardRoyaltiesUsd { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double FishingFees { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double ResortRent { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double BilateralInterest { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double TreatyInterest { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double FleetPaymentsUsd { get; init; }
    // A subset of Cash. Deposits and withdrawals are financing operations.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double StabilizationFund { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double ForeignFundUsd { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double ForeignFundPurchase { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double CustomsSettlement { get; init; }
    // Temporary shares carried into the next budget decision. Payments
    // already made remain in Transfers and the fiscal period's accounts.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double SupplementaryShare { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double SupplementaryBenefitsShare { get; init; }
    // Grants to foreign non-state actors are paid after domestic settlement.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double ExternalGrantsPaid { get; init; }
    [JsonIgnore]
    public double GrantCapacity => Math.Max(0, Cash - StabilizationFund);

    public BudgetAccounts PayGrant(double amount)
    {
        if (!double.IsFinite(amount) || amount < 0 || amount > GrantCapacity)
            throw new ArgumentOutOfRangeException(nameof(amount));
        return this with { Cash = Math.Max(StabilizationFund, Cash - amount), ExternalGrantsPaid = ExternalGrantsPaid + amount };
    }

    public double PrimaryBalance => Revenue - ExternalGrantsPaid + CustomsSettlement + CompactNet + DevelopmentAid + EuropeanGrants - EuropeanContribution - PublicConsumption - Transfers - PublicInvestment;
    public double Balance => PrimaryBalance - Interest;
}

public sealed record PensionDefinition(string CountryId, double AnnualSpendingMillions, long OpeningBeneficiaries, string Source);
public sealed record PensionAccounts(double Payments, long Beneficiaries);
public sealed record FiscalBaseline(double PayrollContributionRate, double CivilPurchasesShare)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public OpeningTreasury? Treasury { get; init; }

    // Only the floating portion of legacy debt tracks exceptionally high short rates.
    public static double ControlledCoupon(double rate, double captive) =>
        rate - Math.Clamp(captive, 0, 1) * Math.Max(0, rate - .028);

    public static double OpeningCoupon(double shortRate) => shortRate - .85 * Math.Max(0, shortRate - .065);
}
