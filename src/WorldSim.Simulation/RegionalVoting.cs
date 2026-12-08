using System.Collections.Frozen;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class RegionalVoting
{
    public static (FrozenDictionary<string, int> Seats, IReadOnlyList<RegionalBallot> Ballots) Count(CountryDefinition country,
        IReadOnlyDictionary<string, int> reference, Dictionary<string, double> weights)
    {
        var chamber = country.Assembly!;
        var national = InstitutionProfiles.Opening(country).Preferences;
        var ballotWeights = reference.ToDictionary(pair => pair.Key, pair => weights.GetValueOrDefault(pair.Key, pair.Value), StringComparer.Ordinal);
        foreach (var (id, weight) in weights) ballotWeights[id] = weight;
        var rule = chamber.Constituencies;
        var result = reference.Where(pair => chamber.Parties[pair.Key].Unaffiliated).ToDictionary(StringComparer.Ordinal);
        var total = reference.Values.Sum();
        var districts = rule is null ? null : Apportion(country.Regions.ToDictionary(region => region.Id,
            region => (double)region.Population, StringComparer.Ordinal), total - result.Values.Sum());
        var nationalVotes = weights.Keys.ToDictionary(id => id, _ => 0d, StringComparer.Ordinal);
        var ballots = new List<RegionalBallot>(country.Regions.Length);
        foreach (var region in country.Regions)
        {
            var preference = InstitutionProfiles.Region(national, country, region);
            var eligible = (long)Math.Round(region.Population * 0.72);
            var turnout = (long)Math.Round(eligible * Math.Clamp(0.61 + (preference.Disagreement - 20) / 250, 0.4, 0.85));
            var votes = Apportion(rule is null ? ballotWeights : Local(ballotWeights, chamber, national, preference), turnout);
            var registered = votes.Where(pair => !chamber.Parties[pair.Key].Unaffiliated)
                .ToDictionary(pair => pair.Key, pair => (double)pair.Value, StringComparer.Ordinal);
            Dictionary<string, int>? localSeats = null;
            if (districts is not null && rule is not null && districts.GetValueOrDefault(region.Id) >= rule.MinimumSeats)
            {
                var contest = Eligible(registered, rule.Threshold);
                var count = districts[region.Id];
                localSeats = rule.Allocation == "plurality" && contest.Count > 0
                    ? new(StringComparer.Ordinal) { [contest.OrderByDescending(pair => pair.Value).ThenBy(pair => pair.Key, StringComparer.Ordinal).First().Key] = (int)count }
                    : Apportion(contest, count).ToDictionary(pair => pair.Key, pair => (int)pair.Value, StringComparer.Ordinal);
                foreach (var (id, seats) in localSeats) result[id] = result.GetValueOrDefault(id) + seats;
            }
            foreach (var (id, votesForParty) in registered) nationalVotes[id] += votesForParty;
            ballots.Add(new(region.Id, eligible, turnout, votes, localSeats));
        }

        var remaining = total - result.Values.Sum();
        if (remaining > 0)
        {
            var eligible = Eligible(nationalVotes, rule?.Threshold ?? 0);
            foreach (var (id, seats) in Apportion(eligible.Count > 0 ? eligible : weights, remaining))
                result[id] = result.GetValueOrDefault(id) + (int)seats;
        }
        return (result.ToFrozenDictionary(StringComparer.Ordinal), ballots);
    }

    private static Dictionary<string, double> Local(Dictionary<string, double> weights, AssemblyDefinition chamber,
        PoliticalPreferences national, PoliticalPreferences regional) =>
        weights.ToDictionary(pair => pair.Key, pair =>
        {
            var family = chamber.Parties[pair.Key].Family;
            var economic = family switch { 40 or 60 => 1, 10 or 20 or 30 => -1, _ => 0 };
            var social = family switch { 10 or 40 => 1, 50 or 60 or 70 => -1, _ => 0 };
            var shift = (regional.EconomicFreedom - national.EconomicFreedom) * economic +
                (regional.SocialProgress - national.SocialProgress) * social;
            return pair.Value * Math.Clamp(1 + shift / 80, 0.5, 1.5);
        }, StringComparer.Ordinal);

    private static Dictionary<string, double> Eligible(Dictionary<string, double> votes, double threshold)
    {
        var cutoff = votes.Values.Sum() * threshold;
        return votes.Where(pair => pair.Value > 0 && pair.Value >= cutoff).ToDictionary(StringComparer.Ordinal);
    }

    internal static Dictionary<string, long> Apportion(Dictionary<string, double> weights, long total)
    {
        var result = new Dictionary<string, long>(StringComparer.Ordinal);
        var sum = weights.Values.Sum();
        if (sum <= 0 || total <= 0) return result;
        var fractions = new List<(string Id, double Fraction)>(weights.Count);
        var left = total;
        foreach (var (id, weight) in weights)
        {
            var quota = total * weight / sum;
            var whole = (long)Math.Floor(quota);
            if (whole > 0) result[id] = whole;
            left -= whole;
            fractions.Add((id, quota - whole));
        }
        foreach (var (id, _) in fractions.OrderByDescending(item => item.Fraction).ThenBy(item => item.Id, StringComparer.Ordinal).Take((int)left))
            result[id] = result.GetValueOrDefault(id) + 1;
        return result;
    }
}
