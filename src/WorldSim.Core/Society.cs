using System.Collections.Immutable;

namespace WorldSim.Core;

// Proportions are fractions except public opinion, confidence, capacity and trust (0–100).
public sealed record SocialStratum(string Name, double Share, double EssentialShare, double BufferMonths,
    double Approval, double Opportunity);
public sealed record Community(double Urban, string Specialization, double Cluster, double Warming, double Rainfall,
    double Water, double Stress, double Resources, double Pollution, double LocalBudget,
    string Priority, double Delivery, double Attractiveness, double HarvestFactor, double Productivity, int DryMonths = 0,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    double DroughtStress = 0);
public sealed record DiplomaticMemory(string Partner, double Trust, int Honoured, int Breaches, DateOnly LastContact);
public sealed record Negotiation(string Forum, string Topic, string Partner, string Stage, int Round, double Offer,
    DateOnly Opened, DateOnly Updated, string Reason, string EventId);
public sealed record Society(DateOnly Published, double LivingStandard, double Administration, double HouseholdConfidence,
    double BusinessConfidence, double Urban, double WaterStress, double Resources, double Pollution,
    double GenerationShift, double Mobility, double LocalBudget, ImmutableArray<SocialStratum> Strata,
    ImmutableArray<DiplomaticMemory> Relations, Negotiation? Talks, string Priority, string Reason,
    string? DecisionId, double EnterpriseInvestment, double Consumption);
public sealed record CooperationForum(string Name, string Focus, ImmutableArray<string> Members, DateOnly Founded,
    double Cohesion, int Agreements, int FractureYears = 0);
