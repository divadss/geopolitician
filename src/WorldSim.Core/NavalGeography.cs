namespace WorldSim.Core;

/// <summary>Sea sectors and the land regions directly connected to them in the game network.</summary>
public sealed class NavalGeography
{
    private readonly Dictionary<string, SeaRegion> _water;
    private readonly Dictionary<string, SeaRegion[]> _exits;

    public NavalGeography(FormationNetwork? network)
    {
        _water = (network?.SeaRegions ?? []).ToDictionary(s => s.Id, StringComparer.Ordinal);
        _exits = (network?.Links ?? []).Where(l => l.SeaCrossing && IsWater(l.From) != IsWater(l.To))
            .GroupBy(l => IsWater(l.From) ? l.To : l.From)
            .ToDictionary(g => g.Key, g => g.Select(l => _water[l.From == g.Key ? l.To : l.From])
                .Distinct().OrderBy(s => s.Id, StringComparer.Ordinal).ToArray(), StringComparer.Ordinal);
    }

    public bool IsWater(string id) => _water.ContainsKey(id);
    public bool Connected(string id) => IsWater(id) || _exits.ContainsKey(id);
    public IReadOnlyList<SeaRegion> Exits(string home) => _exits.GetValueOrDefault(home) ?? [];
}
