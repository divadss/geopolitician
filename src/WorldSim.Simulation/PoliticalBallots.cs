using System.Collections.Immutable;
using System.Collections.Frozen;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class PoliticalBallots
{
    internal static bool Vacant(string id) => id is "vacant" or "vacant-seats" or "unallocated-seats" or "undecided";

    internal static int Occupied(AssemblyState chamber) =>
        chamber.Seats.Where(x => !Vacant(x.Key)).Sum(x => x.Value);

    internal static PoliticalSystem Law(PoliticalSystem system, string id, DateOnly poll) =>
        id == "ITA" ? system with
        {
            Method = poll.Year is >= 2006 and < 2018 ? "D’Hondt" : "Parallel",
            Threshold = poll.Year < 2018 ? 4 : 3,
            UpperSeats = poll.Year >= 2022 ? 200 : 315
        } : id == "ISR" ? system with { Threshold = poll.Year switch { < 2004 => 1.5, < 2014 => 2, _ => 3.25 } } : system;

    // National approximations where district boundaries and constituency exceptions are unavailable.
    internal static PoliticalSystem Rules(CountryDefinition country, double? competition = null)
    {
        if (country.Id == "VAT") return new("Appointed commission", 0, 0, false);
        if (country.Regime == "Closed autocracy" && country.ElectionLaw is null &&
            (competition ?? InstitutionProfiles.Opening(country).Practice.Axes.Competition) < 46)
            return new(country.Assembly == null ? "Internal appointment" : "Non-competitive selection", 0, 0, false);
        var rule = country.Assembly?.Constituencies;
        var method = country.Id switch
        {
            "FSM" => "Nonpartisan federal constituencies",
            "TON" => "Separate popular and noble elections",
            "MCO" => "Parallel",
            "TUV" or "NRU" or "PLW" => "Nonpartisan constituencies",
            "PSX" => "Interim council",
            "GBR" or "USA" or "CAN" or "IND" or "PAK" or "BGD" or "NGA" or "GHA" or "KEN" or "MYS" => "Plurality",
            "AUS" or "FJI" => "Alternative vote",
            "FRA" or "MLI" or "IRN" => "Two rounds",
            "DEU" or "NZL" or "BOL" => "Mixed compensatory",
            "JPN" or "RUS" or "UKR" or "KOR" or "MEX" or "ITA" or "HUN" => "Parallel",
            "SWE" or "NOR" or "DNK" or "LVA" => "Sainte-Laguë",
            "IRL" or "MLT" => "Transferable vote",
            _ => rule?.Allocation == "plurality" ? "Plurality" : "D’Hondt"
        };
        var threshold = country.Id switch
        {
            "ISR" => 1.5,
            "ITA" => 4,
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
            "GBR" => 669,
            "CAN" => 105,
            "DEU" => 69,
            "ESP" => 259,
            "CHE" => 46,
            "AUT" => 64,
            "NLD" => 75,
            "IRL" => 60,
            "ARG" => 72,
            "CHL" => 48,
            "BEL" => 71,
            "RUS" => 178,
            "ZAF" => 90,
            "NGA" => 109,
            "PAK" => 87,
            "FJI" => 32,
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
        var system = Law(life.System, definition.Id, poll);
        if (system.Method is "Internal appointment" or "Non-competitive selection")
            return (chamber.Seats.ToFrozenDictionary(StringComparer.Ordinal), []);
        var parties = life.Parties.Where(p => p.Admitted).ToArray();
        if (definition.Id == "USA" && life.Congress is { } congress)
            return FederalElections.House(life, congress, poll);
        // Vacancies are seats to contest, not returning deputies. Iran's
        // five minority constituencies have their own ballot (Art. 64).
        var result = chamber.Seats.Where(x => !Vacant(x.Key) && (definition.Id != "IRN" || x.Key != "other-parties") &&
            definition.Assembly!.Parties[x.Key].Unaffiliated).ToDictionary(StringComparer.Ordinal);
        if (definition.Id == "IRN" && definition.Assembly!.Parties.ContainsKey("religious-minorities"))
            result["religious-minorities"] = 5;
        var size = definition.Assembly!.Results.GetValueOrDefault(poll.Year)?.Size ?? chamber.Seats.Values.Sum();
        if (definition.Id == "ITA" && poll.Year >= 2022) size = 400;
        if (result.Values.Sum() > size)
            result = RegionalVoting.Apportion(result.ToDictionary(p => p.Key, p => (double)p.Value), size)
                .ToDictionary(p => p.Key, p => (int)p.Value);
        if (partial)
        {
            var held = chamber.Seats.Where(s => !Vacant(s.Key) && !result.ContainsKey(s.Key)).ToDictionary(s => s.Key, s => (double)s.Value);
            foreach (var (id, count) in RegionalVoting.Apportion(held, (size - result.Values.Sum()) / 2))
                result[id] = (int)count;
        }
        var vacant = Math.Max(0, size - result.Values.Sum());
        var districts = ElectoralAlliances.DistrictCount(system, definition.Id, poll, vacant);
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
            var candidates = definition.Id == "ITA" ? ElectoralAlliances.Candidates(parties, weights, region.Id, poll) : weights;
            var winners = Districts(system.Method, parties, candidates, countHere, region.Id, poll);
            foreach (var (id, count) in winners) local[id] = local.GetValueOrDefault(id) + count;
            ballots.Add(new(region.Id, region.Eligible, turnout, votes, countHere > 0 ? winners : null));
        }
        if (national.Count == 0) national = parties.ToDictionary(p => p.Id, p => p.Official);
        var alliances = parties.Where(p => definition.Id != "ITA" && p.Organization?.ListPartner is { } q &&
                string.CompareOrdinal(p.Id, q) < 0 && parties.Any(t => t.Id == q && t.Organization?.ListPartner == p.Id))
            .ToDictionary(p => p.Id, p => p.Organization!.ListPartner!);
        var combined = new Dictionary<string, double>(national);
        foreach (var (a, b) in alliances)
            if (combined.Remove(b, out var partner)) combined[a] = combined.GetValueOrDefault(a) + partner;
        var list = definition.Id == "ITA" ?
            ElectoralAlliances.ItalianLists(national, parties, local, vacant - local.Values.Sum(), poll) :
            Divide(combined, vacant - local.Values.Sum(), system.Threshold,
            system.Method is "Sainte-Laguë" or "Mixed compensatory", system.Method == "Mixed compensatory" ? local : null);
        foreach (var (a, b) in alliances)
        {
            if (!list.Remove(a, out var places)) continue;
            var inside = Divide(new() { [a] = national.GetValueOrDefault(a), [b] = national.GetValueOrDefault(b) }, places, 0,
                system.Method == "Sainte-Laguë");
            foreach (var (key, value) in inside) list[key] = value;
        }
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
            // A stable local base plus an election-specific swing. Exponential
            // races avoid ruling out every list below a fixed fraction of the leader.
            var scores = new Dictionary<string, double>();
            foreach (var (id, value) in weights)
            {
                var local = RandomEventCalendar.Sample(district, new(2000, 1, 1), region, id);
                var variation = RandomEventCalendar.Sample(district, date, region, id);
                var strength = method == "Plurality" ? (weights.Count <= 3 ? 1.65 : 1.28) : 1.05;
                var baseVote = Math.Pow(value, strength) * (.8 + .4 * variation);
                scores[id] = baseVote / Math.Max(.000001, -Math.Log(Math.Max(.000001, local)));
            }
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
        var parties = life.Parties.ToDictionary(p => p.Id);
        var eligible = ranked.Where(id => parties.TryGetValue(id, out var p) && p.Admitted &&
            chamber.Seats.GetValueOrDefault(id) > 0).ToArray();
        if (eligible.Length == 0) return ([ranked[0]], null, 42);
        if (chamber.Seats[eligible[0]] >= majority) return ([eligible[0]], null, 1);

        double Distance(string a, string b)
        {
            var first = parties[a].Program;
            var other = parties[b].Program;
            if (Math.Abs(first.Liberties - other.Liberties) > 42) return 100;
            var trust = life.PartiesDetail?.Trust(a, b) ?? life.Trust;
            var rivalry = life.PartiesDetail?.Relations.FirstOrDefault(t =>
                t.A == a && t.B == b || t.B == a && t.A == b)?.Rivalry ?? 0;
            return first.Distance(other) + (50 - trust) / 4 + rivalry * .24 -
                (ElectoralAlliances.Allied(parties[a], parties[b]) ? 7 : 0) -
                (chamber.Cabinet?.Contains(a) == true && chamber.Cabinet.Contains(b) ? 3 : 0);
        }

        // Try each formateur and first partner. Score the whole coalition, including
        // mutual vetoes and bargaining costs. Avoid enumerating 2^N possibilities.
        double best = double.MaxValue;
        (string[], ConfidenceAgreement?, int) outcome = ([eligible[0]], null, 42);
        foreach (var leader in eligible)
        {
            var options = eligible.Where(id => id != leader && chamber.Seats[id] <= chamber.Seats[leader])
                .OrderBy(id => Distance(leader, id) - .025 * chamber.Seats[id]).ToArray();
            foreach (var first in options)
            {
                List<string> members = [leader];
                var seats = chamber.Seats[leader];
                double cost = 0;
                foreach (var next in options.Prepend(first))
                {
                    if (members.Contains(next)) continue;
                    var gap = members.Max(id => Distance(id, next));
                    if (gap > 29) continue;
                    cost += gap + 3;
                    seats += chamber.Seats[next];
                    if (seats < majority) { members.Add(next); continue; }
                    var score = cost + 10d * (seats - majority) / majority - 12d * chamber.Seats[leader] / majority;
                    if (score < best)
                    {
                        best = score;
                        var outside = gap > 16;
                        if (!outside) members.Add(next);
                        outcome = ([.. members], outside ? new([next], "Negotiated parliamentary support") : null,
                            Math.Clamp(6 + (int)(cost * 1.15) + members.Count * 4, 8, 85));
                    }
                    break;
                }
            }
        }
        return outcome;
    }
}
