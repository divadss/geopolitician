using System.Collections.Frozen;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class CandidateVoting
{
    internal static (FrozenDictionary<string, int>, IReadOnlyList<RegionalBallot>) Count(PoliticalLife life,
        PoliticalParty[] parties, AssemblyState previous, CandidateDistricts plan, bool correct, DateOnly poll)
    {
        var single = life.System.Method == CandidateDistricts.SingleChoiceMethod;
        var preferences = new DistrictPreferences(parties, false, null, plan.Independent,
            singleChoice: single, nominationsPerSeat: plan.NominationsPerSeat ?? 1);
        var pools = new Dictionary<string, JointDistrict>(plan.Magnitudes.Count, StringComparer.Ordinal);
        foreach (var id in plan.Magnitudes.Keys) pools.Add(id, new(id));
        var national = correct && !single ? new Dictionary<string, double>(parties.Length, StringComparer.Ordinal) : null;
        var ballots = new List<RegionalBallot>(life.Regions.Length);
        var seats = new Dictionary<string, int>(parties.Length, StringComparer.Ordinal);
        var prior = plan.Independent != null && previous.Ballots is { Count: > 0 } rolls
            ? rolls.ToDictionary(b => b.RegionId, StringComparer.Ordinal) : null;
        foreach (var region in life.Regions)
        {
            var id = region.Id;
            var pool = pools[plan.Within?.GetValueOrDefault(id) ?? id];
            var weights = PoliticalBallots.Weights(life, region);
            var cast = (long)Math.Round(region.Eligible * region.Turnout / 100);
            if (plan.Independent is { } local)
            {
                // A local candidacy is not a permanent entitlement. Blend
                // the previous local return with the starting vote share.
                var baseShare = plan.IndependentPercent / 100;
                var lean = Math.Clamp(RandomEventCalendar.Sample(0, new(2000, 1, 1), id, local), .02, .98);
                var odds = baseShare / (1 - baseShare) * Math.Pow(lean / (1 - lean), .46);
                if (prior?.GetValueOrDefault(id) is { Turnout: > 0 } vote && vote.Votes.TryGetValue(local, out var n))
                    odds = .55 * odds + .45 * n / Math.Max(1L, vote.Turnout - n);
                odds *= Math.Clamp(1 + .006 * (50 - life.Trust), .7, 1.3);
                weights[local] = weights.Values.Sum() * odds;
            }
            var votes = RegionalVoting.Apportion(weights, cast);
            pool.Include(region.Eligible, cast, votes);
            if (national != null)
                foreach (var (party, n) in votes) national[party] = national.GetValueOrDefault(party) + n;
            ballots.Add(new(id, region.Eligible, cast, votes, id == pool.Main ? pool.Seats : null)
            {
                DistrictRegion = id == pool.Main ? null : pool.Main,
                DistrictSizes = plan.Magnitudes[pool.Main],
                Tier = single ? SeatTier.SingleChoice : SeatTier.Transferable
            });
        }
        foreach (var (id, pool) in pools)
        {
            var sizes = plan.Magnitudes[id];
            var turnout = 100d * pool.Turnout / Math.Max(1L, pool.Eligible);
            preferences.Count(pool.Votes, sizes.Sum(), id, poll, turnout, pool.Turnout, sizes[0],
                sizes: sizes, tally: pool.Seats);
            foreach (var (party, n) in pool.Seats)
                seats[party] = seats.GetValueOrDefault(party) + n;
        }
        if (national != null) PoliticalBallots.CorrectMajority(national, seats);
        return (seats.ToFrozenDictionary(StringComparer.Ordinal), ballots);
    }
}
