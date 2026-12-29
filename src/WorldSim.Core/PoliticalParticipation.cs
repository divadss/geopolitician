using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace WorldSim.Core;

// A guaranteed constituency is a legal entitlement, independent of the
// electoral strength of the parties that currently represent it.
public sealed record GuaranteedGroup(string Id, ImmutableArray<string> Lists);

[JsonConverter(typeof(JsonStringEnumConverter<ChiefsRole>))]
public enum ChiefsRole { None, Advisory, Referral }

public sealed record PowerSharingRules(int Members = 0, int TermMonths = 48, int RotationMonths = 0,
    DateOnly? Since = null, ImmutableArray<GuaranteedGroup>? Groups = null,
    bool VitalInterest = false, bool BalancedCabinet = false, bool Direct = false,
    int CabinetThreshold = 0, ChiefsRole Chiefs = ChiefsRole.None,
    ImmutableArray<GuaranteedGroup>? Alliances = null)
{
    internal void Validate(string id, HeadSelection head)
    {
        if (Members is < 0 or 1 or > 21 || Members > 0 && head != HeadSelection.Collective ||
            TermMonths is < 3 or > 120 || RotationMonths < 0 || RotationMonths > TermMonths ||
            RotationMonths > 0 && Members == 0 || CabinetThreshold is < 0 or > 50 ||
            Alliances is { } alliances && (alliances.Any(a => string.IsNullOrEmpty(a.Id) || a.Lists.IsDefaultOrEmpty ||
                a.Lists.Any(string.IsNullOrEmpty)) || alliances.SelectMany(x => x.Lists).Distinct().Count() != alliances.Sum(x => x.Lists.Length)) ||
            !Enum.IsDefined(Chiefs) || (BalancedCabinet || VitalInterest) && Groups is not { Length: >= 2 } ||
            Groups is { } groups && (groups.Length is < 2 or > 12 || Members > 0 && groups.Length != Members ||
                groups.Select(x => x.Id).Distinct().Count() != groups.Length ||
                groups.Any(x => string.IsNullOrWhiteSpace(x.Id) || x.Lists.IsDefault || x.Lists.Any(string.IsNullOrWhiteSpace)) ||
                groups.SelectMany(x => x.Lists).Distinct().Count() != groups.Sum(x => x.Lists.Length)))
            throw new InvalidDataException($"Invalid power sharing rules for {id}.");
    }
}

public sealed record CollectiveSeat(string? Party, string? Group);
public sealed record CollectivePresidency(DateOnly Elected, DateOnly Vote, DateOnly ChairSince,
    int Chair, ImmutableArray<CollectiveSeat> Delegates, double Consensus);

[JsonConverter(typeof(JsonStringEnumConverter<NeutralityRule>))]
public enum NeutralityRule { None, Parliament, Qualified, Referendum }

public sealed record CivicRules(int? Petition = null, int? Initiative = null, int PetitionDays = 100,
    int InitiativeMonths = 18, bool DoubleMajority = false, bool MandatoryCharter = false,
    bool RepealOnly = false, double Quorum = 0, ImmutableArray<string>? HalfWeights = null,
    ImmutableArray<string>? VotingRegions = null)
{
    internal void Validate(string id)
    {
        if (Petition is <= 0 || Initiative is <= 0 || PetitionDays is < 14 or > 730 ||
            InitiativeMonths is < 1 or > 60 || Quorum is < 0 or > 1 ||
            RepealOnly && (Petition == null || Initiative != null) ||
            VotingRegions is { } voters && (!DoubleMajority || voters.IsEmpty ||
                voters.Any(string.IsNullOrEmpty) || voters.Distinct().Count() != voters.Length) ||
            HalfWeights is { } half &&
                (!DoubleMajority || half.Any(string.IsNullOrEmpty) || half.Distinct().Count() != half.Length))
            throw new InvalidDataException($"Invalid popular vote rules for {id}.");
    }
}

public sealed record CandidateReview(DateOnly On, DateOnly Expires, ImmutableArray<string> Excluded)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? CommissionParty { get; init; }

    public bool Bars(string? list, DateOnly date) => On <= date && date < Expires &&
        list != null && !Excluded.IsDefaultOrEmpty && Excluded.Contains(list);
}
