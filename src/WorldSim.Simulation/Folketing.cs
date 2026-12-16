using System.Collections.Frozen;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class Folketing
{
    internal static bool Negative(string? country) => country is "DNK" or "NOR" or "SWE" or "ISL";

    internal static (FrozenDictionary<string, int>, IReadOnlyList<RegionalBallot>) Count(PoliticalLife life, DateOnly poll)
    {
        var mainland = life.Regions.Where(r => r.Id.StartsWith("DK-", StringComparison.Ordinal)).ToArray();
        var districts = RegionalVoting.Apportion(mainland.ToDictionary(r => r.Id, r => (double)r.Eligible), 135);
        var national = new Dictionary<string, double>();
        var seats = new Dictionary<string, int>();
        var ballots = new List<RegionalBallot>();
        var areas = new Dictionary<string, double>[] { new(), new(), new() };
        var mandates = new int[3];
        foreach (var r in mainland)
        {
            var turnout = (long)Math.Round(r.Eligible * r.Turnout / 100);
            var votes = RegionalVoting.Apportion(PoliticalBallots.Weights(life, r), turnout);
            var count = (int)districts.GetValueOrDefault(r.Id);
            var area = r.Id switch { "DK-84" => 0, "DK-85" or "DK-83" => 1, _ => 2 };
            mandates[area] += count;
            foreach (var (id, value) in votes)
            {
                national[id] = national.GetValueOrDefault(id) + value;
                areas[area][id] = areas[area].GetValueOrDefault(id) + value;
            }
            // Modified Sainte-Laguë until the 2007 district reform.
            var local = new Dictionary<string, int>();
            for (var n = 0; n < count; n++)
            {
                var winner = votes.OrderBy(v => v.Key, StringComparer.Ordinal).MaxBy(v =>
                {
                    var held = local.GetValueOrDefault(v.Key);
                    return v.Value / (poll.Year < 2007 ? held == 0 ? 1.4 : 2 * held + 1 : held + 1d);
                }).Key;
                local[winner] = local.GetValueOrDefault(winner) + 1;
                seats[winner] = seats.GetValueOrDefault(winner) + 1;
            }
            ballots.Add(new(r.Id, r.Eligible, turnout, votes, local));
        }
        var eligible = national.Where(p => Qualifies(p.Value, national.Values.Sum(), seats.ContainsKey(p.Key),
            Enumerable.Range(0, 3).Count(i => mandates[i] > 0 && areas[i].GetValueOrDefault(p.Key) * mandates[i] >= areas[i].Values.Sum())))
            .ToDictionary();
        // Allocate the national entitlement by largest remainders. Keep district
        // overhangs and repeat the quota calculation for the other parties.
        var remaining = 175;
        while (eligible.Count > 0)
        {
            var allocation = RegionalVoting.Apportion(eligible, remaining);
            var overhang = eligible.Keys.Where(id => seats.GetValueOrDefault(id) > allocation.GetValueOrDefault(id)).ToArray();
            if (overhang.Length == 0)
            {
                foreach (var (id, n) in allocation)
                    if (n > 0) seats[id] = (int)n;
                break;
            }
            foreach (var id in overhang)
            {
                remaining -= seats[id];
                eligible.Remove(id);
            }
        }
        foreach (var r in life.Regions.Where(r => r.Id is "GRL" or "FRO"))
        {
            var turnout = (long)Math.Round(r.Eligible * r.Turnout / 100);
            var weights = HomeRule.Poll(r.Id, r.LocalSupport);
            var votes = RegionalVoting.Apportion(weights, turnout);
            var winners = PoliticalBallots.Divide(weights, 2, 0);
            foreach (var (id, n) in winners) seats[id] = n;
            ballots.Add(new(r.Id, r.Eligible, turnout, votes, winners));
        }
        return (seats.ToFrozenDictionary(StringComparer.Ordinal), ballots);
    }

    internal static bool Qualifies(double votes, double total, bool district, int areas) =>
        district || areas >= 2 || votes >= .02 * total;
}
