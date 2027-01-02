using System.Collections.Immutable;

namespace WorldSim.Core;

// A measurement is dated by its publication day, not the first day of the period it describes.
public sealed record CountryObservation(DateOnly Published, string CountryId, long Population,
    double RealOutputUsd, double PriceIndex, double Employment, double Support, double DebtUsd,
    double Shortfall, double EnergyCoverage, long Births, long Deaths, long NetMigration, double NominalOutputUsd,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    PublishedParty[]? Parties = null);

public sealed record PublishedParty(string Id, string Name, double Support);

public sealed record AgeStructure(long Children, long WorkingAge, long Seniors,
    double InitialWorkingShare, double InitialSeniorShare, double InitialChildShare,
    double ChildRemainder, double SeniorRemainder,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    ImmutableArray<double>? Bands = null)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public ImmutableArray<double>? YearCohorts { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public double Turned15 { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public double Turned65 { get; init; }
}

public sealed record TechnologyMilestone(string Name, DateOnly Adopted);
public sealed record CabinetPolicy(string Priority, string Reason, DateOnly Since, int Term,
    double Services, double Transfers, double Research);
public sealed record SocialPressure(string Stage, string CauseId, int Months, double Severity);
public sealed record ExternalInterest(string Partner, string Goal, double Dependence, DateOnly Since);

public sealed record Development(CountryObservation Observation, AgeStructure Ages, CabinetPolicy Policy,
    SocialPressure? Pressure, ExternalInterest? Interest, double InputCoverage, double InputReserve,
    double Innovation, ImmutableArray<TechnologyMilestone> Milestones, double Trend, double InvestmentShare,
    double Education, double Health, double FertilityFactor, double MortalityFactor,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    RuralConditions? Rural = null)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public InputStocks? Stocks { get; init; }

    // Previously demonstrated methods survive a temporary loss of productive capital.
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public double KnowHow { get; init; }
}
