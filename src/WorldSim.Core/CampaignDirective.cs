using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace WorldSim.Core;

// Constraints on the current deployment mandate. Never an appropriation or a power to declare war.
public sealed record CampaignDirective
{
    public int Days { get; init; }
    public int Overseas { get; init; } = 100;
    public int Home { get; init; }
    public int Callup { get; init; } = 100;
    public int Debt { get; init; }
    public int Acceptable { get; init; }
    public int DelegatedDays { get; init; }
    public string Aim { get; init; } = "retain";
    public string Priority { get; init; } = "primary";
    public string Reinforce { get; init; } = "balanced";
    public string Spending { get; init; } = "balanced";
    public string Aid { get; init; } = "accept";
    public string Boundary { get; init; } = "open";
    public bool Audit { get; init; }
    public bool Preserve { get; init; }
    public bool Observers { get; init; }
    public int Reparations { get; init; } = 100;
    public string Settlement { get; init; } = "negotiate";
    public string Recovery { get; init; } = "balanced";
    public string Withdrawal { get; init; } = "normal";
    public string Relations { get; init; } = "normal";
    public CampaignRule? First { get; init; }
    public CampaignRule? Second { get; init; }
    public bool Valid() => Days is >= 0 and <= 3650 && DelegatedDays is >= 0 and <= 3650 &&
        Overseas is >= 0 and <= 100 && Home is >= 0 and <= 100 && Callup is >= 0 and <= 100 &&
        Debt is >= 0 and <= 1000 && Acceptable is >= 0 and <= 100 && Reparations is >= 0 and <= 100 &&
        Aim is "retain" or "limit" or "defence" && Priority is "primary" or "secondary" or "home" && Reinforce is "balanced" or "replace" or "expand" &&
        Spending is "balanced" or "civil" or "transport" or "repair" && Aid is "accept" or "domestic" &&
        Boundary is "open" or "targets" or "original" &&
        Settlement is "negotiate" or "borders" or "exchange" or "supervised" &&
        Recovery is "balanced" or "services" or "security" && Withdrawal is "normal" or "early" or "phased" &&
        Relations is "normal" or "dialogue" or "guard" && First?.Valid() != false && Second?.Valid() != false;
}

public sealed record CampaignRule(string Metric, int Value, string Action, string? Also = null, int Threshold = 0,
    bool Either = false, int ResumeDays = 7)
{
    private static bool Check(string? metric, int n) => n >= 0 && (metric switch
    {
        "losses" => n <= 100000000,
        "duration" or "stalled" => n <= 3650,
        "supply" or "support" or "readiness" or "progress" or "exhaustion" or "cost" => n <= 100,
        "opponents" => n <= 512,
        _ => false
    });
    public bool Valid() => Check(Metric, Value) && (Also == null ? Threshold == 0 : Check(Also, Threshold)) &&
        ResumeDays is >= 1 and <= 180 && Action is "contain" or "defend" or "recover" or "talks";
}

public sealed record CampaignObservation(DateOnly On, int Committed, int Engaged, int Supply, int Readiness,
    int Equipment, long Losses, double Progress, string Action, string Reason, int Fronts, int Isolated,
    int EnemyReported, DateOnly? LastContact, int Confidence, int Discrepancies, long Correction, int Secondary,
    double CostUsd, int Relief, int Worn);

public sealed record CampaignRecord(DateOnly Issued, DateOnly? ClearSince, DateOnly? StalledSince,
    CampaignObservation Current, ImmutableArray<CampaignObservation> History, ImmutableArray<StaffMinute> Decisions);

public sealed partial record WarMandate
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateOnly? Issued { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? OriginalTheatre { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public CampaignRecord? Review { get; init; }
}

public sealed partial record BattleState
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? OriginBattle { get; init; }
}
