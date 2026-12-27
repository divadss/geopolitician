using System.Text.Json.Serialization;

namespace WorldSim.Core;

// A repeat can concern a few district seats, the national list, or both.
// Its clock is separate from dissolution, investiture and a general poll.
public sealed record RepeatBallotLaw(int Months, int? Again = null, int ProtectedMonths = 0,
    double DirectQuorum = 0, double ListQuorum = 0, bool StrictListQuorum = false,
    IReadOnlyDictionary<string, int>? Opening = null, int ClosedThrough = 0,
    int NoticeMonths = 0, bool AllowAtBoundary = false)
{
    internal bool Valid(AssemblyDefinition assembly, NationalTier plan) =>
        Months is >= 1 and <= 12 && Again is null or (>= 1 and <= 12) && ProtectedMonths is >= 0 and <= 24 &&
        ClosedThrough is >= 0 and <= 12 && NoticeMonths >= 0 && NoticeMonths < Math.Min(Months, Again ?? Months) &&
        (!AllowAtBoundary || ProtectedMonths > 0) && DirectQuorum is >= 0 and <= 100 &&
        ListQuorum is >= 0 and <= 100 && (!StrictListQuorum || ListQuorum > 0) &&
        (ListQuorum == 0 || !plan.SingleVote && plan.Pools == null && plan.SeatLimit == null &&
            plan.SeatPremium == null && plan.DistrictExemption == null) &&
        (Opening == null || Opening is { Count: > 0 } && Opening.Values.All(n => n > 0) &&
            Opening.Values.Sum(n => (long)n) <= plan.Districts &&
            Opening.Values.Sum(n => (long)n) <= (assembly.Caucuses?.Seats ?? assembly.Opening.Seats)
                .Where(pair => AssemblyState.Vacant(pair.Key)).Sum(pair => (long)pair.Value));

    internal bool ValidList(long votes, long electorate) =>
        votes > 0 && (StrictListQuorum ? 100d * votes > electorate * ListQuorum : 100d * votes >= electorate * ListQuorum);
}

public sealed record SupplementaryPoll(DateOnly Due, IReadOnlyDictionary<string, int> Districts,
    int ListSeats)
{
    [JsonIgnore] public int Seats => ListSeats + Districts.Values.Sum();
}

// Keep the original poll intact for the calculation of vote swings. This
// is the incremental result, not a second copy of the entire legislature.
public sealed record SupplementaryResult(DateOnly On, IReadOnlyDictionary<string, int> Gains, int Unfilled);
