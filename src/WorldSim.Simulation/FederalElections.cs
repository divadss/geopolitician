using System.Collections.Frozen;
using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class FederalElections
{
    // Largest equal-proportions priority wins the next seat (Huntington–Hill).
    internal static Dictionary<string, int> Apportion(IReadOnlyDictionary<string, long> people)
    {
        var result = people.Keys.Order(StringComparer.Ordinal).ToDictionary(k => k, _ => 1);
        for (int i = result.Count; i < 435; i++)
        {
            var next = result.MaxBy(x => people[x.Key] / Math.Sqrt(x.Value * (x.Value + 1d)));
            result[next.Key]++;
        }
        return result;
    }

    internal static FederalCongress? Close(PoliticalLife? prior, DateOnly date, ImmutableArray<PoliticalParty> parties,
        ImmutableArray<Constituency> regions, IReadOnlyDictionary<string, long> residents)
    {
        var states = regions.Where(r => AmericanState.For(r.Id)?.Seats > 0).ToArray();
        if (states.Length == 0 || !parties.Any(p => p.Admitted)) return null;
        var old = prior?.Congress;
        var census = Math.Max(1990, (date.Year - 1) / 10 * 10);
        var sameMap = old?.Districts.Count == states.Length && states.All(r => old.Districts.ContainsKey(r.Id));
        var districts = sameMap && old!.CensusYear == census ? old.Districts :
            census == 1990 && states.Length == 50 ? states.ToDictionary(r => r.Id, r => AmericanState.For(r.Id)!.Seats) :
            Apportion(states.ToDictionary(r => r.Id, r => residents[r.Id]));
        // November elections take effect at the following close. Each class keeps its other seats.
        var year = date.Year - (date.Month < 12 ? 1 : 0);
        var renewal = year - (year % 2);
        if (sameMap && old!.CensusYear == census && old.Senators.Max(s => s.PollYear) == renewal) return old;
        var previous = old?.Senators.ToDictionary(s => (s.State, s.Class));
        List<SenateSeat> senators = [];
        foreach (var r in states)
            foreach (var (group, party) in AmericanState.For(r.Id)!.Senate)
            {
                var last = 1994 + 2 * (group - 1);
                var due = last + 6 * ((renewal - last) / 6);
                var held = previous?.GetValueOrDefault((r.Id, group)) ?? new SenateSeat(r.Id, group, party, last);
                if (due > held.PollYear)
                {
                    var weights = new Dictionary<string, double>();
                    for (int j = 0; j < parties.Length; j++)
                        if (parties[j].Admitted)
                        {
                            var id = parties[j].Id;
                            var campaign = RandomEventCalendar.Sample(group, new(due, 11, 1), r.Id, id);
                            weights[id] = r.Support[j] + (held.Party == id ? 3 : 0) + 10 * (campaign - .5);
                        }
                    held = new(r.Id, group, weights.MaxBy(x => x.Value).Key, due);
                }
                senators.Add(held);
            }
        return new(census, districts, senators);
    }

    // District boundaries are approximated by a stable spread about the statewide result.
    private static string DistrictWinner(Dictionary<string, long> votes, string state, int number, int total, DateOnly poll)
    {
        var tilt = total == 1 ? 0 : (number + .5) / total - .5;
        return votes.MaxBy(pair =>
        {
            var direction = pair.Key switch { "US1" => 1, "US8" => -1, _ => 0 };
            var local = RandomEventCalendar.Sample(number, poll, state, pair.Key) - .5;
            return pair.Value * (1 + direction * tilt * .65 + .13 * local);
        }).Key;
    }

    internal static (FrozenDictionary<string, int>, IReadOnlyList<RegionalBallot>) House(
        PoliticalLife life, FederalCongress map, DateOnly poll)
    {
        var seats = new Dictionary<string, int>();
        var ballots = new List<RegionalBallot>();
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
                var party = DistrictWinner(votes, r.Id, j, count, poll);
                won[party] = won.GetValueOrDefault(party) + 1;
                seats[party] = seats.GetValueOrDefault(party) + 1;
            }
            ballots.Add(new(r.Id, r.Eligible, turnout, votes, won));
        }
        return (seats.ToFrozenDictionary(StringComparer.Ordinal), ballots);
    }

    internal static StateElectors Allocate(string state, int districts, Dictionary<string, long> votes, DateOnly date)
    {
        var winner = votes.MaxBy(x => x.Value).Key;
        if (state is not ("US-ME" or "US-NE"))
            return new(state, new Dictionary<string, int> { [winner] = state == "US-DC" ? 3 : districts + 2 }, votes);
        var result = new Dictionary<string, int> { [winner] = 2 };
        for (var j = 0; j < districts; j++)
        {
            var id = DistrictWinner(votes, state, j, districts, date);
            result[id] = result.GetValueOrDefault(id) + 1;
        }
        return new(state, result, votes);
    }

    internal static PresidentialResult President(PoliticalLife life, AssemblyState? chamber, DateOnly date,
        ElectionCandidate[] slate)
    {
        var map = life.Congress!.Districts;
        List<StateElectors> states = [];
        foreach (var r in life.Regions)
        {
            if (r.Id != "US-DC" && !map.ContainsKey(r.Id)) continue;
            var weights = PoliticalBallots.Weights(life, r);
            var choice = slate.ToDictionary(c => c.PartyId, c =>
                weights.GetValueOrDefault(c.PartyId, c.Weight / 1000d) *
                (life.Congress.Primaries?.Any(p => p.Year == date.Year && p.Party == c.PartyId &&
                    p.Name == c.Name && p.Home == r.Id) == true ? 1.08 : 1) *
                (1 + .07 * (RandomEventCalendar.Sample(0, date, "president", r.Id + c.PartyId) - .5)));
            var turnout = (long)Math.Round(r.Eligible * Math.Clamp(r.Turnout + 2, 0, 100) / 100);
            states.Add(Allocate(r.Id, map.GetValueOrDefault(r.Id), RegionalVoting.Apportion(choice, turnout), date));
        }
        var ranking = slate.Select(c => (Id: c.PartyId, Count: states.Sum(r => r.Electors.GetValueOrDefault(c.PartyId)),
            Votes: states.Sum(r => r.Votes.GetValueOrDefault(c.PartyId))))
            .OrderByDescending(x => x.Count).ThenByDescending(x => x.Votes).ToArray();
        var contingent = ranking[0].Count * 2 <= ranking.Sum(x => x.Count);
        var winner = ranking[0].Id;
        if (contingent && chamber?.Ballots != null)
        {
            // One vote per House delegation. Use electoral then national votes as a deadlock fallback.
            winner = ranking.Take(3).MaxBy(x => chamber.Ballots.Count(b => b.Seats != null &&
                b.Seats.GetValueOrDefault(x.Id) * 2 > b.Seats.Values.Sum())).Id;
        }
        return new(date, states, slate.ToDictionary(c => c.PartyId, c => c.Name ?? c.Party), winner, contingent);
    }
}
