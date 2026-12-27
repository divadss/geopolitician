using WorldSim.Core;

namespace WorldSim.Simulation;

// Resolve additional mandates without modifying the scenario or creating a second rule for a covered pair.
public sealed class RegionalServicePolicies(Scenario scenario, SecurityDefinition definition)
{
    private readonly HashSet<(string, string)> _covered = (definition.ServiceLosses ?? [])
        .Select(p => (p.CountryId, p.RegionId)).ToHashSet();
    private readonly Dictionary<string, ServiceRecoveryPolicy> _defaults = (definition.ServiceLosses ?? [])
        .Where(p => p.Branch == MilitaryBranch.Land && p.Recovery?.EstimatedFatalShare != null)
        .GroupBy(p => p.CountryId).ToDictionary(g => g.Key, g => g.First().Recovery!);

    internal ServiceLossPolicy Fallback(string country, string region)
    {
        if (!_defaults.TryGetValue(country, out var recovery))
        {
            var c = ScenarioIndex.For(scenario).Countries[country];
            var residence = c.Regions.MaxBy(r => r.Population)!.Id;
            var quote = scenario.Currencies.Single(currency => currency.Id == c.CurrencyId).UnitsPerDollar;
            recovery = new(residence, 0, 60, .72, Math.Clamp(.00012 * quote, .00001, 1), 18, .2);
        }
        return new(country, region, MilitaryBranch.Land, 1, recovery);
    }

    public IEnumerable<ServiceLossPolicy> Additional(SecurityState state) => Additional(state, null);

    internal IEnumerable<ServiceLossPolicy> Additional(SecurityState state, Dictionary<string, int>? roster)
    {
        if (scenario.Id != "world-2000" || state.BattleUpdates.IsDefaultOrEmpty) yield break;
        var seen = new HashSet<(string, string)>();
        foreach (var day in state.BattleUpdates)
        {
            if (day.Calculation == null || day.RegionId == null) continue;
            foreach (var p in day.Participation ?? [])
            {
                var key = (p.CountryId, day.RegionId);
                if (p.ActorName != null || _covered.Contains(key) || !seen.Add(key) ||
                    !(roster?.ContainsKey(p.CountryId) ?? state.Defense.Any(f => f.CountryId == p.CountryId))) continue;
                yield return Fallback(p.CountryId, day.RegionId);
            }
        }
    }
}
