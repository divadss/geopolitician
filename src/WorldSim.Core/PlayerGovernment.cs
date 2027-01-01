using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace WorldSim.Core;

public sealed partial record PlayerState
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Delegation? Instructions { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public GovernmentOffice? Office { get; init; }

    [JsonIgnore]
    public bool InOffice => Office?.Leader.Status == "office";
}

// All monetary limits are percentages of a month's domestic output. A policy
// constrains the cabinet, never an unconditional source of appropriations.
public sealed record Delegation(int Reserve = 2, int Borrowing = 8, string Priority = "Healthcare",
    string Defence = "territorial", string Peace = "talks", string Diplomacy = "trade", string Scope = "routine");

public sealed record ProgrammeTerm(int Months, int Share);
public sealed record ProgrammeAllocation(string Source, double Amount, string? Region);

public sealed record PlayerOrder(Guid Id, Guid Branch, string StateId, long Mandate, string Action,
    string? Target = null, string? Option = null, int Value = 0, bool Lobby = false, Delegation? Policy = null,
    bool Confirm = false, string? Region = null, TreatyReply? Talks = null,
    CoalitionRequest? Coalition = null, ProgrammeTerm? Plan = null, Guid? Seat = null, int? Quality = null)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? PeaceMode { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public CampaignLimits? Limits { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ImmutableArray<string>? WarRegions { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Preparation { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ServiceOrder? Service { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public CabinetCommand? Cabinet { get; init; }
}

public sealed record GovernmentSeat(Guid Id, string Role, int Term, string Form, string? Party, DateOnly Since);
public sealed record SeatOrder(Guid Id, Guid Branch, string Country, string Role, int Term, string Form,
    string? Party, int Credits, int Version, string? Transition = null, string? NewForm = null);
public sealed record SeatReceipt(SeatOrder Order, Guid Seat, DateOnly On);

public sealed record StateReceipt(Guid Id, string StateId, string Action, DateOnly Submitted, string Result,
    string Reason, long Mandate, DateOnly? Review = null);

public sealed partial record GovernmentOffice(OfficeHolder Leader, Delegation Policy, ImmutableArray<PoliticalInterest> Interests,
    ImmutableArray<OfficialMotion> Agenda, ImmutableArray<OfficeRecord> Minutes, ImmutableArray<LeadershipTerm> Terms,
    ImmutableArray<GovernmentGoal> Goals)
{
    public DateOnly? LastReview { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateOnly? LastProgrammeClose { get; init; }
    public DateOnly? AuditDue { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateOnly? LastAudit { get; init; }
    public DateOnly? NextPetition { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateOnly? NextRestoration { get; init; }
    public int ProcurementCases { get; init; }
    // A cabinet can explicitly discontinue the service. Zero posts alone is
    // also the opening value before the player has issued any instructions.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool IntelligenceDirected { get; init; }
    public int IntelligenceStaff { get; init; }
    public DateOnly? IntelligenceSince { get; init; }
    public double IntelligenceSpending { get; init; }
    public string? AppointedHeir { get; init; }
    public string? Coalition { get; init; }
    public string? Party { get; init; }
    public string? Movement { get; init; }
    public DateOnly? PlatformSigned { get; init; }
    public DateOnly? OverrideUntil { get; init; }
    public DateOnly? Restored { get; init; }
    public OfficeCheckpoint? Checkpoint { get; init; }
    public DateOnly? NextReview { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateOnly? NextCommitment { get; init; }
    public string? Service { get; init; }
    public string? Emergency { get; init; }
    public DateOnly? EmergencyUntil { get; init; }
    public double MonthlyEmergency { get; init; }
    public DateOnly? PartyReview { get; init; }
}

public sealed record OfficeHolder(long Mandate, int Generation, DateOnly Born, DateOnly Since, string Status, string Form,
    int GovernmentTerm, double Health, double Popularity, double Standing, int Capital)
{
    public DateOnly? LeaveUntil { get; init; }
    public DateOnly? LastElection { get; init; }
    public DateOnly? LastCoup { get; init; }
    public DateOnly? Acceded { get; init; }
    public DateOnly? Dead { get; init; }
    public string? Host { get; init; }
    public int Elected { get; init; }
    public string? Cause { get; init; }
    public bool Campaigning { get; init; }
    public int Age(DateOnly day)
    {
        var through = Dead ?? (Status == "deceased" ? Since : day);
        if (through < day) day = through;
        var years = day.Year - Born.Year;
        return years - (Born.AddYears(years) > day ? 1 : 0);
    }
}

public sealed record PoliticalInterest(string Id, double Influence, double Trust, string Demand);

public sealed record OfficialMotion(Guid Id, long Mandate, string Action, string? Target, string? Option,
    int Value, bool Lobby, DateOnly Filed, DateOnly Review, string Stage, string Authority, string Sponsor,
    double Cost, string? Origin = null, string? Act = null, Delegation? Delegation = null, string? Region = null, TreatyReply? Talks = null,
    CoalitionRequest? Coalition = null, ProgrammeTerm? Plan = null)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public WithdrawalRequest? Withdrawal { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Guid? Seat { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? Quality { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateOnly? WarSince { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? PeaceMode { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public CampaignLimits? Limits { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ImmutableArray<string>? WarRegions { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Preparation { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ServiceOrder? Service { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Counterparty { get; init; }
}

public sealed record WithdrawalRequest(string Controller, string BattleId);

public sealed record BicameralVote(int LowerVotes, int LowerRequired, int UpperVotes, int UpperRequired);
public sealed record FiscalTerms(int Value, string? Option = null, ProgrammeTerm? Plan = null, string? Region = null);

public sealed record OfficeRecord(DateOnly On, string Action, string Result, string Reason, string Authority,
    string Sponsor, string? Target = null, double Cost = 0, int? Votes = null, int? Required = null)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public Guid MotionId { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Counterparty { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public BicameralVote? Chambers { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public FiscalTerms? Bill { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Option { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Region { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? Value { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? Quality { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? PeaceMode { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public CampaignLimits? Limits { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ImmutableArray<string>? WarRegions { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Preparation { get; init; }
}

public sealed record OfficeCheckpoint(DateOnly On, double Cash, double Debt, long Residents, double Output,
    int Personnel, long Losses, int Fronts, double Approval, double Food, double Power);

public sealed record LeadershipTerm(int Generation, string Form, string? Party, string Entry, OfficeCheckpoint Opening,
    string? Departure = null, OfficeCheckpoint? Closing = null, int Kept = 0, int Broken = 0, int Crises = 0);

public sealed record GovernmentGoal(string Metric, string Office, string Funding, double Opening, double Target,
    double Current, DateOnly Started, DateOnly Deadline, string Status, int Generation, int Interruptions = 0,
    double Delivered = 0, double Paid = 0, int Routes = 0)
{
    public long Mandate { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ProgrammeAllocation? Allocation { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Unavailable { get; init; }
    public double? OriginalTarget { get; init; }
    public DateOnly? DecidedOn { get; init; }
    public string? Decision { get; init; }
}
