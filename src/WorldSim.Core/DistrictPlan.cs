using System.Collections.Immutable;

namespace WorldSim.Core;

// The map is a starting fact. It only applies while the franchise,
// apportionment law and the participating territories remain compatible.
public sealed record DistrictPlan(IReadOnlyDictionary<string, int>? OpenLists = null,
    ParallelDistricts? Parallel = null, CompensationDistricts? Compensation = null,
    bool JointNominations = false, FederalApportionment? Federal = null, ProvincialDistricts? ClosedLists = null,
    MixedDistricts? Mixed = null, AdjustmentDistricts? Adjustment = null)
{
    public NonresidentDistricts? Nonresident { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public NationalTier? National { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public CandidateDistricts? Transferable { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public CandidateDistricts? SingleChoice { get; init; }

    internal CandidateDistricts? Candidates(string method) => method switch
    {
        "Transferable vote" => Transferable,
        CandidateDistricts.SingleChoiceMethod => SingleChoice,
        _ => null
    };

    public void Validate(CountryDefinition country)
    {
        if ((OpenLists != null ? 1 : 0) + (ClosedLists != null ? 1 : 0) + (Parallel != null ? 1 : 0) +
            (Compensation != null ? 1 : 0) + (JointNominations ? 1 : 0) + (Federal != null ? 1 : 0) +
            (Mixed != null ? 1 : 0) + (Adjustment != null ? 1 : 0) + (Nonresident != null ? 1 : 0) +
            (National != null ? 1 : 0) + (Transferable != null ? 1 : 0) + (SingleChoice != null ? 1 : 0) != 1)
            throw Invalid();
        Federal?.Validate(country);
        var known = country.Assembly!.Parties;
        var ids = country.Regions.Select(r => r.Id).ToHashSet(StringComparer.Ordinal);
        bool Party(string id) => !string.IsNullOrWhiteSpace(id) && known.GetValueOrDefault(id)?.Unaffiliated == false;
        static bool Unit(double x) => x is >= 0 and <= 1;
        InvalidDataException Invalid() => new($"Invalid constituency map for {country.Id}.");
        if (Nonresident?.Valid(ids, country.Assembly) == false || National?.Valid(country.Assembly) == false ||
            National?.Covers(ids) == false || Transferable?.Valid(ids, country.Assembly) == false ||
            SingleChoice?.Valid(ids, country.Assembly, singleChoice: true) == false ||
            Mixed?.Valid(ids, country.Assembly.Opening.Size) == false ||
            Adjustment?.Valid(ids, country.Assembly.Opening.Size) == false)
            throw Invalid();
        if (OpenLists is { } lists && (!ids.SetEquals(lists.Keys) ||
            lists.Values.Any(n => n is < 1 or > 10000) || lists.Values.Sum(n => (long)n) != country.Assembly.Opening.Size))
            throw Invalid();
        if (ClosedLists is { } province && (province.Opening is not { Count: > 0 } initial ||
            province.Minimum is < 0 or > 10000 || !ids.SetEquals(initial.Keys) ||
            initial.Values.Any(n => n is < 1 or > 10000) || initial.Values.Sum(n => (long)n) != country.Assembly.Opening.Size ||
            province.Fixed == null || province.Fixed.Length >= initial.Count ||
            province.Fixed.Any(id => !ids.Contains(id)) ||
            province.Fixed.Distinct(StringComparer.Ordinal).Count() != province.Fixed.Length ||
            initial.Any(item => item.Value < province.Minimum && !province.Fixed.Contains(item.Key))))
            throw Invalid();
        if (Parallel is { } two)
        {
            if (two.Districts is < 1 or > 10000 || two.Magnitudes is not { Length: > 0 } ||
                two.Magnitudes.Any(x => x is < 1 or > 10000) || two.Magnitudes.Sum(n => (long)n) + two.Districts > 10000 ||
                two.Blocks == null || !ids.SetEquals(two.Blocks.Keys) ||
                !two.Blocks.Values.ToHashSet().SetEquals(Enumerable.Range(0, two.Magnitudes.Length)) ||
                !Unit(two.ApportionmentPower) || two.ApportionmentPower == 0 || !Unit(two.RuralBonus) ||
                two.RuralParty != null && !Party(two.RuralParty) || two.RuralBonus > 0 &&
                    (two.RuralParty == null || two.VotersPerRegion < 1) ||
                two.Pact is { } pair && (!Party(pair.Main) || !Party(pair.Partner) || pair.Main == pair.Partner ||
                    !Unit(pair.ToMain) || !Unit(pair.ToPartner) || pair.PartnerAreas == null ||
                    pair.PartnerAreas.Any(id => !ids.Contains(id)) ||
                    pair.PartnerAreas.Distinct(StringComparer.Ordinal).Count() != pair.PartnerAreas.Length))
                throw Invalid();
        }
        if (Compensation is { } top)
        {
            if (top.Districts is < 1 or > 10000 || top.Districts >= top.Total || top.Total > 10000 ||
                top.Areas is not { Count: > 0 } areas || top.Separate == null ||
                top.FirstDivisor is < 1 or > 2 || !double.IsFinite(top.FirstDivisor) ||
                areas.Values.Any(i => i < 0 || i >= areas.Count) ||
                !areas.Values.ToHashSet().SetEquals(Enumerable.Range(0, areas.Values.Max() + 1)) ||
                top.RequiredAreas < 1 || top.RequiredAreas > areas.Values.Max() + 1 ||
                top.Separate.Any(p => areas.ContainsKey(p.Key) || p.Value is < 1 or > 10000) ||
                !ids.SetEquals(areas.Keys.Concat(top.Separate.Keys)) ||
                (long)top.Total + top.Separate.Values.Sum(n => (long)n) != country.Assembly.Opening.Size)
                throw Invalid();
        }
    }
}

public sealed record ProvincialDistricts(IReadOnlyDictionary<string, int> Opening, int Minimum, string[] Fixed)
{
    public bool Applies(PoliticalSystem system, ImmutableArray<Constituency> regions, int size) =>
        system is { Method: "D’Hondt", Preferential: false } &&
        system.Act is not ({ Allocation: not null } or { Method: not null } or { Districts: not null } or { ReservedParty: not null }) &&
        Opening.Values.Sum() == size && (regions.IsDefault ||
            Opening.Count == regions.Length && regions.All(r => Opening.ContainsKey(r.Id)));
}


public sealed record DistrictPact(string Main, string Partner, string[] PartnerAreas, double ToMain, double ToPartner);
public sealed record ParallelDistricts(int Districts, int[] Magnitudes, IReadOnlyDictionary<string, int> Blocks,
    double ApportionmentPower = 1, string? RuralParty = null, double RuralBonus = 0, int VotersPerRegion = 0,
    DistrictPact? Pact = null);
public sealed record CompensationDistricts(int Total, int Districts, IReadOnlyDictionary<string, int> Areas,
    IReadOnlyDictionary<string, int> Separate, int RequiredAreas, double FirstDivisor = 1);
