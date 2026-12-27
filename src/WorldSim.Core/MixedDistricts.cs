using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace WorldSim.Core;

[JsonConverter(typeof(JsonStringEnumConverter<MixedDistribution>))]
public enum MixedDistribution { NationalDivisors, FederalRemainders, RegionalDivisors }

// The first vote elects local members. The second determines how many
// additional members each list receives. Only the regional divisor system
// absorbs every overhang within a fixed regional delegation.
public sealed record MixedDistricts(int Total, int Direct, int Exemption, MixedDistribution Distribution,
    IReadOnlyDictionary<string, int>? Districts = null, IReadOnlyDictionary<string, int>? Magnitudes = null,
    int? PreviousSize = null, bool StrictThreshold = false)
{
    internal bool Valid(HashSet<string> ids, int opening)
    {
        if (!Enum.IsDefined(Distribution) || Total is < 2 or > 10000 || Direct < 1 || Direct >= Total ||
            Exemption < 0 || Exemption > Direct || (PreviousSize ?? Total) < 1 ||
            (PreviousSize ?? Total) > opening || opening - (PreviousSize ?? Total) > Direct) return false;
        if (Districts != null && (!ids.SetEquals(Districts.Keys) ||
            Districts.Values.Any(n => n is < 1 or > 10000) || Districts.Values.Sum(n => (long)n) != Direct)) return false;
        if (Distribution == MixedDistribution.RegionalDivisors)
            return Districts != null && Magnitudes != null && ids.SetEquals(Magnitudes.Keys) &&
                Magnitudes.Values.Sum(n => (long)n) == Total &&
                Magnitudes.All(p => p.Value <= Total && p.Value >= Districts[p.Key]);
        return Magnitudes == null && (Distribution != MixedDistribution.FederalRemainders || Districts != null);
    }

    public bool Applies(PoliticalSystem system, ImmutableArray<Constituency> regions, int size) =>
        system.Method == "Mixed compensatory" && !regions.IsDefaultOrEmpty &&
        system.Act is not ({ Allocation: not null } or { Method: not null } or { Districts: not null } or { ReservedParty: not null }) &&
        (size == Total || size == PreviousSize && system.Act?.Seats == null) &&
        (Districts == null || Districts.Count == regions.Length && regions.All(r => Districts.ContainsKey(r.Id)));
}

// An electorate can be divided into several multimember districts inside
// one simulation region. Their relative sizes, not their absolute number
// of voters or mandates, survive demographic changes.
public sealed record AdjustmentDistricts(int Total, int Fixed, double LocalThreshold, double FirstDivisor,
    IReadOnlyDictionary<string, int[]> Subdivisions)
{
    internal bool Valid(HashSet<string> ids, int opening) => Total == opening && Total <= 10000 &&
        Fixed > 0 && Fixed < Total && LocalThreshold is > 0 and <= 100 && FirstDivisor is >= 1 and <= 2 &&
        Subdivisions != null && Subdivisions.All(p => ids.Contains(p.Key) &&
            p.Value is { Length: > 1 and <= 1000 } && p.Value.All(v => v > 0));

    public bool Applies(PoliticalSystem system, ImmutableArray<Constituency> regions, int size) =>
        system.Method == "Sainte-Laguë" && !regions.IsDefaultOrEmpty && Total == size &&
        system.Act is not ({ Allocation: not null } or { Method: not null } or { Districts: not null } or { ReservedParty: not null });
}
