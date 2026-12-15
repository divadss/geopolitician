using System.Collections.Immutable;

namespace WorldSim.Core;

// Proportions are fractions except public opinion, confidence, capacity and trust (0–100).
public sealed record SocialStratum(string Name, double Share, double EssentialShare, double BufferMonths,
    double Approval, double Opportunity, double RelativeFertility = 1);
public sealed record Community(double Urban, string Specialization, double Cluster, double Warming, double Rainfall,
    double Water, double Stress, double Resources, double Pollution, double LocalBudget,
    string Priority, double Delivery, double Attractiveness, double HarvestFactor, double Productivity, int DryMonths = 0,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    double DroughtStress = 0, LocalResilience? Resilience = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    double? ReefHealth = null);

public sealed record LocalResilience(double Tension, double Unrest, int Months, double Risk,
    double Groundwater, double Recycling, double Irrigation, double Desalination, double Construction,
    double ElectricityShare, double WaterInvestment, double Congestion = 0, double VisitorWater = 0)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public double IrrigationShortage { get; init; }
}
public sealed record CivilRelation(string Partner, bool Recognized, double Contact, double Commerce,
    double Dispute, double Border, bool Accord, int Breaches, double Mediation, int QuietMonths);
public sealed record CivicEconomy(double Risk, double ReputationLoss, double IntegrationLoad, double TechCycle,
    double VentureCapital, double DigitalExportsUsd, double RoyaltiesUsd, double RiskPremium,
    double Dependency, double Autonomy, ImmutableArray<CivilRelation> Relations);
public sealed record DiplomaticMemory(string Partner, double Trust, int Honoured, int Breaches, DateOnly LastContact);
public sealed record Negotiation(string Forum, string Topic, string Partner, string Stage, int Round, double Offer,
    DateOnly Opened, DateOnly Updated, string Reason, string EventId);
public sealed record Society(DateOnly Published, double LivingStandard, double Administration, double HouseholdConfidence,
    double BusinessConfidence, double Urban, double WaterStress, double Resources, double Pollution,
    double GenerationShift, double Mobility, double LocalBudget, ImmutableArray<SocialStratum> Strata,
    ImmutableArray<DiplomaticMemory> Relations, Negotiation? Talks, string Priority, string Reason,
    string? DecisionId, double EnterpriseInvestment, double Consumption, CivicEconomy? Civic = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    double? ReefHealth = null);
public sealed record CooperationForum(string Name, string Focus, ImmutableArray<string> Members, DateOnly Founded,
    double Cohesion, int Agreements, int FractureYears = 0);
