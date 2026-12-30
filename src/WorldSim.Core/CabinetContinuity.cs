using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace WorldSim.Core;

// The server accepts one edit at a time. No client-supplied mandates, costs,
// review dates, execution results or nested orders are ever deserialized here.
public sealed record CabinetCommand(string Kind, string? Key = null, string? Area = null, string? Mode = null,
    string? Metric = null, string? Comparison = null, int Threshold = 0, int Priority = 5, int Days = 0,
    int Amount = 0, string? Partner = null, Guid? Item = null, string? Message = null);

public sealed record StandingRule(Guid Id, string Key, string Metric, string Comparison, int Threshold,
    int Priority, DateOnly? Until, int Amount, string? Partner, DateOnly? Last = null,
    DateOnly? Asked = null, bool Declined = false, string? Subject = null, DateOnly? ReplyBy = null);

public sealed record MinistryInstruction(string Area, string Mode);
public sealed record CabinetEntry(DateOnly On, string Key, string Reason, string Result,
    string? Metric = null, double? Observed = null, Guid? Motion = null, string? Subject = null);
public sealed record CabinetScheme(string Name, ImmutableArray<MinistryInstruction> Ministries,
    ImmutableArray<StandingRule> Rules, ImmutableArray<string> Forbidden, int Budget, int Responses);
public sealed record CabinetAssignment(Guid Id, string Key, string? Target, string Option, DateOnly On,
    DateOnly Review, int Amount, int Completed = 0, double Paid = 0, double Opening = 0, string? Status = null);
public sealed record EmbassyNote(Guid Id, DateOnly On, string Sender, string Recipient, string Topic,
    string Body, DateOnly Expires, string? Reply = null, bool Confidential = false);
// The proposer changes with every counteroffer. The payer and beneficiary
// only change when both sides agree to a new instrument.
public sealed record CabinetAccord(Guid Id, string Kind, string From, string To, string Proposer,
    int Scale, int Months, bool Secret, DateOnly Offered, DateOnly Due, int Round = 1,
    string Status = "pending", int Delivered = 0, double PaidUsd = 0, int Missed = 0,
    string? Third = null, long? OtherMandate = null, int? OtherTerm = null);

public sealed record CabinetDilemma(Guid Id, string Issue, string? Subject, DateOnly On, DateOnly Due,
    string? Choice = null, string? Result = null, double Opening = 0);

public sealed record CabinetPlan(long Mandate, Guid? Seat, int Term, CabinetScheme Scheme,
    ImmutableArray<CabinetEntry> Log, ImmutableArray<CabinetScheme> Templates,
    ImmutableArray<CabinetAssignment> Assignments, ImmutableArray<EmbassyNote> Letters)
{
    public ImmutableArray<CabinetAccord> Accords { get; init; } = [];
    public ImmutableArray<CabinetDilemma> Dilemmas { get; init; } = [];
    public bool ReceiveRelief { get; init; }
    public DateOnly? LastContact { get; init; }
    public DateOnly? LastCouncil { get; init; }
    public DateOnly? Until { get; init; }
    public DateOnly? Reviewed { get; init; }
    public DateOnly? SpentOn { get; init; }
    public double Spent { get; init; }
    public Guid? Deputy { get; init; }
    public DateOnly? DeputyUntil { get; init; }
    public OfficeCheckpoint? Opening { get; init; }
    public OfficeCheckpoint? Hundred { get; init; }
    public OfficeCheckpoint? Annual { get; init; }
}

public sealed partial record GovernmentOffice
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public CabinetPlan? Continuity { get; init; }
}
