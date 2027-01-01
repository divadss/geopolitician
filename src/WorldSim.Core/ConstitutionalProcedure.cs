using System.Text.Json.Serialization;

namespace WorldSim.Core;

[JsonConverter(typeof(JsonStringEnumConverter<AssentRule>))]
public enum AssentRule { Formal, Return, Majority, ThreeFifths, TwoThirds, Absolute, Judicial }

[JsonConverter(typeof(JsonStringEnumConverter<DissolutionRule>))]
public enum DissolutionRule { Fixed, FailedConfidence, Discretionary, CabinetAdvice, FailedFormation }

// The power of a chamber to end its term exists independently of
// the circumstances under which the executive may call a new election.
[JsonConverter(typeof(JsonStringEnumConverter<EarlyVoteRule>))]
public enum EarlyVoteRule { Cast, Present, Absolute, ThreeFifths, TwoThirds }

public sealed record EarlyElectionVote(DateOnly On, EarlyVoteRule Rule, ConfidenceDivision Votes)
{
    public int Required => Rule switch
    {
        EarlyVoteRule.Cast => (Votes.Present - Votes.Abstain) / 2 + 1,
        EarlyVoteRule.Present => Votes.Present / 2 + 1,
        EarlyVoteRule.Absolute => Votes.Total / 2 + 1,
        EarlyVoteRule.ThreeFifths => (3 * Votes.Total + 4) / 5,
        EarlyVoteRule.TwoThirds => (2 * Votes.Total + 2) / 3,
        _ => int.MaxValue
    };

    public int Quorum => Rule switch
    {
        EarlyVoteRule.Cast => (Votes.Total + 2) / 3,
        EarlyVoteRule.Present => Votes.Total / 2 + 1,
        _ => 0
    };

    public bool Approved => Votes is { Total: > 0, Yes: > 0, Abstain: >= 0, Absent: >= 0, Vacancies: >= 0, No: >= 0 } &&
        Votes.Yes >= Required && Votes.Present >= Quorum;
}

[JsonConverter(typeof(JsonStringEnumConverter<WarApproval>))]
public enum WarApproval { Executive, Review, Prior, Council }

// Separation of constitutional minima and the usual time between
// nominations lets a parliament try a new majority before any deadline.
public sealed record FormationLaw(int Attempts, int IntervalDays, bool Ranked = false,
    int MinimumDays = 0, int MinimumMonths = 0, bool Mandatory = false,
    bool IndependentCaretaker = false, int OrdinaryWindow = 0, bool OverrideInterval = false)
{
    internal void Validate(string id)
    {
        if (Attempts is < 1 or > 12 || IntervalDays is < 1 or > 120 || MinimumDays is < 0 or > 366 ||
            MinimumMonths is < 0 or > 12 || MinimumDays != 0 && MinimumMonths != 0 ||
            OrdinaryWindow is < 0 or > 12 || OverrideInterval && !Mandatory)
            throw new InvalidDataException($"Invalid government formation timetable in {id}.");
    }
}

public sealed record FormationRound(DateOnly Due, DateOnly? FirstRejection, int Rejections,
    IReadOnlyList<string> Tries, string? CauseId);

// These limits bind the office dissolving parliament. They need not
// prevent the chamber itself from voting to shorten its mandate.
public sealed record DissolutionLimits(int FirstMonths = 0, int LastMonths = 0,
    bool Overlap = false, bool RetainCalendar = false, bool OncePerYear = false, bool FormationException = false)
{
    internal void Validate(string id)
    {
        if (FirstMonths is < 0 or > 24 || LastMonths is < 0 or > 24 || Overlap && LastMonths == 0 ||
            FormationException && FirstMonths == 0)
            throw new InvalidDataException($"Invalid dissolution limits in {id}.");
    }
}

// Unspecified articles use the conventional defaults for this executive.
// Constitutional amendments change individual articles without restarting terms.
public sealed record ProcedureArticles(AssentRule? Assent = null, DissolutionRule? Dissolution = null,
    int? DissolutionInterval = null, bool Constructive = false, bool? Impeachment = null,
    int? AppropriationMonths = null, int? IndirectYears = null, int? EmergencyTerm = null,
    int? Renewals = null, WarApproval? Deployment = null, int? ReviewMonths = null,
    bool GuardianReview = false, bool NegativeConfidence = false,
    WarChamber WarChamber = WarChamber.Assembly, int? RatificationDays = null, bool TerritorialDefence = false)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? DefensiveWarOnly { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? PresidentialCommand { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public InvestitureRule? Investiture { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public EarlyVoteRule? EarlyVote { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? ElectionDays { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DissolutionLimits? Limits { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public FormationLaw? Formation { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public MinistryLaw? Ministry { get; init; }

    internal void Validate(string id)
    {
        Limits?.Validate(id);
        Formation?.Validate(id);
        if (Investiture is { } rule && !Enum.IsDefined(rule) ||
            EarlyVote is { } early && !Enum.IsDefined(early) || ElectionDays is < 1 or > 180 ||
            Assent is { } veto && !Enum.IsDefined(veto) ||
            Dissolution is { } poll && !Enum.IsDefined(poll) ||
            Deployment is { } war && !Enum.IsDefined(war) ||
            DissolutionInterval is < 0 or > 60 || AppropriationMonths is < 0 or > 12 ||
            IndirectYears is < 1 or > 10 || EmergencyTerm is < 1 or > 12 || Renewals is < 0 or > 12 ||
            ReviewMonths is < 1 or > 36 || !Enum.IsDefined(WarChamber) || RatificationDays is < 1 or > 365 ||
            RatificationDays != null && Deployment != WarApproval.Review)
            throw new InvalidDataException($"Invalid constitutional procedure for {id}.");
    }
}

public readonly record struct ConstitutionalProcedure(AssentRule Assent, DissolutionRule Dissolution,
    int DissolutionInterval, bool Constructive, bool Impeachment, int? AppropriationMonths,
    int IndirectYears, int EmergencyTerm, int Renewals, WarApproval Deployment, int ReviewMonths,
    bool GuardianReview, bool NegativeConfidence)
{
    public InvestitureRule Investiture { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public EarlyVoteRule? EarlyVote { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? ElectionDays { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DissolutionLimits? Limits { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public FormationLaw? Formation { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public MinistryLaw? Ministry { get; init; }

    public static ConstitutionalProcedure For(ConstitutionalRules rules)
    {
        var overrides = rules.Articles;
        var royal = rules.Executive == ExecutiveModel.Royal;
        var president = rules.Executive == ExecutiveModel.Presidential;
        var dual = rules.Executive == ExecutiveModel.Dual;
        var committee = rules.Executive is ExecutiveModel.Council or ExecutiveModel.Directory or ExecutiveModel.Party;
        var indirect = rules.Head == HeadSelection.Parliament;
        var ordinaryAssent = royal && rules.HeadPower >= 70 ? AssentRule.Absolute :
            president ? AssentRule.TwoThirds : dual ? AssentRule.Majority :
            rules.Crown != null || committee || rules.HeadPower < 8 ? AssentRule.Formal : AssentRule.Return;
        return new(overrides?.Assent ?? ordinaryAssent,
            overrides?.Dissolution ?? (dual ? DissolutionRule.Discretionary :
                rules.Confidence ? DissolutionRule.FailedConfidence : DissolutionRule.Fixed),
            overrides?.DissolutionInterval ?? 6, overrides?.Constructive == true,
            overrides?.Impeachment ?? (rules.Crown == null && (dual || president || indirect)),
            overrides?.AppropriationMonths, overrides?.IndirectYears ?? 5,
            overrides?.EmergencyTerm ?? (president || royal ? 3 : 2), overrides?.Renewals ?? 2,
            overrides?.Deployment ?? (committee ? WarApproval.Council :
                royal ? WarApproval.Executive : rules.Confidence ? WarApproval.Prior : WarApproval.Review),
            overrides?.ReviewMonths ?? 6, overrides?.GuardianReview ?? false, overrides?.NegativeConfidence == true)
        {
            EarlyVote = overrides?.EarlyVote,
            ElectionDays = overrides?.ElectionDays,
            Limits = overrides?.Limits,
            Formation = overrides?.Formation,
            Ministry = overrides?.Ministry,
            Investiture = overrides?.Investiture ?? (overrides?.NegativeConfidence == true
                ? InvestitureRule.NoMajorityAgainst : InvestitureRule.Absolute)
        };
    }
}

public sealed record ImpeachmentCase(DateOnly Filed, string? Party, int Charges, int Votes, int Required,
    string Status, DateOnly? Decided = null);
public sealed record LegislativeCrisis(int StalledMonths, int BudgetMonths, string Appropriations,
    DateOnly? Dissolved = null, DateOnly? LastRejection = null, string? Dispute = null, ImpeachmentCase? Case = null,
    DateOnly? CaretakerUntil = null);
