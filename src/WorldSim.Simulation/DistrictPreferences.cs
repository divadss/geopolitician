using WorldSim.Core;

namespace WorldSim.Simulation;

// Scope is one legislative election. Work buffers are reused across all
// constituencies. Neither party links nor historical votes are mutated.
internal sealed class DistrictPreferences
{
    private readonly PoliticalParty[] parties;
    private readonly DistrictRunoff? runoff;
    private readonly ElectoralAlliances.Nominations? nominations;
    private readonly double[] affinity;
    private readonly double[] first;
    private readonly double[] shares;
    private readonly double[] destination;
    private readonly bool[] qualified;
    private readonly int[] seats;

    internal DistrictPreferences(PoliticalParty[] parties, bool joint, DistrictRunoff? runoff)
    {
        this.parties = parties;
        this.runoff = runoff;
        var count = parties.Length;
        first = new double[count];
        shares = new double[count];
        destination = new double[count];
        qualified = new bool[count];
        seats = new int[count];
        if (joint) nominations = new(parties);
        // Estimate next preferences once per pair. Shared endorsements
        // increase transfers without forcing voters to obey a party whip.
        affinity = new double[count * count];
        for (var i = 0; i < count; i++)
            for (var j = 0; j < i; j++)
            {
                var a = parties[i];
                var b = parties[j];
                var allies = ElectoralAlliances.Allied(a, b) ||
                    a.Organization?.ListPartner == b.Id && b.Organization?.ListPartner == a.Id;
                var weight = Math.Exp(-a.Program.Distance(b.Program) / 7) *
                    (PoliticalDirection.Incompatible(a, b) ? .18 : allies ? 2.5 : 1);
                affinity[i * count + j] = affinity[j * count + i] = weight;
            }
    }

    internal Dictionary<string, int> Count(Dictionary<string, double> weights, int magnitude, string region,
        DateOnly date, double turnout, long ballots, int? districtSize)
    {
        if (magnitude <= 0) return [];
        if (ballots <= 0 || !weights.Values.Any(v => v > 0)) return new() { ["vacant"] = magnitude };

        Array.Clear(seats);
        // Where exact boundaries are not known, group the regional mandate
        // into multimember districts of similar size. No seats cross regions.
        var districts = districtSize is { } size ? Math.Clamp((int)Math.Round((double)magnitude / size), 1, magnitude)
            : magnitude;
        for (var number = 0; number < districts; number++)
        {
            var candidates = nominations?.Candidates(weights, region, date, number) ?? weights;
            // Bound local variation so that it cannot routinely turn a
            // minor list into an outright first-round majority.
            for (var i = 0; i < first.Length; i++)
            {
                var value = Math.Max(0, candidates.GetValueOrDefault(parties[i].Id));
                if (value > 0 && (districtSize == null || districts > 1))
                {
                    var id = parties[i].Id;
                    var local = RandomEventCalendar.Sample(number, new(2000, 1, 1), region, id);
                    var variation = RandomEventCalendar.Sample(number, date, region, id);
                    var lean = Math.Clamp(local, .012, .988);
                    value *= Math.Pow(lean / (1 - lean), .255) * (.79 + .42 * variation);
                }
                first[i] = value;
            }
            if (districtSize != null)
                Transferable(first, magnitude / districts + (number < magnitude % districts ? 1 : 0),
                    Math.Max(1L, ballots / districts + (number < ballots % districts ? 1 : 0)));
            else seats[Winner(first, turnout)]++;
        }
        var result = new Dictionary<string, int>(parties.Length, StringComparer.Ordinal);
        for (var i = 0; i < seats.Length; i++)
            if (seats[i] > 0) result.Add(parties[i].Id, seats[i]);
        return result;
    }

    // One transferable party ballot represents several candidates on a
    // common list. A further candidate uses a surplus before preferences
    // outside that list. Count whole mandates with a Droop quota.
    private void Transferable(double[] votes, int places, long ballots)
    {
        var quota = Prepare(votes) * ((ballots / (places + 1) + 1d) / ballots);
        while (places > 0)
        {
            var leader = Extremes(out var last, out _);
            if (last == leader)
            {
                seats[leader] += places;
                return;
            }
            if (shares[leader] >= quota)
            {
                seats[leader]++;
                shares[leader] -= quota;
                places--;
            }
            else Eliminate(last);
        }
    }

    internal int Winner(double[] votes, double turnout)
    {
        var total = Prepare(votes);
        if (total <= 0) return -1;
        var leader = Extremes(out var last, out _);
        if (leader == last) return leader;
        if (runoff is { } law)
        {
            if (law.Decisive(votes[leader], total, turnout)) return leader;

            // All first-round qualifiers compete together. At least the
            // top two are entitled to advance, regardless of turnout.
            var second = -1;
            for (var i = 0; i < votes.Length; i++)
            {
                if (i != leader && (second < 0 || votes[i] > votes[second])) second = i;
                qualified[i] = i == leader || law.AdvanceRegistered > 0 && votes[i] > 0 &&
                    votes[i] * turnout >= law.AdvanceRegistered * total;
            }
            qualified[second] = true;
            for (var i = 0; i < votes.Length; i++)
                if (!qualified[i]) shares[i] = 0;
            for (var i = 0; i < votes.Length; i++)
                if (!qualified[i] && votes[i] > 0) Distribute(i, votes[i], true);
            return Extremes(out _, out _);
        }

        // The alternative vote eliminates exactly one candidate at a time.
        while (leader != last && 2 * shares[leader] <= total)
        {
            Eliminate(last);
            leader = Extremes(out last, out total);
        }
        return leader;
    }

    private double Prepare(double[] votes)
    {
        double total = 0;
        for (var i = 0; i < shares.Length; i++)
        {
            total += shares[i] = votes[i];
            destination[i] = Math.Sqrt(votes[i]);
        }
        return total;
    }

    private int Extremes(out int last, out double total)
    {
        var firstPlace = -1;
        last = -1;
        total = 0;
        for (var i = 0; i < shares.Length; i++)
        {
            if (shares[i] <= 0) continue;
            total += shares[i];
            if (firstPlace < 0 || shares[i] > shares[firstPlace]) firstPlace = i;
            if (last < 0 || shares[i] <= shares[last]) last = i;
        }
        return firstPlace;
    }

    private void Eliminate(int last)
    {
        var votes = shares[last];
        shares[last] = 0;
        Distribute(last, votes, false);
    }

    private void Distribute(int from, double votes, bool secondRound)
    {
        var offset = from * shares.Length;
        double total = 0;
        double closest = 0;
        for (var i = 0; i < shares.Length; i++)
        {
            if (shares[i] <= 0) continue;
            total += affinity[offset + i] * destination[i];
            closest = Math.Max(closest, affinity[offset + i]);
        }
        if (total <= 0) return;
        // A fresh ballot can lose voters whose preferred candidate is gone.
        var scale = votes * (secondRound ? Math.Clamp(.58 + .53 * closest, .58, .98) : 1) / total;
        for (var i = 0; i < shares.Length; i++)
            if (shares[i] > 0) shares[i] += scale * affinity[offset + i] * destination[i];
    }
}
