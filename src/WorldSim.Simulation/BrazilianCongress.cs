using System.Collections.Frozen;
using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class BrazilianCongress
{
    // Chamber of Deputies, 2002. Keep the general apportionment fallback after a split.
    private static readonly FrozenDictionary<string, int> Districts = new Dictionary<string, int>
    {
        ["BR-AC"] = 8,
        ["BR-AL"] = 9,
        ["BR-AP"] = 8,
        ["BR-AM"] = 8,
        ["BR-BA"] = 39,
        ["BR-CE"] = 22,
        ["BR-DF"] = 8,
        ["BR-ES"] = 10,
        ["BR-GO"] = 17,
        ["BR-MA"] = 18,
        ["BR-MT"] = 8,
        ["BR-MS"] = 8,
        ["BR-MG"] = 53,
        ["BR-PA"] = 17,
        ["BR-PB"] = 12,
        ["BR-PR"] = 30,
        ["BR-PE"] = 25,
        ["BR-PI"] = 10,
        ["BR-RJ"] = 46,
        ["BR-RN"] = 8,
        ["BR-RS"] = 31,
        ["BR-RO"] = 8,
        ["BR-RR"] = 8,
        ["BR-SC"] = 16,
        ["BR-SP"] = 70,
        ["BR-SE"] = 8,
        ["BR-TO"] = 8
    }.ToFrozenDictionary();

    internal static bool Complete(PoliticalLife life) =>
        life.Regions.Length == Districts.Count && life.Regions.All(r => Districts.ContainsKey(r.Id));

    internal static (FrozenDictionary<string, int>, IReadOnlyList<RegionalBallot>) Count(PoliticalLife life, DateOnly poll)
    {
        var result = new Dictionary<string, int>();
        var ballots = new List<RegionalBallot>();
        foreach (var region in life.Regions)
        {
            var turnout = (long)Math.Round(region.Eligible * region.Turnout / 100);
            var weights = PoliticalBallots.Weights(life, region);
            // Coattails of the first competitive presidential tickets. Voters
            // split their ballot and retain most of the local party preference.
            if (poll.Year == 2002)
                foreach (var id in weights.Keys)
                {
                    var slate = id switch
                    {
                        "BR9" => 36,
                        "BR2" => 18,
                        "BR6" => 9,
                        "BR4" => 9,
                        "BR8" => 11,
                        "BR21" => 6,
                        "BR20" => 5,
                        "BR10" => 6,
                        _ => 0
                    };
                    weights[id] = .78 * weights[id] + .22 * slate;
                }
            var votes = RegionalVoting.Apportion(weights, turnout);
            var size = Districts[region.Id];
            var quotient = Math.Max(1, Math.Ceiling(turnout / (double)size - .5));
            // Approximate open lists by preference votes within each joint slate.
            // Parliamentary coalitions ceased to be permitted from 2020.
            string ListId(string id) => poll.Year != 2002 ? id : id switch
            {
                "BR8" or "BR21" => "BR9",
                "BR1" => "BR2",
                "BR10" or "BR20" => "BR4",
                _ => id
            };
            var lists = votes.GroupBy(v => ListId(v.Key)).ToDictionary(g => g.Key, g => g.Sum(v => v.Value));
            var allocation = lists.ToDictionary(v => v.Key, v => (int)(v.Value / quotient));
            var eligible = lists.Keys.Where(id => allocation[id] > 0).Order(StringComparer.Ordinal).ToArray();
            if (eligible.Length == 0) eligible = lists.Keys.Order(StringComparer.Ordinal).ToArray();
            for (var n = allocation.Values.Sum(); n < size; n++)
                allocation[eligible.MaxBy(id => lists[id] / (1d + allocation[id]))!]++;
            var won = new Dictionary<string, int>();
            foreach (var (list, count) in allocation)
            {
                var split = votes.Where(p => ListId(p.Key) == list).ToDictionary(p => p.Key, p => (double)p.Value);
                foreach (var (id, n) in RegionalVoting.Apportion(split, count))
                    won[id] = (int)n;
            }
            foreach (var (id, seats) in won)
                if (seats > 0) result[id] = result.GetValueOrDefault(id) + seats;
            ballots.Add(new(region.Id, region.Eligible, turnout, votes, won.ToFrozenDictionary()));
        }
        return (result.ToFrozenDictionary(), ballots);
    }
}

internal sealed partial class PoliticalMonth
{
    private PresidentialPact? presidential;

    private PresidentialPact? Negotiate(ImmutableArray<PoliticalParty> parties, PowerBalance power)
    {
        if (country.Id != "BRA" || state.Assembly is not { } chamber ||
            parties.FirstOrDefault(p => p.Id == Incumbent) is not { } president) return null;
        var last = prior?.PresidentialPact;
        var mandate = PoliticalBallots.Occupied(chamber) / 2 + 1;
        var recession = Math.Clamp(-(state.EconomyReport?.AnnualGrowth ?? 0), 0, .18);
        var pressure = Math.Clamp(.65 * power.Corruption + .35 * (100 - power.Approval) +
            150 * recession + Math.Min(18, power.CrisisMonths * 3), 0, 100);
        double Affinity(PoliticalParty p) =>
            85 - .7 * Math.Abs(p.Program.Market - president.Program.Market)
            - .55 * Math.Abs(p.Program.Welfare - president.Program.Welfare)
            + .35 * ((prior?.PartiesDetail?.Trust(president.Id, p.Id) ?? 50) - 50)
            + (last?.Partners.Contains(p.Id) == true && last.President == president.Id ? 8 : 0);
        var partners = new List<string> { president.Id };
        var votes = chamber.Seats.GetValueOrDefault(president.Id);
        foreach (var party in parties.Where(p => p.Id != president.Id && chamber.Seats.GetValueOrDefault(p.Id) > 0)
            .OrderByDescending(p => Affinity(p) + Math.Sqrt(chamber.Seats[p.Id])))
        {
            if (votes >= mandate + 20) break;
            if (Affinity(party) < 14 + pressure * .85) continue;
            partners.Add(party.Id);
            votes += chamber.Seats[party.Id];
        }
        var stalled = votes < mandate ? 1 + (last?.President == president.Id ? last.MinorityMonths : 0) : 0;
        return new(president.Id, [.. partners], votes, mandate, stalled, pressure, stalled >= 3 && pressure >= 55);
    }
}
