using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace WorldSim.Core;

// An enacted reorganization can leave the sitting mandate intact. The
// new chamber sizes apply when that legislature is actually replaced.
public sealed record ChamberReform(int Seats, int PreviousUpper);

public sealed record UpperRenewal(int Years, int Portion, int Month, int FirstYear = 2000,
    bool Regional = false, bool Concurrent = false);

// Single-member lower-house elections. Qualification can be a share of
// the registered electorate, not just of valid ballots in the first round.
public sealed record DistrictRunoff(double First = 50, double FirstRegistered = 0,
    double AdvanceRegistered = 0, bool Inclusive = false)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double MinimumTurnout { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double MinimumFinalTurnout { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double AdvanceShare { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool ThirdPlace { get; init; }

    internal bool Valid => First is > 0 and <= 100 && FirstRegistered is >= 0 and <= 100 &&
        AdvanceRegistered is >= 0 and <= 100 && MinimumTurnout is >= 0 and <= 100 &&
        AdvanceShare is >= 0 and <= 100 && MinimumFinalTurnout >= 0 && MinimumFinalTurnout <= MinimumTurnout;

    // A repeat of an invalid poll is open to all nominees. The same
    // turnout is used for both rounds in the regional return.
    internal bool Repeat(double turnout) => MinimumFinalTurnout > 0 && turnout <= MinimumTurnout;

    internal bool Decisive(double votes, double total, double turnout) =>
        total > 0 && turnout > 0 && turnout >= MinimumTurnout && !Repeat(turnout) &&
        (Inclusive ? 100 * votes >= First * total : 100 * votes > First * total) &&
        votes * turnout >= FirstRegistered * total;
}

public sealed record DirectPremierLaw(int SpecialDays = 60, int FormationDays = 45,
    DayOfWeek Day = DayOfWeek.Tuesday, int ConcurrentMonths = 12, int Sponsors = 10,
    int Signatures = 50000, int RunoffDays = 14, int BudgetMonths = 3);

// Specifics of a legislature. A replacement charter negotiates its own
// electoral settlement and does not inherit the original participation law.
public sealed record RepresentationRules(string? Method = null, double? Threshold = null,
    int Upper = 0, bool Preferential = false, UpperRenewal? Renewal = null,
    bool Compulsory = false, bool ConcurrentTurnout = false, bool MemberVotes = false,
    int Delegations = 0, IReadOnlyDictionary<string, int>? Constituencies = null,
    bool LeadershipVote = false, int? SecondWindow = null, int IndirectLimit = 0,
    ImmutableArray<string>? CompulsoryRegions = null)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public LocalBallots? Local { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public LinkedPresidency? Presidency { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DirectPremierLaw? Premier { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DistrictRunoff? Runoff { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? DistrictSize { get; init; }

    // Separate direct votes on one negotiated date. Authorizing one
    // election does not establish a regular legislature or presidency cycle.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool ByAgreement { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool MajorityCorrection { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool RoundThreshold { get; init; }

    public bool RoundsThreshold(PoliticalSystem system) => RoundThreshold &&
        system is { Method: "Largest remainder", Threshold: > 0 } &&
        system.Act is not ({ Method: not null } or { Threshold: not null } or { Allocation: not null } or { ReservedParty: not null });

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ChamberReform? Reform { get; init; }

    public bool RequiresParticipation(string region) => Compulsory ||
        CompulsoryRegions is { } regions && regions.Contains(region);

    internal void Validate(string id, ConstitutionalRules charter)
    {
        Local?.Validate(id);
        Presidency?.Validate(id, charter);
        if (Method != null && string.IsNullOrWhiteSpace(Method) ||
            Threshold is < 0 or > 100 || Upper is < 0 or > 5000 ||
            Reform is { Seats: < 2 or > 10000 } or { PreviousUpper: < 0 or > 5000 } ||
            ByAgreement && (charter.Executive != ExecutiveModel.Transitional ||
                charter.Head != HeadSelection.Popular || Method != "Plurality" || Presidency != null || Premier != null) ||
            MajorityCorrection && Method != "Transferable vote" ||
            RoundThreshold && (Method != "Largest remainder" || Threshold is not (>= 1 and <= 100) ||
                Threshold != Math.Truncate(Threshold.Value)) ||
            DistrictSize != null && (Method is not ("Transferable vote" or CandidateDistricts.SingleChoiceMethod) ||
                DistrictSize is < 2 or > 99) ||
            Runoff is { } runoff && (Method != "Two rounds" || !runoff.Valid) ||
            Renewal is { } renewal && (Upper == 0 || renewal.Years is < 1 or > 12 ||
                renewal.Month is < 1 or > 12 || renewal.Portion < 1 || renewal.Portion > Upper ||
                renewal.FirstYear is < 1 or > 9999) ||
            CompulsoryRegions is { } local && (Compulsory || local.IsDefaultOrEmpty ||
                local.Any(string.IsNullOrEmpty) || local.Distinct().Count() != local.Length) ||
            Delegations is < 0 or 1 or > 256 || Delegations > 0 && !MemberVotes ||
            IndirectLimit is < 0 or > 10 || IndirectLimit > 0 &&
                (!MemberVotes || charter.Head != HeadSelection.Parliament || charter.Executive != ExecutiveModel.AssemblyPresident) ||
            Constituencies is { } seats && (!MemberVotes || seats.Count == 0 ||
                seats.Any(s => string.IsNullOrWhiteSpace(s.Key) || s.Value is < 1 or > 5000)) ||
            Premier is { } direct && (charter.Executive != ExecutiveModel.Parliamentary ||
                !Enum.IsDefined(direct.Day) || direct.SpecialDays is < 15 or > 180 ||
                direct.FormationDays is < 7 or > 180 || direct.RunoffDays is < 1 or > 60 ||
                direct.Sponsors < 1 || direct.Signatures < 1 || direct.BudgetMonths is < 1 or > 12 ||
                direct.ConcurrentMonths is < 0 or > 24 || charter.Articles?.Constructive == true) ||
            SecondWindow is < 1 or > 12 || SecondWindow != null && !charter.Confidence)
            throw new InvalidDataException($"Invalid representation rules for {id}.");
    }
}

[JsonConverter(typeof(JsonStringEnumConverter<BlocRole>))]
public enum BlocRole { Council, Local, Public }

public sealed record AuthorityBloc(BlocRole Role, string Name, double Scale = 1, double? Influence = null,
    double Competition = 0, double Checks = 0)
{
    public static bool Invalid(ImmutableArray<AuthorityBloc>? groups) => groups is { } values &&
        (values.Select(b => b.Role).Distinct().Count() != values.Length ||
            values.Any(b => !Enum.IsDefined(b.Role) || string.IsNullOrWhiteSpace(b.Name) ||
                b.Scale is <= 0 or > 4 || b.Influence is <= 0 or > 100 ||
                b.Competition is < 0 or > 1 || b.Checks is < 0 or > 1));
}
