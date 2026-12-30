using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace WorldSim.Core;

// The server accepts one edit at a time. No client-supplied mandates, costs,
// review dates, execution results or nested orders are ever deserialized here.
public sealed record CabinetCommand(string Kind, string? Key = null, string? Area = null, string? Mode = null,
    string? Metric = null, string? Comparison = null, int Threshold = 0, int Priority = 5, int Days = 0,
    int Amount = 0, string? Partner = null, Guid? Item = null, string? Message = null,
    CabinetCondition? Condition = null, Guid? After = null, string? Group = null, PactOptions? Terms = null);

public sealed record CabinetCondition(string Join, string Metric, string Comparison, int Threshold);
public sealed record PactOptions(string? Member = null, string? Clause = null, int Minimum = 0,
    int Penalty = 0, bool Arbitration = false, string? Region = null, string? Across = null);

public sealed record StandingRule(Guid Id, string Key, string Metric, string Comparison, int Threshold,
    int Priority, DateOnly? Until, int Amount, string? Partner, DateOnly? Last = null,
    DateOnly? Asked = null, bool Declined = false, string? Subject = null, DateOnly? ReplyBy = null,
    CabinetCondition? Condition = null, Guid? After = null, string? Group = null, Guid? Filed = null, Guid? Consumed = null);

public sealed record MinistryInstruction(string Area, string Mode, int Ceiling = 10);
public sealed record CabinetVersion(DateOnly On, CabinetScheme Scheme, DateOnly? Until);
public sealed record DepartmentCost(string Area, double Cost);
public sealed record DepartmentTrust(string Area, double Trust);
public sealed record PolicyReview(string Key, string? Target, DateOnly On, DateOnly Due, double Initial,
    double Cost, double? Closing = null, double AnnualService = 0, DateOnly? NextService = null);
public sealed record PublicPromise(string Metric, double Initial, double Target, DateOnly Due, double? Closing = null, DateOnly? Judged = null);
public sealed record SupportDeal(string Party, string Area, Guid First, Guid Second, DateOnly Until);
public sealed record CabinetPolitics
{
    public ImmutableArray<PublicPromise> Promises { get; init; } = [];
    public ImmutableArray<SupportDeal> Deals { get; init; } = [];
    public ImmutableArray<DepartmentTrust> Trust { get; init; } = [];
    public DateOnly? Reviewed { get; init; }
    public DateOnly? Leak { get; init; }
    public DateOnly? Challenge { get; init; }
    public double Dissent { get; init; }
    public int Cases { get; init; }
}
public sealed record CabinetEntry(DateOnly On, string Key, string Reason, string Result,
    string? Metric = null, double? Observed = null, Guid? Motion = null, string? Subject = null);
public sealed record CabinetScheme(string Name, ImmutableArray<MinistryInstruction> Ministries,
    ImmutableArray<StandingRule> Rules, ImmutableArray<string> Forbidden, int Budget, int Responses, int Duration = 0, bool Guard = false, bool PauseWorks = true);
public sealed record CabinetAssignment(Guid Id, string Key, string? Target, string Option, DateOnly On,
    DateOnly Review, int Amount, int Completed = 0, double Paid = 0, double Opening = 0, string? Status = null,
    int Stages = 1, double Contract = 0, int Delays = 0, string? Hold = null);
public sealed record EmbassyNote(Guid Id, DateOnly On, string Sender, string Recipient, string Topic,
    string Body, DateOnly Expires, string? Reply = null, bool Confidential = false);
// The proposer changes with every counteroffer. The payer and beneficiary
// only change when both sides agree to a new instrument.
public sealed record CabinetAccord(Guid Id, string Kind, string From, string To, string Proposer,
    int Scale, int Months, bool Secret, DateOnly Offered, DateOnly Due, int Round = 1,
    string Status = "pending", int Delivered = 0, double PaidUsd = 0, int Missed = 0,
    string? Third = null, long? OtherMandate = null, int? OtherTerm = null,
    string? Region = null, double Volume = 0, double Supplied = 0, int BuyerMisses = 0, int SellerMisses = 0,
    string? Fault = null, PactOptions? Terms = null, bool MemberAccepted = false, double PenaltyPaid = 0,
    DateOnly? SignedOn = null, double Principal = 0, bool Disclosed = false);

public sealed record CabinetDilemma(Guid Id, string Issue, string? Subject, DateOnly On, DateOnly Due,
    string? Choice = null, string? Result = null, double Opening = 0, string? Demand = null, int Level = 0, string? Rival = null, int? Offer = null, int Urgency = 0, double? Current = null,
    string? Approach = null, int Years = 1, bool Delegated = false);

public sealed record CabinetPlan(long Mandate, Guid? Seat, int Term, CabinetScheme Scheme,
    ImmutableArray<CabinetEntry> Log, ImmutableArray<CabinetScheme> Templates,
    ImmutableArray<CabinetAssignment> Assignments, ImmutableArray<EmbassyNote> Letters)
{
    public ImmutableArray<CabinetAccord> Accords { get; init; } = [];
    public ImmutableArray<CabinetDilemma> Dilemmas { get; init; } = [];
    public ImmutableArray<CabinetVersion> History { get; init; } = [];
    public ImmutableArray<DepartmentCost> Costs { get; init; } = [];
    public ImmutableArray<PolicyReview> Outcomes { get; init; } = [];
    public ImmutableArray<StandingReceipt> Executions { get; init; } = [];
    public CabinetRemit? Remit { get; init; }
    public BargainingMandate? Bargaining { get; init; }
    public ImmutableArray<CabinetExperience> Experience { get; init; } = [];
    public ImmutableArray<SideAgreement> SideAgreements { get; init; } = [];
    public CivicAgenda Civic { get; init; } = new();
    public CabinetPolitics Politics { get; init; } = new();
    public string? BeforeAttack { get; init; }
    public CabinetScheme? Peace { get; init; }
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

public sealed record DiplomaticRecord(DateOnly On, string Peer, string Kind, string Outcome, int Change);
public sealed partial record PlayerState
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public ImmutableArray<DiplomaticRecord> Reliability { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public ImmutableArray<CabinetAccord> Obligations { get; init; }
}

public sealed partial record GovernmentOffice
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public ImmutableArray<ReliefProgramme> AdditionalRelief { get; init; }
    public IEnumerable<ReliefProgramme> ReliefAt(DateOnly on)
    {
        if (Emergency != null && EmergencyUntil is { } end && end > on)
            yield return new(Emergency, end, MonthlyEmergency);
        if (!AdditionalRelief.IsDefaultOrEmpty)
            foreach (var item in AdditionalRelief)
                if (item.Until > on) yield return item;
    }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public CabinetPlan? Continuity { get; init; }
}
