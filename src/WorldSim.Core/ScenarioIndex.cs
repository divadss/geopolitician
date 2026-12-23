using System.Runtime.CompilerServices;

namespace WorldSim.Core;

// Identity is important: territorial succession can produce another scenario with the same id.
public sealed class ScenarioIndex
{
    private static readonly ConditionalWeakTable<Scenario, ScenarioIndex> Indexes = new();
    public static ScenarioIndex For(Scenario scenario) => Indexes.GetValue(scenario, static s => new(s));

    public IReadOnlyDictionary<string, CountryDefinition> Countries { get; }
    public IReadOnlyDictionary<string, RegionDefinition> Regions { get; }
    public IReadOnlyDictionary<string, string> Owners { get; }

    private ScenarioIndex(Scenario scenario)
    {
        Countries = scenario.Countries.ToDictionary(c => c.Id, StringComparer.Ordinal);
        var regions = new Dictionary<string, RegionDefinition>(StringComparer.Ordinal);
        var owners = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var country in scenario.Countries)
            foreach (var region in country.Regions)
            {
                regions.Add(region.Id, region);
                owners.Add(region.Id, country.Id);
            }
        Regions = regions;
        Owners = owners;
    }
}
