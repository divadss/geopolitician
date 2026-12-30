using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace WorldSim.Core;

// Financial amounts are monthly USD millions unless explicitly a stock.
// Shares are fractions, identity and reputation use the 0–100 scale.
public sealed record DisasterCover(double Protection, double Reserve, double Premium, double Paid);

public sealed record DistrictProfile(double HouseholdSize, double LifeExpectancy, double Fertility,
    double Mortality, double HealthBurden, double Damage, double Rebuilt, double Identity, double Divergence,
    double Productivity, double Skills, double Assistance)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public CivicMovement? Movement { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DistrictMarket? Market { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DisasterCover? Insurance { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public SchoolRecovery? Recovery { get; init; }
    // Preserve the last settled population under its actual authority.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Treasury { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public long Residents { get; init; }
}

public sealed record DistrictMarket(double InvestmentUsd, double CapitalUsd, long? Nonlocal);
public sealed record PlanningCouncil(int StartYear, double TargetGrowth, int Months, double Performance,
    double Reformers, double Planners, double Social, double IndustryShift, int? ChildLimit);

public sealed record MigrationCommunity(string Host, long Residents, long Qualified, long Returned, long SkilledDepartures,
    long SkilledReturns, double SavingsBroughtHomeUsd,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] long TemporaryWorkers = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] long PendingReturns = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] long Integrating = 0);

// The physical endowment moves with a deposit. Benchmark value reflects
// its quality, while spot prices and energy access remain market-dependent.
public sealed record MineralDeposit(double AnnualTonnes, double InitialTonnes, double Quality = 1, bool Finite = false);

public sealed partial record MineralAccount(string Mineral, double Reserves, double Extracted, double Discovery,
    double UnitCost, double Demand, double Imported, double Exported, double Inventory, double Used,
    bool DocumentedOutput, bool DocumentedReserves,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] double Depletion = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] double Capacity = 0)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double WorldPrice { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public MineralDeposit? Deposit { get; init; }
    [JsonIgnore] public double MinePrice => WorldPrice * (Deposit?.Quality ?? 1);
}

// Capacity additions become available in the next production period. Power is in TWh/month.
public sealed record IndustrialProject(string Name, string Sector, double Progress, double OperatingShare,
    double InvestmentUsd, double SpentUsd, double OutputTwh, double CapacityGain, double BudgetUsd,
    double AddedCapacity, double NewDepositTwh);
public sealed record SupplyChain(string Sector, double MaterialCoverage, double SupplierCoverage, double Capacity)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double ProductionTonnes { get; init; }
}
public sealed record InvestmentLink(string Partner, double CapitalUsd, double NewInvestmentUsd, double ExposureUsd,
    double Stress, double Influence);
public sealed record DevelopmentProgram(string Recipient, DateOnly Started, string Purpose, double OutstandingUsd,
    double DisbursedUsd, double PrincipalUsd, double InterestUsd, double GrantUsd, int Months, int Arrears,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Organization = null)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double ForgivenUsd { get; init; }
}
public sealed record ForeignFlows(ImmutableArray<InvestmentLink> Investors, ImmutableArray<DevelopmentProgram> Programs,
    double CapitalUsd, double Contagion, string? FinancialCentre, double ShiftedUsd, double HostedUsd,
    double LoanBalanceUsd, double AidUsd, double ServiceUsd, double InvestmentAppeal, double NetBorrowingUsd)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double ProjectFundingUsd { get; init; }
    [JsonIgnore] public double BookedProfitUsd => HostedUsd - ShiftedUsd;
}

public sealed record ChronicCare(double Hiv, double Tuberculosis, double Treatment, double Burden,
    double Life, double Mortality);

public sealed record CountryProgress(DateOnly Published, ImmutableArray<MigrationCommunity> Diaspora,
    ImmutableArray<MineralAccount> Minerals, ImmutableArray<SupplyChain> Chains, ForeignFlows Finance,
    double Reputation, double CrisisMemory, double SkillBalance, double RegionalGap, double LifeExpectancy,
    double HouseholdSize, double HealthBurden, double Damage, long UpwardMoves, long DownwardMoves, int GrowthMonths,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IndustrialProject? Industry = null)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double ControlLoss { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double Mobilization { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public NationalCourse? Course { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public NationalReview? Review { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public MigrationProfile? Mobility { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ChronicCare? Care { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double FarmDisruption { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public PlanningCouncil? Council { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public CivilianReconstruction? Reconstruction { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DevelopmentHistory? History { get; init; }
}

public sealed record CivilianReconstruction(long Displaced, long Returned, int RecoveringRegions, double RestoredShare,
    double RepairSpendingUsd);

public sealed record EconomicBloc(string Id, ImmutableArray<string> Members, ImmutableArray<string> Former,
    double Cohesion, int FractureYears, DateOnly? Dissolved)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public RegionalTreaty? Treaty { get; init; }
    [JsonIgnore]
    public string Label => Treaty?.Name ?? Id;
}

// Opening blocs keep their original legal schedules. New charters can grant
// a preference, but never a shared external tariff or automatic defence.
public sealed record RegionalTreaty(string Name, ImmutableArray<string> Founders,
    [property: JsonPropertyName("signed")] DateOnly? SignedOn,
    double IndustrialRelief, double PrimaryRelief, bool LabourAccess, ImmutableArray<RegionalNegotiation> Sessions)
{
    [JsonIgnore]
    public bool New => Founders.Length > 0;
    [JsonIgnore]
    public RegionalNegotiation? Pending => Sessions.LastOrDefault() is { Stage: "Consultation" or "Ratification" } current
        ? current : null;
}

public sealed record RegionalNegotiation(string Motion, string Sponsor, DateOnly Opened, DateOnly Reviewed,
    string Stage, ImmutableArray<TreatyDecision> Decisions, string? Reason = null);

public sealed record TreatyDecision(string Country, int Term, bool Approved, int Votes, int Seats);
public sealed record WorldRecord(string Metric, string Holder, double Value, DateOnly Achieved);
public sealed record SuccessionContest(string Establishment, string Challenger, double ChallengerSupport,
    DateOnly Opened, string? Winner = null)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool Forced { get; init; }
}
