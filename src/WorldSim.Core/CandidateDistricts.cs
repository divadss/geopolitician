using System.Collections.Immutable;

namespace WorldSim.Core;

// Several map regions may vote together. A large region can also contain
// several constituencies with separate candidate counts.
public sealed record CandidateDistricts(IReadOnlyDictionary<string, int[]> Magnitudes,
    IReadOnlyDictionary<string, string>? Within = null, string? Independent = null, double IndependentPercent = 0)
{
    public const string SingleChoiceMethod = "Single non-transferable vote";

    // Previous nominations per seat measure the degree of vote splitting
    // inside a group of candidates with no transfer or list allocation.
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public double? NominationsPerSeat { get; init; }

    internal bool Valid(HashSet<string> territories, AssemblyDefinition assembly, bool singleChoice = false)
    {
        if (NominationsPerSeat is { } ratio && (!singleChoice || !double.IsFinite(ratio) || ratio is < 1 or > 100) ||
            Magnitudes is not { Count: > 0 } || Magnitudes.Count + (Within?.Count ?? 0) != territories.Count ||
            !double.IsFinite(IndependentPercent) || IndependentPercent is < 0 or >= 100 ||
            (Independent == null) != (IndependentPercent == 0) ||
            Independent != null && (assembly.Parties.GetValueOrDefault(Independent)?.Unaffiliated != true ||
                AssemblyState.Vacant(Independent))) return false;
        long total = 0;
        foreach (var (main, sizes) in Magnitudes)
        {
            if (!territories.Contains(main) || sizes is not { Length: > 0 }) return false;
            foreach (var n in sizes)
            {
                if (n is < 2 or > 20) return false;
                total += n;
            }
        }
        if (Within != null)
            foreach (var (part, main) in Within)
                if (!territories.Contains(part) || Magnitudes.ContainsKey(part) || !Magnitudes.ContainsKey(main))
                    return false;
        return total == assembly.Opening.Size;
    }

    internal bool Applies(PoliticalSystem system, ImmutableArray<Constituency> regions, int size)
    {
        if (system.Method is not ("Transferable vote" or SingleChoiceMethod) ||
            system.Act is { Method: not null } or { Districts: not null } ||
            regions.Length != Magnitudes.Count + (Within?.Count ?? 0)) return false;
        foreach (var region in regions)
        {
            if (Magnitudes.TryGetValue(region.Id, out var sizes))
                foreach (var n in sizes) size -= n;
            else if (Within?.ContainsKey(region.Id) != true) return false;
        }
        return size == 0;
    }
}
