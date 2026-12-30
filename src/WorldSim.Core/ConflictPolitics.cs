using System.Collections.Immutable;

namespace WorldSim.Core;

// The monthly ledger holds observations, never a forecast of the next cabinet decision.
public sealed record ServiceMonth(int Regulars, int Mobilized, int Recruits, int Graduates, int Departures,
    double Professionalism, double Experience, double Morale, double Weariness, double RecoveryBurden,
    string ReserveStatus, double Output, double SpendingShare, int ActiveDays, long Deaths, long Displaced,
    double ExtraCost, double PriceIndex, int Training = 0)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public double UnpaidShare { get; init; }
}

public sealed record ConflictPolitics(string Cause, double Pressure, int Months, string GoalA, string GoalB,
    ImmutableArray<ForeignResponse> Responses, ImmutableArray<ConflictMilestone> Timeline, double RegionalStrain = 0)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public DiplomaticDemand? Demand { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public ProxyBacking? Backing { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public EscalationBlock? LastBlock { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool Acute { get; init; }
}

// The casus belli belongs to the episode, even when a later cabinet revises its aims.
public sealed record WarResponsibility(DateOnly Since, string Attacker, string Defender, string Goal,
    double Severity, ImmutableArray<string> Coalition)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public ImmutableArray<string>? Suppliers { get; init; }
}

public sealed record EscalationBlock(DateOnly On, string Reason);

public sealed record ForeignResponse(string CountryId, string Partner, string Decision, string Basis, DateOnly On, double Mediation)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool Constrained { get; init; }
}
public sealed record ConflictMilestone(DateOnly On, string Decision);
