using System.Collections.Frozen;
using System.Globalization;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class AdjustmentSeats
{
    // Crossing the district threshold grants access in this district only.
    // It does not turn a regional organization into a national list.
    internal static Dictionary<string, int> FixedSeats(IReadOnlyDictionary<string, long> votes,
        Dictionary<string, double> national, double threshold, double divisor, int seats)
    {
        if (seats <= 0) return new(StringComparer.Ordinal);
        var cutoff = threshold * votes.Values.Sum();
        var local = new Dictionary<string, double>(votes.Count, StringComparer.Ordinal);
        foreach (var (id, count) in votes)
            if (count > 0 && (national.ContainsKey(id) || 100d * count >= cutoff)) local.Add(id, count);
        var allocated = PoliticalBallots.Divide(local, seats, 0, sainte: true, firstDivisor: divisor);
        MixedMemberVoting.Fill(allocated, seats);
        return allocated;
    }

    private static string District(string region, int index) =>
        index == 0 ? region : region + "/" + index.ToString(CultureInfo.InvariantCulture);

    internal static (FrozenDictionary<string, int>, IReadOnlyList<RegionalBallot>) Count(PoliticalLife life,
        AdjustmentDistricts plan)
    {
        var national = new Dictionary<string, double>(StringComparer.Ordinal);
        var districts = new Dictionary<string, double>(StringComparer.Ordinal);
        var results = new List<RegionalBallot>(life.Regions.Length);
        foreach (var r in life.Regions)
        {
            var turnout = (long)Math.Round(r.Eligible * r.Turnout / 100);
            var votes = RegionalVoting.Apportion(PoliticalBallots.Weights(life, r), turnout);
            foreach (var (id, count) in votes) national[id] = national.GetValueOrDefault(id) + count;
            if (plan.Subdivisions.TryGetValue(r.Id, out var parts))
            {
                var total = parts.Sum(p => (double)p);
                for (var i = 0; i < parts.Length; i++)
                    districts[District(r.Id, i)] = r.Eligible * (parts[i] / total);
            }
            else districts[r.Id] = r.Eligible;
            results.Add(new(r.Id, r.Eligible, turnout, votes) { Tier = SeatTier.Adjustment });
        }
        var magnitudes = RegionalVoting.Apportion(districts, plan.Fixed);
        var cutoff = life.System.Threshold * national.Values.Sum();
        foreach (var (id, count) in national)
            if (count * 100 < cutoff || count <= 0) national.Remove(id);
        var seats = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var j = 0; j < results.Count; j++)
        {
            var r = results[j];
            var parts = plan.Subdivisions.GetValueOrDefault(r.RegionId)?.Length ?? 1;
            var local = new Dictionary<string, int>(StringComparer.Ordinal);
            for (var i = 0; i < parts; i++)
            {
                var count = (int)magnitudes.GetValueOrDefault(District(r.RegionId, i));
                // No subregional preference data. Count each subdivision
                // separately with the observed regional proportions.
                foreach (var (id, n) in FixedSeats(r.Votes, national,
                    plan.LocalThreshold, plan.FirstDivisor, count))
                    local[id] = local.GetValueOrDefault(id) + n;
            }
            foreach (var (id, n) in local) seats[id] = seats.GetValueOrDefault(id) + n;
            results[j] = r with { Seats = local };
        }
        // Every directly awarded place survives. Non-qualifying parties
        // can keep seats, but only eligible lists receive adjustment seats.
        PoliticalBallots.Divide(national, plan.Total - plan.Fixed, 0, sainte: true, initial: seats,
            firstDivisor: plan.FirstDivisor);
        MixedMemberVoting.Fill(seats, plan.Total);
        return (seats.ToFrozenDictionary(StringComparer.Ordinal), results);
    }
}
