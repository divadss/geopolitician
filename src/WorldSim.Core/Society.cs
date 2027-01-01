using System.Collections.Immutable;

namespace WorldSim.Core;

// Proportions are fractions except public opinion, confidence, capacity and trust (0–100).
public sealed record SocialStratum(string Name, double Share, double EssentialShare, double BufferMonths,
    double Approval, double Opportunity, double RelativeFertility = 1);
public sealed record HomeAdministration(string Government, DateOnly Elected, double Support, double TaxRate,
    double OwnRevenue, double BlockGrant, double Spending, double CostIndex, double FoodMonths, bool EuMember)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public DateOnly? Postponed { get; init; }
}
public sealed record StateBudget(double OwnReceipts, double SharedRevenue, double NetTransfer, double OpeningDebt,
    double Borrowing, double Interest, double Repayment, double Debt, double Spending, double InformalWork,
    double FamilyAid, double Coverage);

public sealed record Community(double Urban, string Specialization, double Cluster, double Warming, double Rainfall,
    double Water, double Stress, double Resources, double Pollution, double LocalBudget,
    string Priority, double Delivery, double Attractiveness, double HarvestFactor, double Productivity, int DryMonths = 0,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    double DroughtStress = 0, LocalResilience? Resilience = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    double? ReefHealth = null)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public double FederalTransfer { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public double AttractionShift { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public double WaterStressShift { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public HomeAdministration? Autonomy { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public double LocalReceipts { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public double EmploymentShift { get; init; }
    // Only the underlying sector trend carries over. Local shocks are reassessed each month.
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public double? EmploymentTrend { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public double InformalHousing { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public StateBudget? StateBudget { get; init; }
}

public sealed record LocalResilience(double Tension, double Unrest, int Months, double Risk,
    double Groundwater, double Recycling, double Irrigation, double Desalination, double Construction,
    double ElectricityShare, double WaterInvestment, double Congestion = 0, double VisitorWater = 0)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public double IrrigationShortage { get; init; }
}
public sealed record CivilRelation(string Partner, bool Recognized, double Contact, double Commerce,
    double Dispute, double Border, bool Accord, int Breaches, double Mediation, int QuietMonths)
{
    // One bit per closed month, newest in bit zero. Never count multiple
    // shipments in one month as consecutive trading months.
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public int DeliveryMonths { get; init; }
}
public sealed record CivicEconomy(double Risk, double ReputationLoss, double IntegrationLoad, double TechCycle,
    double VentureCapital, double DigitalExportsUsd, double RoyaltiesUsd, double RiskPremium,
    double Dependency, double Autonomy, ImmutableArray<CivilRelation> Relations)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public double Formalization { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public double ServiceCapacity { get; init; }
}
public sealed partial record DiplomaticMemory(string Partner, double Trust, int Honoured, int Breaches, DateOnly LastContact);
public sealed partial record Negotiation(string Forum, string Topic, string Partner, string Stage, int Round, double Offer,
    DateOnly Opened, DateOnly Updated, string Reason, string EventId);
public sealed partial record Society(DateOnly Published, double LivingStandard, double Administration, double HouseholdConfidence,
    double BusinessConfidence, double Urban, double WaterStress, double Resources, double Pollution,
    double GenerationShift, double Mobility, double LocalBudget, ImmutableArray<SocialStratum> Strata,
    ImmutableArray<DiplomaticMemory> Relations, Negotiation? Talks, string Priority, string Reason,
    string? DecisionId, double EnterpriseInvestment, double Consumption, CivicEconomy? Civic = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    double? ReefHealth = null)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public double StandardShift { get; init; }
}
public sealed record CooperationForum(string Name, string Focus, ImmutableArray<string> Members, DateOnly Founded,
    double Cohesion, int Agreements, int FractureYears = 0);
