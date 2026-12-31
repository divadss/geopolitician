using System.Collections.Frozen;
using System.Collections.Immutable;
using System.Text.Json;

namespace WorldSim.Server;

// The map and the charter must offer the same set of seats. Custom maps
// without a settlement layer can still use their local administrative seat.
internal sealed class FoundingPlaces(string web) : WorldSim.Application.IFoundingPlaces
{
    private readonly Lazy<FrozenDictionary<string, ImmutableArray<string>>> _cities = new(() => Cities(web, "places"));
    private readonly Lazy<FrozenDictionary<string, ImmutableArray<string>>> _fiction = new(() => Cities(web, "fiction/places"));

    private static FrozenDictionary<string, ImmutableArray<string>> Cities(string web, string layer) =>
        Read(web, layer).GroupBy(p => p.Region, StringComparer.Ordinal).ToFrozenDictionary(g => g.Key,
            g => g.OrderBy(p => p.Rank).Select(p => p.Name).Distinct(StringComparer.Ordinal).ToImmutableArray(), StringComparer.Ordinal);

    private readonly Lazy<string[]> _names = new(() => Read(web, "country-labels")
        .Concat(Read(web, "country-labels.cs")).Select(p => p.Name).Distinct(StringComparer.Ordinal).ToArray());

    public IEnumerable<string> Names => _names.Value;

    public ImmutableArray<string> CitiesFor(string map, string? region)
    {
        var cities = map == "fiction" ? _fiction : _cities;
        return region != null && cities.Value.TryGetValue(region, out var matches) ? matches : [];
    }

    private static IEnumerable<(string Region, string Name, int Rank)> Read(string web, string layer)
    {
        var path = Path.Combine(web, "maps", layer + ".geojson");
        if (!File.Exists(path)) yield break;
        using var source = File.OpenRead(path);
        using var document = JsonDocument.Parse(source);
        foreach (var feature in document.RootElement.GetProperty("features").EnumerateArray())
        {
            var data = feature.GetProperty("properties");
            if (!data.TryGetProperty("id", out var key) || key.GetString() is not { } id ||
                !data.TryGetProperty("name", out var label) || label.GetString() is not { } name) continue;
            yield return (id, name, data.TryGetProperty("rank", out var rank) ? rank.GetInt32() : 0);
        }
    }
}
