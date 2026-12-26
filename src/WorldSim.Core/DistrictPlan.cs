namespace WorldSim.Core;

// The map is a starting fact. It only applies while the franchise,
// apportionment law and the participating territories remain compatible.
public sealed record DistrictPlan(IReadOnlyDictionary<string, int>? OpenLists = null,
    ParallelDistricts? Parallel = null, CompensationDistricts? Compensation = null,
    bool JointNominations = false, FederalApportionment? Federal = null)
{
    public void Validate(CountryDefinition country)
    {
        if ((OpenLists != null ? 1 : 0) + (Parallel != null ? 1 : 0) +
            (Compensation != null ? 1 : 0) + (JointNominations ? 1 : 0) + (Federal != null ? 1 : 0) != 1)
            throw Invalid();
        Federal?.Validate(country);
        var known = country.Assembly!.Parties;
        var ids = country.Regions.Select(r => r.Id).ToHashSet(StringComparer.Ordinal);
        bool Party(string id) => !string.IsNullOrWhiteSpace(id) && known.GetValueOrDefault(id)?.Unaffiliated == false;
        static bool Unit(double x) => x is >= 0 and <= 1;
        InvalidDataException Invalid() => new($"Invalid constituency map for {country.Id}.");
        if (OpenLists is { } lists && (!ids.SetEquals(lists.Keys) ||
            lists.Values.Any(n => n is < 1 or > 10000) || lists.Values.Sum(n => (long)n) != country.Assembly.Opening.Size))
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

public sealed record DistrictPact(string Main, string Partner, string[] PartnerAreas, double ToMain, double ToPartner);
public sealed record ParallelDistricts(int Districts, int[] Magnitudes, IReadOnlyDictionary<string, int> Blocks,
    double ApportionmentPower = 1, string? RuralParty = null, double RuralBonus = 0, int VotersPerRegion = 0,
    DistrictPact? Pact = null);
public sealed record CompensationDistricts(int Total, int Districts, IReadOnlyDictionary<string, int> Areas,
    IReadOnlyDictionary<string, int> Separate, int RequiredAreas, double FirstDivisor = 1);
