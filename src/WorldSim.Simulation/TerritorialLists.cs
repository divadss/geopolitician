using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

// A regional party total on the candidate ballot includes votes from several
// contests. Use the share cast for unsuccessful candidates, normalizing the
// estimated district returns back to that party's actual regional vote.
internal sealed class CandidateRemainders(PoliticalParty[] parties)
{
    private readonly double[] total = new double[parties.Length];
    private readonly double[] lost = new double[parties.Length];
    internal Dictionary<string, double> Lost { get; } = new(parties.Length, StringComparer.Ordinal);

    internal void Record(double[] votes, int winner)
    {
        var sum = votes.Sum();
        if (sum <= 0) return;
        for (var i = 0; i < parties.Length; i++)
        {
            var share = votes[i] / sum;
            total[i] += share;
            if (i != winner) lost[i] += share;
        }
    }

    internal void Close(IReadOnlyDictionary<string, long> votes)
    {
        for (var i = 0; i < parties.Length; i++)
        {
            if (lost[i] > 0)
            {
                var id = parties[i].Id;
                Lost[id] = Lost.GetValueOrDefault(id) + votes.GetValueOrDefault(id) * (lost[i] / total[i]);
            }
        }
        Array.Clear(total);
        Array.Clear(lost);
    }
}

// Territorial seats are awarded before national compensation. Each regional
// ballot contributes once to the enclosing list, even for standalone cities.
internal sealed class TerritorialLists
{
    private readonly NationalTier plan;
    internal Dictionary<string, long> Districts { get; } = new(StringComparer.Ordinal);

    private TerritorialLists(NationalTier plan) => this.plan = plan;

    internal static TerritorialLists? Create(NationalTier plan, ImmutableArray<Constituency> regions)
    {
        if (plan.Pools == null) return null;
        var electorate = regions.ToDictionary(r => r.Id, r => (double)Math.Max(1L, r.Eligible));
        if (!plan.Covers(electorate.Keys.ToHashSet(StringComparer.Ordinal))) return null;
        var result = new TerritorialLists(plan);
        foreach (var (main, pool) in plan.Pools)
        {
            if (pool.Also is not { Length: > 0 } cities)
            {
                result.Districts.Add(main, pool.Districts);
                continue;
            }
            var weights = new Dictionary<string, double>(StringComparer.Ordinal) { [main] = electorate[main] };
            foreach (var city in cities) weights.Add(city, electorate[city]);
            foreach (var (id, n) in DistrictShares.Allocate(weights, pool.Districts, 1))
                result.Districts.Add(id, n);
        }
        return result;
    }

    internal Dictionary<string, int> Allocate(List<RegionalBallot> ballots, Dictionary<string, double> votes,
        long voters, double threshold, IReadOnlyDictionary<string, string>? partners,
        IReadOnlyDictionary<string, double> unsuccessful)
    {
        // A linked list must meet the joint threshold. Its members still
        // have to pass the individual threshold to share the seats.
        var admitted = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (id, n) in votes)
            if (n * 100 > voters * threshold) admitted.Add(id, id);
        Dictionary<string, string>? split = null;
        if (partners != null)
            foreach (var (first, second) in partners)
            {
                if ((votes.GetValueOrDefault(first) + votes.GetValueOrDefault(second)) * 100 <
                    voters * plan.JointThreshold)
                {
                    admitted.Remove(first);
                    admitted.Remove(second);
                }
                else if (admitted.ContainsKey(first) && admitted.ContainsKey(second))
                {
                    admitted[second] = first;
                    (split ??= new(StringComparer.Ordinal)).Add(first, second);
                }
            }

        var byRegion = ballots.ToDictionary(b => b.RegionId, StringComparer.Ordinal);
        var local = new Dictionary<string, long>(admitted.Count, StringComparer.Ordinal);
        var credits = new Dictionary<string, double>(admitted.Count, StringComparer.Ordinal);
        var seats = new Dictionary<string, int>(admitted.Count, StringComparer.Ordinal);
        foreach (var (id, list) in admitted)
            credits[list] = credits.GetValueOrDefault(list) + unsuccessful.GetValueOrDefault(id);
        var remaining = plan.ListSeats;
        foreach (var (main, pool) in plan.Pools!)
        {
            local.Clear();
            long eligible = 0, cast = 0;
            void Include(RegionalBallot b)
            {
                eligible += b.Eligible;
                cast += b.Turnout;
                foreach (var (id, n) in b.ListVotes!)
                    if (admitted.TryGetValue(id, out var list)) local[list] = local.GetValueOrDefault(list) + n;
            }
            Include(byRegion[main]);
            if (pool.Also != null)
                foreach (var city in pool.Also) Include(byRegion[city]);

            // After a second invalid poll all list votes and unfilled
            // mandates enter the national tally.
            var places = 100d * cast > plan.Runoff!.MinimumFinalTurnout * eligible ? pool.RegionalSeats : 0;
            remaining -= Regional(local, cast, places, seats, credits);
        }

        // Debits in one district may cancel a credit earned in another.
        // They cannot produce a negative dividend in the national count.
        foreach (var (id, n) in credits)
            if (n < 0) credits[id] = 0;
        var awards = PoliticalBallots.Divide(credits, remaining, 0);
        foreach (var (id, n) in awards) seats[id] = seats.GetValueOrDefault(id) + n;
        var vacant = remaining - awards.Values.Sum();
        if (vacant > 0) seats["vacant"] = vacant;
        NationalTickets.Split(seats, votes, split);
        return seats;
    }

    internal static int Regional(Dictionary<string, long> votes, long cast, int places,
        Dictionary<string, int> seats, Dictionary<string, double> credits)
    {
        if (cast <= 0 || votes.Count == 0) return 0;
        if (places <= 0)
        {
            foreach (var (id, n) in votes) credits[id] = credits.GetValueOrDefault(id) + n;
            return 0;
        }

        // In units of 1/(places + 1) votes this quota is exactly 'cast'.
        // Compare remainders without floating point error at two thirds.
        var scale = places + 1L;
        var order = new (string Id, long Votes, long Remainder, int Whole)[votes.Count];
        var index = 0;
        var assigned = 0;
        foreach (var (id, n) in votes)
        {
            var scaled = n * scale;
            var whole = (int)(scaled / cast);
            assigned += whole;
            order[index++] = (id, n, scaled % cast, whole);
        }
        Array.Sort(order, static (a, b) =>
        {
            var result = b.Remainder.CompareTo(a.Remainder);
            if (result == 0) result = b.Votes.CompareTo(a.Votes);
            return result == 0 ? string.CompareOrdinal(a.Id, b.Id) : result;
        });
        // Exact multiples can give one more whole quota than seats.
        var used = 0;
        foreach (var (id, n, remainder, whole) in order)
        {
            var award = Math.Min(whole, places - used);
            if (assigned < places && 3 * remainder > 2 * cast)
            {
                award++;
                assigned++;
            }
            if (award > 0) seats[id] = seats.GetValueOrDefault(id) + award;
            credits[id] = credits.GetValueOrDefault(id) + (n * scale - award * cast) / (double)scale;
            used += award;
        }
        return used;
    }
}
