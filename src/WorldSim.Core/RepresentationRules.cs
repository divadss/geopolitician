using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace WorldSim.Core;

public sealed record UpperRenewal(int Years, int Portion, int Month, int FirstYear = 2000,
    bool Regional = false, bool Concurrent = false);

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
    public DirectPremierLaw? Premier { get; init; }

    public bool RequiresParticipation(string region) => Compulsory ||
        CompulsoryRegions is { } regions && regions.Contains(region);

    internal void Validate(string id, ConstitutionalRules charter)
    {
        if (Method != null && string.IsNullOrWhiteSpace(Method) ||
            Threshold is < 0 or > 100 || Upper is < 0 or > 5000 ||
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
