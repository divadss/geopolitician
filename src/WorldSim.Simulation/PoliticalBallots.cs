using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class PoliticalBallots
{
    // National approximations where district boundaries and constituency exceptions are unavailable.
    internal static PoliticalSystem Rules(CountryDefinition country)
    {
        var rule = country.Assembly?.Constituencies;
        var method = country.Id switch
        {
            "GBR" or "USA" or "CAN" or "IND" or "PAK" or "BGD" or "NGA" or "GHA" or "KEN" or "MYS" => "Plurality",
            "AUS" => "Alternative vote",
            "FRA" or "MLI" or "IRN" => "Two rounds",
            "DEU" or "NZL" or "BOL" => "Mixed compensatory",
            "JPN" or "RUS" or "UKR" or "KOR" or "MEX" or "ITA" or "HUN" => "Parallel",
            "SWE" or "NOR" or "DNK" or "LVA" => "Sainte-Laguë",
            "IRL" or "MLT" => "Transferable vote",
            _ => rule?.Allocation == "plurality" ? "Plurality" : "D’Hondt"
        };
        var threshold = country.Id switch
        {
            "TUR" => 10,
            "DEU" or "CZE" or "SVK" or "POL" or "HUN" or "NZL" or "RUS" or "LVA" => 5,
            "SWE" or "NOR" or "AUT" or "BGR" => 4,
            "ESP" or "GRC" => 3,
            _ => (rule?.Threshold ?? 0) * 100
        };
        var upper = country.Id switch
        {
            "CZE" => 81,
            "USA" => 100,
            "AUS" => 76,
            "FRA" => 321,
            "JPN" => 252,
            "ITA" => 315,
            "POL" => 100,
            "BRA" => 81,
            "MEX" => 128,
            "IND" => 245,
            _ => 0
        };
        return new(method, threshold, upper, country.Id is "CZE" or "SVK" or "FIN" or "POL" or "BRA" or "IRL" or "MLT" or "AUS");
    }

    internal static Dictionary<string, int> Divide(Dictionary<string, double> votes, int seats, double threshold,
        bool sainte = false, Dictionary<string, int>? initial = null)
    {
        var cutoff = votes.Values.Sum() * threshold / 100;
        var eligible = votes.Where(item => item.Value > 0 && item.Value >= cutoff).OrderBy(item => item.Key, StringComparer.Ordinal).ToArray();
        if (eligible.Length == 0 && votes.Count > 0) eligible = [votes.MaxBy(item => item.Value)];
        var result = initial ?? new(StringComparer.Ordinal);
        for (var i = 0; i < seats && eligible.Length > 0; i++)
        {
            var winner = eligible.MaxBy(item => item.Value / (1 + (sainte ? 2 : 1) * result.GetValueOrDefault(item.Key)));
            result[winner.Key] = result.GetValueOrDefault(winner.Key) + 1;
        }
        return result;
    }

    internal static (System.Collections.Frozen.FrozenDictionary<string, int>, IReadOnlyList<RegionalBallot>) Count(
        CountryDefinition definition, AssemblyState chamber, PoliticalLife life, DateOnly poll, bool partial)
    {
        var system = life.System;
        var parties = life.Parties.Where(p => p.Admitted).ToArray();
        var result = chamber.Seats.Where(x => definition.Assembly!.Parties[x.Key].Unaffiliated).ToDictionary(StringComparer.Ordinal);
        var size = definition.Assembly!.Results.GetValueOrDefault(poll.Year)?.Size ?? chamber.Seats.Values.Sum();
        if (result.Values.Sum() > size)
            result = RegionalVoting.Apportion(result.ToDictionary(p => p.Key, p => (double)p.Value), size)
                .ToDictionary(p => p.Key, p => (int)p.Value);
        if (partial)
        {
            var held = chamber.Seats.Where(s => !result.ContainsKey(s.Key)).ToDictionary(s => s.Key, s => (double)s.Value);
            foreach (var (id, count) in RegionalVoting.Apportion(held, (size - result.Values.Sum()) / 2))
                result[id] = (int)count;
        }
        var vacant = Math.Max(0, size - result.Values.Sum());
        var districts = system.Method switch
        {
            "Plurality" or "Two rounds" or "Alternative vote" or "Transferable vote" => vacant,
            "Parallel" or "Mixed compensatory" => vacant / 2,
            _ => 0
        };
        var allocations = RegionalVoting.Apportion(life.Regions.ToDictionary(r => r.Id, r => (double)r.Eligible), districts);
        Dictionary<string, double> national = new();
        Dictionary<string, int> local = new();
        List<RegionalBallot> ballots = [];
        foreach (var region in life.Regions)
        {
            var weights = Weights(life, region);
            var turnout = (long)Math.Round(region.Eligible * region.Turnout / 100);
            var votes = RegionalVoting.Apportion(weights, turnout);
            foreach (var (id, count) in votes) national[id] = national.GetValueOrDefault(id) + count;
            var countHere = (int)allocations.GetValueOrDefault(region.Id);
            var winners = Districts(system.Method, parties, weights, countHere, region.Id, poll);
            foreach (var (id, count) in winners) local[id] = local.GetValueOrDefault(id) + count;
            ballots.Add(new(region.Id, region.Eligible, turnout, votes, countHere > 0 ? winners : null));
        }
        if (national.Count == 0) national = parties.ToDictionary(p => p.Id, p => p.Official);
        var list = Divide(national, vacant - local.Values.Sum(), system.Threshold,
            system.Method is "Sainte-Laguë" or "Mixed compensatory", system.Method == "Mixed compensatory" ? local : null);
        if (list != local)
            foreach (var (id, seats) in local) list[id] = list.GetValueOrDefault(id) + seats;
        foreach (var (id, seats) in list) result[id] = result.GetValueOrDefault(id) + seats;
        return (System.Collections.Frozen.FrozenDictionary.ToFrozenDictionary(result, StringComparer.Ordinal), ballots);
    }

    internal static Dictionary<string, double> Weights(PoliticalLife life, Constituency region)
    {
        Dictionary<string, double> weights = new();
        for (int i = 0; i < life.Parties.Length; i++)
        {
            var party = life.Parties[i];
            if (party.Admitted)
                weights[party.Id] = region.Support[i] * party.Official / Math.Max(.000001, party.Support) *
                    (1 + (life.System.Preferential ? party.PreferenceVotes / Math.Max(.001, party.Support) * .08 : 0));
        }
        return weights;
    }

    private static Dictionary<string, int> Districts(string method, PoliticalParty[] parties,
        Dictionary<string, double> weights, int seats, string region, DateOnly date)
    {
        Dictionary<string, int> result = new();
        if (method == "Transferable vote" && seats > 0)
        {
            // Ballots represent parties, so assume a further candidate on the same list
            // can use the surplus. Transfer only the residual of an eliminated list.
            var quota = weights.Values.Sum() / (seats + 1) + 1e-8;
            while (seats > 0)
            {
                var highest = weights.MaxBy(x => x.Value);
                if (weights.Count == 1)
                {
                    result[highest.Key] = result.GetValueOrDefault(highest.Key) + seats;
                    return result;
                }
                if (highest.Value >= quota)
                {
                    result[highest.Key] = result.GetValueOrDefault(highest.Key) + 1;
                    weights[highest.Key] -= quota;
                    seats--;
                    continue;
                }
                var lowest = weights.MinBy(x => x.Value);
                weights.Remove(lowest.Key);
                Transfer(parties, weights, lowest.Key, lowest.Value);
            }
            return result;
        }
        for (var district = 0; district < seats; district++)
        {
            var scores = weights.ToDictionary(x => x.Key,
                x => x.Value * (.55 + .9 * RandomEventCalendar.Sample(district, date, region, x.Key)));
            if (method is "Alternative vote" or "Two rounds")
            {
                while (scores.Count > 2 && scores.Values.Max() <= scores.Values.Sum() / 2)
                {
                    var loser = scores.MinBy(x => x.Value);
                    scores.Remove(loser.Key);
                    Transfer(parties, scores, loser.Key, loser.Value);
                }
            }
            var winner = scores.MaxBy(x => x.Value).Key;
            result[winner] = result.GetValueOrDefault(winner) + 1;
        }
        return result;
    }

    private static void Transfer(PoliticalParty[] parties, Dictionary<string, double> weights, string from, double votes)
    {
        var platform = parties.First(p => p.Id == from).Program;
        var target = parties.Where(p => weights.ContainsKey(p.Id)).MinBy(p => p.Program.Distance(platform))!;
        weights[target.Id] += votes;
    }

    internal static (string[] Cabinet, ConfidenceAgreement? Confidence, int Delay) Negotiate(
        PoliticalLife life, AssemblyState chamber, string[] ranked, int majority)
    {
        var lead = ranked[0];
        var seats = chamber.Seats[lead];
        var parties = life.Parties.ToDictionary(p => p.Id);
        List<string> cabinet = [lead];
        if (seats >= majority) return ([lead], null, 1);
        var program = parties[lead].Program;
        var options = ranked.Skip(1).Where(parties.ContainsKey).Select(id =>
            (Id: id, Distance: parties[id].Program.Distance(program) + (50 - life.Trust) / 6 -
                (chamber.Cabinet?.Contains(id) == true ? 3 : 0))).OrderBy(x => x.Distance);
        foreach (var (id, distance) in options)
        {
            var other = parties[id].Program;
            if (Math.Abs(program.Liberties - other.Liberties) > 42 || distance > 29) continue;
            seats += chamber.Seats[id];
            if (distance > 16 && seats >= majority)
                return ([.. cabinet], new([id], "Negotiated parliamentary support"), 28);
            cabinet.Add(id);
            if (seats >= majority) return ([.. cabinet], null, 7 * cabinet.Count);
        }
        return ([lead], null, 42);
    }
}
