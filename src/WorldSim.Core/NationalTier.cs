namespace WorldSim.Core;

// A national list and local contests have distinct electorates for seat
// allocation. Independents stand locally and never join the party quota.
public sealed record NationalTier(int Districts, int ListSeats, string? Independent = null,
    DistrictRunoff? Runoff = null, double? JointThreshold = null, double? Coverage = null,
    double? FallbackThreshold = null, int MinimumLists = 0, bool SingleVote = false,
    int? DistrictExemption = null, double? EntrySeat = null, int? SeatLimit = null,
    double? SeatPremium = null, bool RoundQuotaUp = false,
    IReadOnlyDictionary<string, TerritorialPool>? Pools = null, int MinimumDistricts = 0,
    IReadOnlyDictionary<string, string>? Within = null, RepeatBallotLaw? Repeat = null)
{
    internal bool Valid(AssemblyDefinition assembly) =>
        Districts is > 0 and <= 10000 && ListSeats is > 0 and <= 10000 &&
        Districts + ListSeats == assembly.Opening.Size &&
        (Independent == null || !AssemblyState.Vacant(Independent) &&
            assembly.Parties.GetValueOrDefault(Independent)?.Unaffiliated == true &&
            assembly.Opening.Seats.GetValueOrDefault(Independent) <= Districts) &&
        (Runoff == null || Runoff.Valid && !SingleVote) &&
        JointThreshold is null or (> 0 and <= 100) &&
        Coverage is null or (> 0 and <= 100) &&
        (FallbackThreshold == null || Coverage != null && FallbackThreshold is >= 0 and <= 100) &&
        MinimumLists >= 0 && MinimumLists <= ListSeats &&
        (DistrictExemption == null || DistrictExemption > 0 && DistrictExemption <= Districts) &&
        EntrySeat is null or (> 0 and <= 100) &&
        (SeatLimit == null || SeatLimit >= Districts && SeatLimit <= Districts + ListSeats) &&
        SeatPremium is null or (>= 0 and <= 100) &&
        (Repeat == null || Repeat.Valid(assembly, this)) &&
        MinimumDistricts >= 0 && MinimumDistricts <= Districts &&
        (Pools == null || Within == null && MinimumDistricts == 0 && !SingleVote && Runoff != null && Coverage == null && MinimumLists == 0 &&
            DistrictExemption == null && EntrySeat == null && SeatLimit == null && SeatPremium == null && !RoundQuotaUp);

    internal bool Covers(HashSet<string> territories)
    {
        if (Repeat?.Opening is { } areas && areas.Keys.Any(id => !territories.Contains(id) ||
            Within?.ContainsKey(id) == true)) return false;
        if (Pools == null)
        {
            if (Within != null)
                foreach (var (part, main) in Within)
                    if (!territories.Contains(part) || !territories.Contains(main) || Within.ContainsKey(main))
                        return false;
            return (long)MinimumDistricts * (territories.Count - (Within?.Count ?? 0)) <= Districts;
        }
        var remaining = new HashSet<string>(territories, StringComparer.Ordinal);
        long districts = 0, seats = 0;
        foreach (var (main, pool) in Pools)
        {
            if (pool is not { Districts: > 0, RegionalSeats: > 0 } || !remaining.Remove(main) ||
                pool.Also != null && pool.Also.Any(r => !remaining.Remove(r))) return false;
            districts += pool.Districts;
            seats += pool.RegionalSeats;
        }
        return remaining.Count == 0 && districts == Districts && seats > 0 && seats < ListSeats;
    }

    public bool Applies(PoliticalSystem system, int size) =>
        system is { Method: "Parallel", Act.Allocation: null } &&
        system.Act.Districts == Districts && size == Districts + ListSeats;
}

// A city and its surrounding county can share a single party list.
public sealed record TerritorialPool(int Districts, int RegionalSeats, string[]? Also = null);
