using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace WorldSim.Core;

// Financial flows are monthly, in millions of local currency except explicit USD fields.
// Prices are indices relative to opening. These are simulation estimates.
public sealed record EconomicReport(DateOnly Month, ImmutableArray<EconomicPoint> History,
    string Cycle, double? AnnualGrowth, double? QuarterGrowth, double? Inflation, double? AnnualWageGrowth,
    double RealPerCapita, double PurchasingPowerPerCapita, ImmutableArray<GrowthContribution> Contributions,
    ImmutableArray<IndustryBranch> Industries, LivingStandards Households, LabourMarket Labour,
    HousingMarket Housing, TreasuryReport Treasury, FinancialSystem Finance, ExternalAccounts External,
    ImmutableArray<SupplyContract> Suppliers, double DemandFactor, double CapacityFactor,
    FundingConditions? Funding = null, CustomsReport? Customs = null)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public MerchandiseAccount? Merchandise { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public CurrencyScale? DisplayUnit { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public EconomicLinks? Links { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public FinancialCrisis? Crisis { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public PetroleumAccount? Petroleum { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ExportCycle? ExportCycle { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public BalanceSheet? BalanceSheet { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double DigitalExportsUsd { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double RoyaltiesUsd { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public LivelihoodReport? Livelihoods { get; init; }
    // A continuing currency keeps its twelve-month price index across a boundary change.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ImmutableArray<double>? PreviousPrices { get; init; }
}

// Workers are overlapping subsets of employment. Amounts are monthly USD millions.
// Both value-added measures are components of existing domestic production.
public sealed record LivelihoodReport(double InformalWorkers, double Underemployed,
    double ForeignValueAddedUsd, double ProfitPaidAbroadUsd, double ProfitReceivedUsd,
    double ResidentIncomeUsd, double HouseholdIncomeUsd, double TransitCargoUsd,
    double TransitRevenueUsd, double TransitValueAddedUsd);

// Stress and inflation are fractions. ParallelRate uses local units per USD.
// PriceMultiplier is cumulative through this close, PriceImpulse applies at the next close only.
public sealed record BalanceSheet(double ExpectedInflation, double Stagnation, double Deleveraging,
    double DistressedFirms, double Appreciation, double OffshoreShare, double DeferredBirths,
    double Banks, double PensionFunds, double Insurers, double CentralBank, double OtherDomestic,
    double Purchases, double Assets, double NetDebtRatio, double Cash, bool Easing);

public sealed record FinancialCrisis(double BankingStress, double CurrencyStress, double ParallelPremium,
    double ParallelRate, double MonthlyInflation, bool Hyperinflation, double DebtRelief, double Rescheduled,
    int ReliefCooldown, double PriceMultiplier, double PriceImpulse);

public sealed record FundingConditions(double Vulnerability, double Stress, double PartnerStress, double TransferShare);

public sealed record EconomicPoint(DateOnly Month, double Real, double Prices, double RealWage, double Nominal,
    double IndustrialOutput, double ServicesOutput, double Harvest, double Energy, double ImportedInputs)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double Employment { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double EmployedPeople { get; init; }
}
public sealed record GrowthContribution(string Name, double Points);
public sealed record IndustryBranch(string Name, double ValueAdded, double Payroll, double Workers, double Capital,
    double Stock, double Demand, double Productivity, double Profit, double PublicShare, double Concentration,
    long Small, long Medium, long Large, long Opened, long Closed, double Investment,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] double EntryRemainder = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] double ExitRemainder = 0)
{
    public double IndependentWorkers => Small + Medium + Large == 0 ? Workers : 0;
    public double IndependentOutput => Small + Medium + Large == 0 ? ValueAdded : 0;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double WorkedHours { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double RealValuePerHour { get; init; }
}
public sealed record IncomeGroup(int Fifth, double Income, double Expenses, double Savings, double Debt,
    double DirectTax, double EssentialShare, double ReserveMonths, double DebtService, double NetSavingsMoved = 0);
public sealed record LivingStandards(ImmutableArray<IncomeGroup> Groups, double Gini, double Poverty, double MedianWage,
    double Vulnerable, double Mobility, double ConsumptionPressure);
public sealed record LabourMarket(double Workforce, double Unemployed, double Vacancies, double SkilledShare,
    double SkillShortage, double Retrained, double LongTerm, double YouthRate, double Commuters,
    double SkilledMigration, double Automated, double RetirementAge,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] double HiringAdjustment = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] LabourMobility? Mobility = null)
{
    // Graduates compete for existing vacancies in the following month.
    // They are not counted as employed until employers have actually hired.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double ProgrammeTraining { get; init; }
    [JsonIgnore]
    public double HiringDemand => HiringAdjustment + Math.Min(ProgrammeTraining, Math.Min(Unemployed, Vacancies)) / Math.Max(1, Workforce);

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public double? RetirementMen { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public double? RetirementWomen { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ResidentLabour? Residents { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double Discouraged { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double Mismatch { get; init; }
}

// Workers on a permit are already residents of the host. Commuters remain at home.
public sealed record ResidentLabour(long Citizens, long ContractWorkers, long OtherResidents,
    double CitizenWorkforce, double ForeignWorkforce, double CitizenUnemployed, double ForeignUnemployed,
    double PublicJobs, double PrivateJobs, double PublicWageIndex, double PrivateWageIndex);

public sealed record LabourMobility(long TemporaryWorkers, long WorkersAbroad, long VisasIssued, long VisasExpired,
    long IncomingCommuters, long OutgoingCommuters, double RemittancesReceivedUsd, double RemittancesPaidUsd,
    double CommuterIncomeUsd);
public sealed record HousingMarket(double Homes, double Built, double Vacancy, double Price, double Rent,
    double RentBurden, double MortgageBurden, string Phase)
{
    public double Unfinished { get; init; }
    public double ForcedSales { get; init; }
}
public sealed record TaxReceipts(double Corporation, double Property, double Resources, double Customs,
    double StateDividends, double Uncollected)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double Fees { get; init; }
    // A component of StateDividends. It cannot be added to Total twice.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double ResourceDividends { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double Recovered { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double Deductions { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double Production { get; init; }
    public double Total => Corporation + Property + Resources + Customs + StateDividends + Fees + Recovered + Production;

    public TaxReceipts Scale(double factor) => new(Corporation * factor, Property * factor, Resources * factor,
        Customs * factor, StateDividends * factor, Uncollected * factor)
    {
        Fees = Fees * factor,
        Recovered = Recovered * factor,
        Deductions = Deductions * factor,
        Production = Production * factor,
        ResourceDividends = ResourceDividends * factor
    };
}
public sealed record TreasuryReport(TaxReceipts Receipts, double Excise, bool Progressive, double InformalShare,
    double Schools, double Healthcare, double Administration, double Subsidies, double Research,
    double ForeignHeld, double ForeignCurrency, double ShortBonds, double MediumBonds, double LongBonds,
    double Refinanced, string Rating, int DistressMonths, double FundBalance, double FundDraw, int ProgramMonths,
    double DebtRatio, double Restructured, double ForcedExtension = 0,
    double? AnnualNominal = null, int ObservedMonths = 0, ForeignPrincipal? ExternalPrincipal = null)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double ForeignBidShare { get; init; }
}

// Principal and FundPrincipal are in millions of the original currency.
// Revaluation is a non-cash adjustment in the issuer's local currency.
public sealed record ForeignPrincipal(string Currency, double Principal, double FundPrincipal, double ExchangeRate, double Revaluation)
{
    public ForeignPrincipal Scale(double share) => this with
    {
        Principal = Principal * share,
        FundPrincipal = FundPrincipal * share,
        Revaluation = Revaluation * share
    };
}
public sealed record FinancialSystem(double BusinessLoans, double ConsumerLoans, double Mortgages,
    double InsuredDeposits, double InterbankAssetsUsd, double InterbankFundingUsd, double ForeignRisk,
    double RunShare, double DefaultPremium, bool CreditBoom, string Condition);
public sealed record ExchangeWindow(double Official, double Commercial, double Statistical);
public sealed record OtherTrade(double Equipment, double Inputs, double ConsumerGoods, double Services, double Sales)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public OrderStages? Orders { get; init; }
    public double InputCoverage { get; init; } = 1;
    public double ExportDemand { get; init; } = 1;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public double? RealExchangeIndex { get; init; }
    public double Purchases => Equipment + Inputs + ConsumerGoods + Services;
}

public sealed record ExternalAccounts(double ExportsUsd, double ImportsUsd, double IncomeUsd, double TransfersUsd,
    double InvestmentInUsd, double InvestmentOutUsd, double PortfolioUsd, double ReservesUsd,
    double InterventionUsd, double Target, double Independence, double Credibility, double Openness,
    double ExchangePressure, bool FloatingAfterCrisis, double Electricity, string PriceRegime)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public double? FrozenUsd { get; init; }
    // National risk indicators are capped. Preserve the excess only where
    // other members' payments can offset it at the common monetary close.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double ExcessExchangePressure { get; init; }
    [JsonIgnore]
    public double LiquidUsd => Math.Max(0, ReservesUsd - (FrozenUsd ?? 0));
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ExchangeWindow? Rates { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public OtherTrade? Other { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double BufferMonths { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public TradeFinance? TradeCredit { get; init; }
    // Undrawn portion of exceptional allocations, included in ReservesUsd.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double DrawingRightsUsd { get; init; }
    public double TradeUsd => ExportsUsd - ImportsUsd;
    public double CurrentUsd => TradeUsd + IncomeUsd + TransfersUsd;
}
public sealed record SupplyContract(string Supplier, double OrderedUsd, double DeliveredUsd, double Freight,
    double Tariff, double Quota, bool Historical, DateOnly ReviewOn, IndustrialDuties? Duties = null,
    string? Agreement = null, double RedirectedUsd = 0, double ExportDiscountUsd = 0)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double ReplacementUsd { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public TransitDelivery? InlandTransit { get; init; }
}
// A subset of the delivery before the tariff discount, not an extra sale.
public sealed record TransitDelivery(string Via, double ValueUsd,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] OverlandJourney? Journey = null);
public sealed record OverlandJourney(ImmutableArray<string> Regions, double DistanceKm, double Days);
public sealed record ResourceIndex(string Name, double Price, double Supply, double Demand, double Stock);
public sealed record CommodityExchange(ImmutableArray<ResourceIndex> Markets, double EnergyCost, double MaterialCost);

// Annualized risk spread, lagged real exchange index and market signals at settlement.
// Capital flight is part of portfolio demand, not a second balance-of-payments debit.
public sealed record ExportCycle(double Exposure, double Risk, double Spread, double Competitiveness,
    double Orders, double CommodityCycle, double InvestmentFactor, double FlightShare, double CurrencyPressure);
