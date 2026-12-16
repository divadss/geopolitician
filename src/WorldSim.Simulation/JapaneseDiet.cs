using System.Collections.Frozen;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class JapaneseDiet
{
    // The catalog retains the 1996 result. The opening caucuses reflect the
    // intervening dissolution of Shinshinto and subsequent realignments.
    internal static AssemblyState? Opening(AssemblyState? chamber, string country, DateOnly start)
    {
        if (country != "JPN" || start.Year != 2000 || chamber?.Seats.ContainsKey("JP22") != true) return chamber;
        return chamber with
        {
            Seats = new Dictionary<string, int>
            {
                ["JP13"] = 267,
                ["JP23"] = 93,
                ["JP33"] = 48,
                ["JP27"] = 39,
                ["JP1"] = 26,
                ["JP5"] = 14,
                ["JP998"] = 13
            }.ToFrozenDictionary(),
            Cabinet = ["JP13", "JP27", "JP33"]
        };
    }

    internal static int Block(string region)
    {
        if (!region.StartsWith("JP-", StringComparison.Ordinal) || !int.TryParse(region.AsSpan(3), out var i))
            return 0;
        return i switch
        {
            1 => 0,
            <= 7 => 1,
            <= 11 => 2,
            12 or 14 or 19 => 3,
            13 => 4,
            <= 18 or 20 => 5,
            <= 24 => 6,
            <= 30 => 7,
            <= 35 => 8,
            <= 39 => 9,
            _ => 10
        };
    }

    internal static (FrozenDictionary<string, int>, IReadOnlyList<RegionalBallot>) Count(PoliticalLife life, DateOnly poll)
    {
        var regions = life.Regions.Where(r => r.Id.StartsWith("JP-", StringComparison.Ordinal)).ToArray();
        int[] magnitudes = poll.Year switch
        {
            >= 2024 => [8, 12, 19, 23, 19, 10, 21, 28, 10, 6, 20],
            >= 2017 => [8, 13, 19, 22, 17, 11, 21, 28, 11, 6, 20],
            >= 2003 => [8, 14, 20, 22, 17, 11, 21, 29, 11, 6, 21],
            _ => [8, 14, 20, 21, 17, 11, 21, 30, 11, 6, 21]
        };
        var singles = poll.Year >= 2017 ? 289 : poll.Year >= 2014 ? 295 : 300;
        var districts = RegionalVoting.Apportion(regions.ToDictionary(r => r.Id,
            r => Math.Pow(Math.Max(1, r.Eligible), poll.Year < 2017 ? .87 : .96)), singles);
        var ballots = new List<RegionalBallot>();
        var seats = new Dictionary<string, int>();
        var parties = life.Parties.Where(p => p.Admitted).ToArray();
        var aligned = parties.Any(p => p.Id == "JP13") && parties.Any(p => p.Id == "JP33") &&
            (life.PartiesDetail?.Trust("JP13", "JP33") ?? 50) > 25;
        foreach (var block in regions.GroupBy(r => Block(r.Id)))
        {
            var lists = new Dictionary<string, double>();
            foreach (var region in block)
            {
                var turnout = (long)Math.Round(region.Eligible * region.Turnout / 100);
                var weights = PoliticalBallots.Weights(life, region);
                // List loyalty in the first contest still reflects pre-election party bases.
                if (poll.Year == 2000)
                    foreach (var p in parties)
                    {
                        var baseVote = p.Id switch
                        {
                            "JP13" => 28d,
                            "JP23" => 25d,
                            "JP33" => 14d,
                            "JP1" => 12d,
                            "JP27" => 10d,
                            "JP5" => 10d,
                            _ => weights[p.Id]
                        };
                        weights[p.Id] = .34 * weights[p.Id] + .66 * baseVote;
                    }
                var votes = RegionalVoting.Apportion(weights, turnout);
                foreach (var (id, n) in votes) lists[id] = lists.GetValueOrDefault(id) + n;
                var rural = Math.Clamp(1 - region.Eligible / 2300000d, 0, 1);
                foreach (var p in parties)
                {
                    var branch = region.Branches?.ElementAtOrDefault(life.Parties.IndexOf(p)) ?? 0;
                    var reputation = .004 * (p.Leader.Appeal - 50) + .002 * (p.Credibility - 50);
                    weights[p.Id] *= Math.Clamp(1 + reputation + .12 * Math.Clamp(branch / 100, 0, 1)
                        + (p.Id == "JP13" ? .19 * rural : 0) + (p.Organization?.Home == region.Id ? .35 : 0), .6, 1.8);
                }
                // Partners pool part of their candidate vote but compete on separate lists.
                if (aligned)
                {
                    var nominee = region.Id is "JP-11" or "JP-13" or "JP-27" or "JP-28" ? "JP33" : "JP13";
                    var partner = nominee == "JP33" ? "JP13" : "JP33";
                    var transfer = weights[partner] * (nominee == "JP33" ? .17 : .68);
                    weights[partner] -= transfer;
                    weights[nominee] += transfer;
                }
                var candidates = RegionalVoting.Apportion(weights, turnout);
                var won = PoliticalBallots.Districts("Plurality", parties, weights, (int)districts[region.Id], region.Id, poll, false);
                foreach (var (id, n) in won) seats[id] = seats.GetValueOrDefault(id) + n;
                ballots.Add(new(region.Id, region.Eligible, turnout, candidates, won) { ListVotes = votes });
            }
            foreach (var (id, n) in PoliticalBallots.Divide(lists, magnitudes[block.Key], 0))
                seats[id] = seats.GetValueOrDefault(id) + n;
        }
        return (seats.ToFrozenDictionary(), ballots);
    }
}
