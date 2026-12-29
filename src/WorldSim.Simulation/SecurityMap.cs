using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

// Borders, garrisons and opening fronts must reflect every change of
// territory. Keep these indexes separate from the operational calendars
// so a second proclamation can immediately use the first one's map.
internal sealed class SecurityMap(Scenario scenario, SecurityDefinition definition)
{
    internal StationCalendar? Stations { get; } = scenario.Id == "world-2000" ? new(scenario) : null;
    internal NuclearDiplomacy? Nuclear { get; } = scenario.History is not null || definition.NuclearReserves is { Length: > 0 }
        ? new(scenario, definition) : null;

    internal SecurityState ReviewStorageControl(SecurityState state, DateOnly date,
        ImmutableArray<WorldEvent>.Builder events, ImmutableArray<Independence> transfers) =>
        Nuclear?.SecureStores(state, date, events, transfers) ?? state;

    internal SecurityState RecountStations(SecurityState state, DateOnly date) => Stations?.Reconcile(state, date) ?? state;

    internal bool ModelsConflict { get; } = scenario.GlobalCalibration;
    internal bool ModelsGeopolitics { get; } = scenario.GlobalCalibration && scenario.Id == "world-2000";
    private readonly Lazy<ConflictConnections?> _connections = new(() => scenario.GlobalCalibration ? new(scenario) : null);
    internal ConflictConnections? Links => _connections.Value;
    internal SecurityState RefreshConnections(SecurityState state, DateOnly date, ImmutableArray<WorldEvent>.Builder events) =>
        Links == null ? state : state with { Network = Links.Review(state, date, events) };

    internal Dictionary<string, DisputeDefinition> Disputes { get; } = definition.Disputes.ToDictionary(item => item.Id, StringComparer.Ordinal);
    internal Dictionary<string, string> Administrators { get; } = scenario.Countries.SelectMany(country =>
        country.Regions.Select(region => (region.Id, country.Id))).ToDictionary(item => item.Item1, item => item.Item2, StringComparer.Ordinal);

    internal ImmutableArray<BattleState> Declaration(string id, DateOnly date, string episode, string? actor = null) =>
        Disputes.TryGetValue(id, out var input) ? OpenFronts(input, date, episode, actor: actor) : [];

    internal HashSet<string> Coastal => _coastal.Value;
    private readonly Lazy<HashSet<string>> _coastal = new(() => (definition.FormationNetwork?.LandingRegions() ?? []).ToHashSet());
    internal HashSet<(string, string)> LandAccess => _landAccess.Value;
    private readonly Lazy<HashSet<(string, string)>> _landAccess = new(() => BorderAccess(scenario, definition));
    private static HashSet<(string, string)> BorderAccess(Scenario scenario, SecurityDefinition definition)
    {
        var owners = ArmyFormations.RegionOwners(scenario);
        return (definition.FormationNetwork?.Links ?? []).Where(l => !l.SeaCrossing)
            .SelectMany(l => new[] { (l.From, l.To), (l.To, l.From) }).Where(l => owners.ContainsKey(l.Item1) && owners.GetValueOrDefault(l.Item2) != owners[l.Item1])
            .Select(l => (owners[l.Item1], l.Item2)).ToHashSet();
    }

    internal ImmutableArray<BattleState> OpenFronts(DisputeDefinition input, DateOnly opened, string? warId = null,
        bool expand = false, string? actor = null, string? focus = null)
    {
        IEnumerable<FrontDefinition> choices = input.Fronts;
        if (ModelsGeopolitics && input.Modeled && input.DomesticOpposition == null && !expand)
        {
            var areas = ConflictArea.ByPair[BilateralDiplomacy.Key(input.SideA, input.SideB)];
            if (areas.Any(a => a.Maritime)) return [];
            choices = choices.OrderByDescending(f =>
                (actor != null && (Administrators[f.RegionId] != actor ||
                    areas.Any(a => a.Region == f.RegionId && a.OpeningControl is > 0 and < 100)) ? 150 : 0) +
                (focus == f.RegionId ? 100 : 0) + (areas.Any(a => a.Region == f.RegionId) ? 70 : 0) +
                (actor != null && LandAccess.Contains((actor, f.RegionId)) ? 35 : 0) +
                (Coastal.Contains(f.RegionId) ? 6 : 0));
        }
        return [.. choices.Take(ModelsConflict && input.Modeled && !expand ? 1 : input.Fronts.Length).Select(front => new BattleState($"{warId ?? input.Id}-{front.RegionId}", front.RegionId,
            Administrators[front.RegionId], opened, 0, 0, front.ExhaustionA, front.ExhaustionB, [0],
            CeasefireUntil: warId is null ? front.Ceasefire?.ReviewOn : null, MandatedIntensity: front.OpeningIntensity,
            MoraleA: front.MoraleA, MoraleB: front.MoraleB, OpeningAgreement: warId is null ? front.Ceasefire : null))];
    }
}
