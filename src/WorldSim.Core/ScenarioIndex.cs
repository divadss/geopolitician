using System.Runtime.CompilerServices;

namespace WorldSim.Core;

// Identity is important: territorial succession can produce another scenario with the same id.
public sealed class ScenarioIndex
{
    private static readonly ConditionalWeakTable<Scenario, ScenarioIndex> Indexes = new();
    public static ScenarioIndex For(Scenario scenario) => Indexes.GetValue(scenario, static s => new(s));

    public IReadOnlyDictionary<string, CountryDefinition> Countries { get; }
    public IReadOnlyDictionary<string, CurrencyDefinition> Currencies { get; }
    // Unilateral users hold the same notes, without a vote on the issuer's rate.
    public IReadOnlySet<string> ExternalMoneyUsers { get; }
    public IReadOnlyDictionary<string, RegionDefinition> Regions { get; }
    public IReadOnlyDictionary<string, string> Owners { get; }
    // A terminal's location belongs to this scenario. Access, capacity and
    // damage are daily state and must never be cached alongside it.
    private readonly Lazy<IReadOnlyDictionary<string, CivilTerminal>> terminals;
    public IReadOnlyDictionary<string, CivilTerminal> Terminals => terminals.Value;
    private readonly Dictionary<string, int> positions = new(StringComparer.Ordinal);

    // The scenario supplies a position, never a cached observation. Validate
    // it against the current snapshot, including partial or reordered lists.
    internal RegionState? Observation(IReadOnlyList<RegionState>? states, string region)
    {
        if (states == null) return null;
        if (positions.TryGetValue(region, out int index) && index < states.Count && states[index].Id == region)
            return states[index];
        foreach (var state in states)
            if (state.Id == region) return state;
        return null;
    }

    private ScenarioIndex(Scenario scenario)
    {
        terminals = new(() => (scenario.CivilTransport?.Terminals ?? []).ToDictionary(t => t.Id, StringComparer.Ordinal));
        Countries = scenario.Countries.ToDictionary(c => c.Id, StringComparer.Ordinal);
        Currencies = scenario.Currencies.ToDictionary(c => c.Id, StringComparer.Ordinal);
        var users = scenario.Countries.Where(c => scenario.Mandate(c.CurrencyId)?.ExternalUsers?.Contains(c.Id) == true)
            .Select(c => c.Id).ToHashSet(StringComparer.Ordinal);
        foreach (var successor in scenario.Successions)
            if (successor.Terms?.ExternalMoney == true) users.Add(successor.Id);
        ExternalMoneyUsers = users;
        var regions = new Dictionary<string, RegionDefinition>(StringComparer.Ordinal);
        var owners = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var country in scenario.Countries)
            foreach (var region in country.Regions)
            {
                positions.Add(region.Id, positions.Count);
                regions.Add(region.Id, region);
                owners.Add(region.Id, country.Id);
            }
        Regions = regions;
        Owners = owners;
    }
}
