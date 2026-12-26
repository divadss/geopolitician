using System.Collections.Frozen;
using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class FederalElections
{
    // Largest equal-proportions priority wins the next seat (Huntington–Hill).
    // Only the last winner's priority changes. The index breaks exact ties
    // in the same ordinal order independently of the dictionary iteration.
    internal static Dictionary<string, int> Apportion(IReadOnlyDictionary<string, long> people, int size)
    {
        if (people.Count == 0 || size < people.Count) throw new ArgumentOutOfRangeException(nameof(size));
        var result = new Dictionary<string, int>(people.Count, StringComparer.Ordinal);
        var queue = new PriorityQueue<(string State, long Residents, int Index), (double Priority, int Index)>(people.Count);
        foreach (var id in people.Keys.Order(StringComparer.Ordinal))
        {
            var index = result.Count;
            result[id] = 1;
            queue.Enqueue((id, people[id], index), (-people[id] / Math.Sqrt(2), index));
        }
        for (var i = result.Count; i < size; i++)
        {
            var next = queue.Peek();
            var seats = ++result[next.State];
            queue.DequeueEnqueue(next, (-next.Residents / Math.Sqrt(seats * (seats + 1d)), next.Index));
        }
        return result;
    }

    internal static FederalCongress? Close(PoliticalLife? prior, DateOnly date, ImmutableArray<PoliticalParty> parties,
        ImmutableArray<Constituency> regions, IReadOnlyDictionary<string, long> residents,
        FederalApportionment plan, UpperRenewal renewal, int size)
    {
        var states = regions.Where(r => plan.States.GetValueOrDefault(r.Id)?.Seats > 0).ToArray();
        if (states.Length == 0 || size < states.Length || !parties.Any(p => p.Admitted)) return null;
        var old = prior?.Congress;
        var census = plan.CensusYear + Math.Max(0, date.Year - 1 - plan.CensusYear) / plan.CensusInterval * plan.CensusInterval;
        var sameMap = old?.Districts.Count == states.Length && states.All(r => old.Districts.ContainsKey(r.Id)) &&
            old.Districts.Values.Sum() == size;
        var districts = sameMap && old!.CensusYear == census ? old.Districts :
            census == plan.CensusYear && states.Sum(r => plan.States[r.Id].Seats) == size ?
            states.ToDictionary(r => r.Id, r => plan.States[r.Id].Seats) :
            Apportion(states.ToDictionary(r => r.Id, r => residents[r.Id]), size);
        // Renew only the class due at the previous close. A census never
        // changes currently serving senators or the other class mandates.
        var year = date.Year - (date.Month <= renewal.Month ? 1 : 0);
        var cycle = renewal.FirstYear + renewal.Years * (int)Math.Floor((year - renewal.FirstYear) / (double)renewal.Years);
        var separate = regions.Where(r => plan.States.GetValueOrDefault(r.Id)?.FixedElectors > 0).ToArray();
        if (sameMap && old!.SenateTerm == renewal.Years * renewal.Portion &&
            old.SeparateElectors?.Count == separate.Length &&
            separate.All(r => old.SeparateElectors.ContainsKey(r.Id)) && old.CensusYear == census && old.Senators.Count > 0 && old.Senators.Max(s => s.PollYear) == cycle)
            return old;
        var previous = old?.Senators.ToDictionary(s => (s.State, s.Class));
        List<SenateSeat> senators = [];
        var term = renewal.Years * renewal.Portion;
        foreach (var r in states)
            foreach (var (group, party) in plan.States[r.Id].Senate)
            {
                var last = renewal.FirstYear - term + renewal.Years * (group - 1);
                var due = last + term * ((cycle - last) / term);
                var held = previous?.GetValueOrDefault((r.Id, group)) ?? new SenateSeat(r.Id, group, party, last);
                if (due > held.PollYear)
                {
                    var best = double.NegativeInfinity;
                    var winner = "vacant";
                    var poll = new DateOnly(due, renewal.Month, 1);
                    for (int j = 0; j < parties.Length && r.Eligible > 0 && r.Turnout > 0; j++)
                        if (parties[j].Admitted)
                        {
                            var id = parties[j].Id;
                            var campaign = RandomEventCalendar.Sample(group, poll, r.Id, id);
                            var score = r.Support[j] + (held.Party == id ? 3 : 0) + 10 * (campaign - .5);
                            if (score <= best) continue;
                            best = score;
                            winner = id;
                        }
                    held = new(r.Id, group, winner, due);
                }
                senators.Add(held);
            }
        return new(census, districts, senators)
        {
            SenateTerm = term,
            SeparateElectors = separate.ToDictionary(r => r.Id, r => plan.States[r.Id].FixedElectors, StringComparer.Ordinal)
        };
    }

    private static string DistrictWinner(Dictionary<string, long> votes, string state, int number, int total,
        DateOnly poll, FederalApportionment plan)
    {
        var tilt = total == 1 ? 0 : (number + .5) / total - .5;
        var highest = double.NegativeInfinity;
        var winner = "vacant";
        foreach (var (party, n) in votes)
        {
            if (n <= 0) continue;
            var direction = party == plan.First ? 1 : party == plan.Second ? -1 : 0;
            var local = RandomEventCalendar.Sample(number, poll, state, party) - .5;
            var score = n * (1 + direction * tilt * .65 + .13 * local);
            if (score <= highest) continue;
            highest = score;
            winner = party;
        }
        return winner;
    }

    internal static (FrozenDictionary<string, int>, IReadOnlyList<RegionalBallot>) House(
        PoliticalLife life, FederalCongress map, DateOnly poll, FederalApportionment plan)
    {
        var seats = new Dictionary<string, int>();
        var ballots = new List<RegionalBallot>(map.Districts.Count);
        foreach (var r in life.Regions)
        {
            if (!map.Districts.TryGetValue(r.Id, out var count)) continue;
            var weights = PoliticalBallots.Weights(life, r);
            foreach (var id in weights.Keys)
                weights[id] *= 1 + .064 * (RandomEventCalendar.Sample(0, poll, "house", r.Id + id) - .5);
            var turnout = (long)Math.Round(r.Eligible * r.Turnout / 100);
            var votes = RegionalVoting.Apportion(weights, turnout);
            var won = new Dictionary<string, int>();
            for (var j = 0; j < count; j++)
            {
                var party = DistrictWinner(votes, r.Id, j, count, poll, plan);
                won[party] = won.GetValueOrDefault(party) + 1;
                seats[party] = seats.GetValueOrDefault(party) + 1;
            }
            ballots.Add(new(r.Id, r.Eligible, turnout, votes, won));
        }
        return (seats.ToFrozenDictionary(StringComparer.Ordinal), ballots);
    }

    internal static StateElectors Allocate(string state, int districts, Dictionary<string, long> votes,
        DateOnly date, FederalApportionment plan)
    {
        if (votes.Count == 0 || !votes.Values.Any(n => n > 0) || !plan.States.TryGetValue(state, out var rule))
            return new(state, FrozenDictionary<string, int>.Empty, votes);
        var winner = votes.MaxBy(x => x.Value).Key;
        if (!rule.ByDistrict)
            return new(state, new Dictionary<string, int> { [winner] = rule.Electors(districts) }, votes);
        var result = new Dictionary<string, int> { [winner] = rule.Senate.Count };
        for (var j = 0; j < districts; j++)
        {
            var id = DistrictWinner(votes, state, j, districts, date, plan);
            result[id] = result.GetValueOrDefault(id) + 1;
        }
        return new(state, result, votes);
    }

    internal static PresidentialResult President(PoliticalLife life, DateOnly date, ElectionCandidate[] slate,
        FederalApportionment plan)
    {
        var congress = life.Congress!;
        var map = congress.Districts;
        List<StateElectors> states = [];
        foreach (var r in life.Regions)
        {
            if (!map.ContainsKey(r.Id) && plan.States.GetValueOrDefault(r.Id)?.FixedElectors is not > 0) continue;
            var weights = PoliticalBallots.Weights(life, r);
            var choice = slate.ToDictionary(c => c.PartyId, c =>
                weights.GetValueOrDefault(c.PartyId, c.Weight / 1000d) *
                (congress.Primaries?.Any(p => p.Year == date.Year && p.Party == c.PartyId &&
                    p.Name == c.Name && p.Home == r.Id) == true ? 1.08 : 1) *
                (1 + .07 * (RandomEventCalendar.Sample(0, date, "president", r.Id + c.PartyId) - .5)));
            var turnout = r.Turnout > 0 ? (long)Math.Round(r.Eligible * Math.Min(r.Turnout + 2, 100) / 100) : 0;
            states.Add(Allocate(r.Id, map.GetValueOrDefault(r.Id), RegionalVoting.Apportion(choice, turnout), date, plan));
        }
        return College(states, date, slate);
    }

    internal static PresidentialResult College(IReadOnlyList<StateElectors> states, DateOnly date, ElectionCandidate[] slate)
    {
        var votes = states.Sum(s => s.Electors.Values.Sum());
        var winner = slate.FirstOrDefault(c => states.Sum(s => s.Electors.GetValueOrDefault(c.PartyId)) * 2 > votes);
        return new(date, states, slate.ToDictionary(c => c.PartyId, c => c.Name ?? c.Party),
            winner?.PartyId ?? "", votes > 0 && winner == null);
    }

    internal static ElectionCandidate[] Finalists(PresidentialResult result, ElectionCandidate[] slate) =>
        [.. slate.OrderByDescending(c => result.States.Sum(s => s.Electors.GetValueOrDefault(c.PartyId)))
            .ThenByDescending(c => result.States.Sum(s => s.Votes.GetValueOrDefault(c.PartyId)))
            .ThenBy(c => c.PartyId, StringComparer.Ordinal).Take(3)];
}
