using System.Collections.Frozen;
using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class SwissInstitutions
{
    private static readonly string[] Portfolios =
        ["Finance", "Social affairs", "Administration", "Education", "Foreign affairs", "Defence", "Transport"];
    private static readonly string[] Opening = ["CH6", "CH5", "CH4", "CH4", "CH1", "CH5", "CH1"];

    // Council slots persist across presidencies. The next legislature may change the balance.
    internal static ImmutableArray<Minister> Council(AssemblyState? assembly, ImmutableArray<PoliticalParty> parties)
    {
        var ranked = parties.Where(p => p.Admitted).OrderByDescending(p => assembly?.Seats.GetValueOrDefault(p.Id) ?? 0)
            .ThenByDescending(p => p.Support).ThenBy(p => p.Id, StringComparer.Ordinal).Take(4).ToArray();
        if (ranked.Length == 0) ranked = [parties.MaxBy(p => p.Support)!];
        int[] slots = [3, 0, 1, 1, 2, 0, 2];
        return [.. Portfolios.Select((office, i) =>
        {
            var party = assembly?.Election.Year < 2000 ? parties.FirstOrDefault(p => p.Id == Opening[i]) : null;
            party ??= ranked[slots[i] % ranked.Length];
            return new Minister(office, party.Name, "", .6 * party.Cohesion + .4 * party.Credibility, party.Credibility);
        })];
    }

    internal static string Chair(ImmutableArray<Minister> council, int year) =>
        council[((year - 2000) % 7 + 7) % 7].Party;

    internal static (FrozenDictionary<string, int>, IReadOnlyList<RegionalBallot>) Count(
        CountryDefinition definition, PoliticalLife life)
    {
        var populations = definition.Regions.ToDictionary(r => r.Id, r => (double)r.Population);
        var weights = life.Regions.ToDictionary(r => r.Id, r => populations.GetValueOrDefault(r.Id, Math.Max(1, r.Eligible)));
        var sizes = new Dictionary<string, int>();
        var remaining = 200;
        // Guarantee one seat to each small canton before largest-remainder apportionment.
        while (weights.Count > 0)
        {
            var quota = weights.Values.Sum() / remaining;
            var small = weights.Where(x => x.Value < quota).Select(x => x.Key).ToArray();
            if (small.Length == 0) break;
            foreach (var id in small)
            {
                sizes[id] = 1;
                weights.Remove(id);
                remaining--;
            }
        }
        foreach (var (id, count) in RegionalVoting.Apportion(weights, remaining)) sizes[id] = (int)count;
        Dictionary<string, int> totals = [];
        List<RegionalBallot> ballots = [];
        foreach (var canton in life.Regions)
        {
            var seats = sizes[canton.Id];
            var preferences = PoliticalBallots.Weights(life, canton);
            var turnout = (long)Math.Round(canton.Eligible * canton.Turnout / 100);
            var votes = RegionalVoting.Apportion(preferences, turnout);
            Dictionary<string, int> local = [];
            // Highest averages implement Hagenbach–Bischoff, with plurality in one-seat cantons.
            for (var i = 0; i < seats; i++)
            {
                var winner = votes.OrderByDescending(x => x.Value / (1d + local.GetValueOrDefault(x.Key)))
                    .ThenBy(x => x.Key, StringComparer.Ordinal).First().Key;
                local[winner] = local.GetValueOrDefault(winner) + 1;
                totals[winner] = totals.GetValueOrDefault(winner) + 1;
            }
            ballots.Add(new(canton.Id, canton.Eligible, turnout, votes, local));
        }
        return (totals.ToFrozenDictionary(StringComparer.Ordinal), ballots);
    }
}
