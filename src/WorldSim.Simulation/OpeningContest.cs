using System.Collections.Frozen;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class OpeningContest
{
    // When a January vote is the first observation, anchor the domestic
    // survey to voters, not the seat bonus or the expatriate constituencies.
    internal static Dictionary<string, long> DomesticVotes(IReadOnlyList<RegionalBallot> ballots)
    {
        var votes = new Dictionary<string, long>(StringComparer.Ordinal);
        foreach (var ballot in ballots)
            foreach (var (list, count) in ballot.ListVotes ?? ballot.Votes)
                if (count > 0) votes[list] = votes.GetValueOrDefault(list) + count;
        return votes;
    }

    internal static Dictionary<string, double> Support(CountryDefinition country, CountryState state,
        OpeningCampaign launch, DateOnly on, double? legislativeSupport)
    {
        var cabinet = state.Assembly?.Cabinet ?? [];
        var approval = Math.Clamp(legislativeSupport ?? state.GovernmentSupport, 0, 100);
        var swing = cabinet.Any(launch.Support.ContainsKey) ? (approval - 50) * .012 : 0;
        var scores = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (var (id, value) in launch.Support)
            if (ElectionField.Admitted(country, state, id, on))
                scores[id] = value * (1 + (cabinet.Contains(id) ? swing : -swing));
        return scores;
    }

    internal static List<RegionalBallot> Ballots(CountryDefinition country, Dictionary<string, double> scores,
        double participation)
    {
        var regions = country.Regions;
        var lists = scores.Keys.ToArray();
        var profile = country.PoliticalBaseline?.Landscape?.Bases;
        var support = profile == null || lists.Length == 0 ? null : OpeningSupport.Fit(
            regions.Select(r => (r.Id, (long)r.Population)).ToArray(), scores.Values.ToArray(),
            lists.Select(id => profile.GetValueOrDefault(id)).ToArray());
        var result = new List<RegionalBallot>(regions.Length);
        for (var i = 0; i < regions.Length; i++)
        {
            var eligible = (long)Math.Round(regions[i].Population * .72);
            var valid = (long)Math.Round(eligible * participation / 100);
            var weights = scores;
            if (support != null)
            {
                weights = new(lists.Length, StringComparer.Ordinal);
                for (var j = 0; j < lists.Length; j++) weights[lists[j]] = support[i][j];
            }
            var votes = RegionalVoting.Apportion(weights, valid);
            result.Add(new(regions[i].Id, eligible, votes.Values.Sum(), votes));
        }
        return result;
    }

    internal static (FrozenDictionary<string, int>, IReadOnlyList<RegionalBallot>) Count(
        CountryDefinition country, Dictionary<string, double> scores, PoliticalSystem system)
    {
        var opening = country.Assembly!.Opening;
        var result = opening.Seats.Where(p => !AssemblyState.Vacant(p.Key) &&
                country.Assembly.Parties.GetValueOrDefault(p.Key)?.Unaffiliated == true)
            .ToDictionary(StringComparer.Ordinal);
        var ballots = Ballots(country, scores, country.PoliticalBaseline?.Turnout ?? 61);
        var available = opening.Size - result.Values.Sum();
        if (scores.Count == 0)
            result["vacant"] = available;
        else
            foreach (var item in PoliticalBallots.Divide(scores, available, system.Threshold,
                system.Method == "Sainte-Laguë"))
                result[item.Key] = item.Value;
        return (result.ToFrozenDictionary(StringComparer.Ordinal), ballots);
    }
}
