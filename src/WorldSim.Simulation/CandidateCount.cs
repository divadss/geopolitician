using WorldSim.Core;

namespace WorldSim.Simulation;

// Anonymous candidates, reused across districts within a single poll.
// Neither the party manifestos nor the regional first preferences are mutated.
internal sealed class CandidateCount(double[]? affinity, PoliticalParty[] parties, string? unaffiliated,
    double nominationsPerSeat = 1)
{
    private readonly int partyCount = parties.Length + (unaffiliated == null ? 0 : 1);
    private readonly int independent = unaffiliated == null ? -1 : parties.Length;
    private readonly uint[] keys = Identifiers(parties, unaffiliated);

    private static uint[] Identifiers(PoliticalParty[] roster, string? local)
    {
        var ids = new uint[roster.Length + (local == null ? 0 : 1)];
        for (var i = 0; i < roster.Length; i++) ids[i] = RandomEventCalendar.Hash(roster[i].Id);
        if (local != null) ids[^1] = RandomEventCalendar.Hash(local);
        return ids;
    }

    private double[] local = [];
    private int[] owners = [];
    private double[] votes = [];
    private double[] appeal = [];

    // Preserve each party's first preferences when one region includes
    // multiple districts. Each integer ballot enters precisely one count.
    internal int Count(double[] first, int[] seats, int magnitude, string region, DateOnly poll, long ballots,
        int typical, int[]? sizes)
    {
        if (magnitude <= 0) return 0;
        var districts = sizes?.Length ?? Math.Clamp((int)Math.Round((double)magnitude / typical), 1, magnitude);
        var regionKey = RandomEventCalendar.Hash(region);
        double total = 0;
        foreach (var weight in first) total += weight;
        if (total <= 0 || ballots <= 0) return magnitude;
        int Places(int d) => sizes?[d] ?? magnitude / districts + (d < magnitude % districts ? 1 : 0);
        if (local.Length < districts * partyCount) local = new double[districts * partyCount];
        double cumulative = 0;
        long allocated = 0;
        for (var i = 0; i < partyCount; i++)
        {
            cumulative += first[i];
            var end = (long)Math.Round(ballots * (cumulative / total));
            var amount = end - allocated;
            allocated = end;
            if (districts == 1)
            {
                local[i] = amount;
                continue;
            }
            double sum = 0;
            for (var d = 0; d < districts; d++)
            {
                var lean = Math.Clamp(RandomEventCalendar.Roll(d, new(2000, 1, 1), regionKey, keys[i]), .012, .988);
                var variation = RandomEventCalendar.Roll(d, poll, regionKey, keys[i]);
                sum += Places(d) * Math.Pow(lean / (1 - lean), i == independent ? .55 : .22) * (.8 + .4 * variation);
                local[d * partyCount + i] = sum;
            }
            long used = 0;
            for (var d = 0; d < districts; d++)
            {
                var at = d * partyCount + i;
                var to = (long)Math.Round(amount * (local[at] / sum));
                local[at] = to - used;
                used = to;
            }
        }

        var vacant = 0;
        for (var d = 0; d < districts; d++)
            vacant += District(local.AsSpan(d * partyCount, partyCount), seats, Places(d), regionKey, poll, d);
        return vacant;
    }

    private int District(ReadOnlySpan<double> first, int[] seats, int places, uint regionKey, DateOnly poll, int number)
    {
        long ballots = 0;
        foreach (var n in first) ballots += (long)n;
        if (ballots == 0) return places;
        // A transferable slate fields enough candidates to contest its share.
        // Without transfers, a crowded field can split the group's votes.
        var field = affinity == null ? (int)Math.Round(places * nominationsPerSeat) : places;
        if (owners.Length < partyCount + field)
        {
            owners = new int[partyCount + field];
            votes = new double[owners.Length];
            appeal = new double[owners.Length];
        }
        var count = 0;
        for (var i = 0; i < first.Length; i++)
        {
            if (first[i] <= 0) continue;
            var expected = field * first[i] / ballots;
            var nominees = Math.Clamp((int)(affinity == null ? Math.Round(expected) : Math.Ceiling(expected)),
                1, (int)Math.Min(field, first[i]));
            var begin = count;
            double sum = 0;
            for (var j = 0; j < nominees; j++)
            {
                owners[count] = i;
                var personal = RandomEventCalendar.Roll(number, poll, regionKey, keys[i] ^ (uint)(j + 1031));
                sum += appeal[count++] = .48 + personal;
            }
            if (affinity == null)
            {
                SplitVotes(appeal.AsSpan(begin, nominees), votes.AsSpan(begin, nominees), (long)first[i], sum);
                continue;
            }
            for (var j = begin; j < count; j++)
            {
                appeal[j] /= sum;
                votes[j] = first[i] * appeal[j];
            }
        }

        if (affinity == null)
            return FillByVote(owners.AsSpan(0, count), votes.AsSpan(0, count), seats, places);

        var quota = ballots / (places + 1) + 1;
        var remaining = count;
        while (places > 0 && remaining > 0)
        {
            var leader = -1;
            var last = -1;
            for (var j = 0; j < count; j++)
            {
                if (votes[j] <= 0) continue;
                if (leader < 0 || votes[j] > votes[leader]) leader = j;
                if (last < 0 || votes[j] <= votes[last]) last = j;
            }
            if (leader < 0) break;
            var elected = votes[leader] >= quota || remaining <= places;
            var leaving = elected ? leader : last;
            if (elected)
            {
                seats[owners[leaving]]++;
                places--;
            }
            var available = votes[leaving] - (elected ? quota : 0);
            votes[leaving] = 0;
            remaining--;
            if (places > 0 && available > 0) Transfer(owners[leaving], available, count, affinity);
        }
        return places;
    }

    // Give each nominee a first vote, then allocate the remaining whole
    // ballots in proportion to candidate appeal, preserving the group total.
    internal static void SplitVotes(ReadOnlySpan<double> weights, Span<double> votes, long ballots, double total)
    {
        long left = ballots - weights.Length, used = 0;
        double cumulative = 0;
        for (var i = 0; i < weights.Length; i++)
        {
            cumulative += weights[i];
            var end = (long)Math.Round(left * (cumulative / total));
            votes[i] = 1 + end - used;
            used = end;
        }
    }

    // One vote per voter. Take the highest vote getters in this district.
    // Surplus votes cannot qualify another nominee, even from the same slate.
    internal static int FillByVote(ReadOnlySpan<int> owners, Span<double> votes, Span<int> seats, int places)
    {
        while (places > 0)
        {
            var leader = -1;
            for (var i = 0; i < votes.Length; i++)
                if (votes[i] > 0 && (leader < 0 || votes[i] > votes[leader])) leader = i;
            if (leader < 0) break;
            seats[owners[leader]]++;
            votes[leader] = 0;
            places--;
        }
        return places;
    }

    private void Transfer(int from, double available, int count, double[] preferences)
    {
        // Preferences can end. A running mate is favoured without
        // automatically inheriting all of a successful candidate's surplus.
        var offset = from * partyCount;
        double same = 0, other = 0, best = 0;
        for (var j = 0; j < count; j++)
        {
            if (votes[j] <= 0) continue;
            var party = owners[j];
            if (party == from && from != independent) same += appeal[j];
            else
            {
                var next = party == from ? .15 : preferences[offset + party];
                other += next * appeal[j];
                best = Math.Max(best, next);
            }
        }
        var within = same == 0 ? 0 : other == 0 ? .96 : .82;
        var internalScale = same > 0 ? available * within / same : 0;
        var externalScale = other > 0 ? available * (1 - within) * Math.Clamp(.67 + .27 * best, .67, .94) / other : 0;
        for (var j = 0; j < count; j++)
        {
            if (votes[j] <= 0) continue;
            var party = owners[j];
            votes[j] += appeal[j] * (party == from && from != independent ? internalScale :
                externalScale * (party == from ? .15 : preferences[offset + party]));
        }
    }
}
