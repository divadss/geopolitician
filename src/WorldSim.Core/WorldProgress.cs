using System.Collections.Immutable;

namespace WorldSim.Core;

// Financial amounts are monthly USD millions unless explicitly a stock.
// Shares are fractions, identity and reputation use the 0–100 scale.
public sealed record DistrictProfile(double HouseholdSize, double LifeExpectancy, double Fertility,
    double Mortality, double HealthBurden, double Damage, double Rebuilt, double Identity, double Divergence,
    double Productivity, double Skills, double Assistance);

public sealed record MigrationCommunity(string Host, long Residents, long Qualified, long Returned, long SkilledDepartures,
    long SkilledReturns, double SavingsBroughtHomeUsd);

public sealed record MineralAccount(string Mineral, double Reserves, double Extracted, double Discovery,
    double UnitCost, double Demand, double Imported, double Exported, double Inventory, double Used,
    bool DocumentedOutput, bool DocumentedReserves);
public sealed record SupplyChain(string Sector, double MaterialCoverage, double SupplierCoverage, double Capacity);
public sealed record InvestmentLink(string Partner, double CapitalUsd, double NewInvestmentUsd, double ExposureUsd,
    double Stress, double Influence);
public sealed record DevelopmentProgram(string Recipient, DateOnly Started, string Purpose, double OutstandingUsd,
    double DisbursedUsd, double PrincipalUsd, double InterestUsd, double GrantUsd, int Months, int Arrears);
public sealed record ForeignFlows(ImmutableArray<InvestmentLink> Investors, ImmutableArray<DevelopmentProgram> Programs,
    double CapitalUsd, double Contagion, string? FinancialCentre, double ShiftedUsd, double HostedUsd,
    double LoanBalanceUsd, double AidUsd, double ServiceUsd, double InvestmentAppeal, double NetBorrowingUsd);

public sealed record CountryProgress(DateOnly Published, ImmutableArray<MigrationCommunity> Diaspora,
    ImmutableArray<MineralAccount> Minerals, ImmutableArray<SupplyChain> Chains, ForeignFlows Finance,
    double Reputation, double CrisisMemory, double SkillBalance, double RegionalGap, double LifeExpectancy,
    double HouseholdSize, double HealthBurden, double Damage, long UpwardMoves, long DownwardMoves, int GrowthMonths);

public sealed record EconomicBloc(string Id, ImmutableArray<string> Members, ImmutableArray<string> Former,
    double Cohesion, int FractureYears, DateOnly? Dissolved);
public sealed record WorldRecord(string Metric, string Holder, double Value, DateOnly Achieved);
public sealed record SuccessionContest(string Establishment, string Challenger, double ChallengerSupport,
    DateOnly Opened, string? Winner = null);
