using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace WorldSim.Core;

public sealed record ReliefProgramme(string Kind, DateOnly Until, double Monthly);
public sealed record StandingReceipt(Guid Rule, Guid Motion, string Key, DateOnly Filed, string? Subject,
    DateOnly? Completed = null, double Opening = 0, double? Closing = null);
public sealed record CabinetRemit(int Economy, int Defence, int Households, int Stability, int Diplomacy,
    int Risk, int DebtLimit, DateOnly Until, ImmutableArray<string> Delegated)
{
    public ImmutableArray<OfficeCheckpoint> History { get; init; } = [];
    public DateOnly? Reviewed { get; init; }
    public string? Previous { get; init; }
    public DateOnly? Shift { get; init; }
    public bool Rationed { get; init; }
    public string? PriorStrategy { get; init; }
    public Guid? LastStrategy { get; init; }
    public Guid? LastRation { get; init; }
    public int EffectiveRisk { get; init; }
    public string? Crisis { get; init; }
}
public sealed record CivicAgenda
{
    public ImmutableArray<CivicCase> Matters { get; init; } = [];
    public ImmutableArray<MajorityDeal> Compromises { get; init; } = [];
    public ImmutableArray<PromiseWeight> Weights { get; init; } = [];
    public DateOnly? LastPetition { get; init; }
    public DateOnly? LastContest { get; init; }
    public int Distortion { get; init; }
    public double Control { get; init; } = 100;
    public string? Rival { get; init; }
    public string? Successor { get; init; }
    public DateOnly? SafePassage { get; init; }
    public int Liberalisation { get; init; }
}
public sealed record PromiseWeight(string Metric, int Importance);
public sealed record MajorityDeal(Guid Bill, string Party, string Chapter, DateOnly Until);
public sealed record CivicCase(Guid Id, string Kind, string? Target, string? Option, int Amount, DateOnly On,
    DateOnly Due, string? Result = null, double? Value = null, string? Party = null);
public sealed partial record PlayerState
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public ImmutableArray<JointConference> Conferences { get; init; }
}
public sealed record JointConference(Guid Id, string Kind, string Sponsor, ImmutableArray<string> Members, string? Target,
    int Amount, int Rate, int Months, DateOnly On, DateOnly Due, ImmutableArray<string> Votes,
    string Status = "pending", int Stage = 0, double Principal = 0, double Paid = 0, Guid? Parent = null,
    string? Condition = null, string? Region = null, string? Treaty = null, int Misses = 0);
