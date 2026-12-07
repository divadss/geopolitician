using System.Text.Json;
using System.Text.Json.Serialization;

namespace WorldSim.Data;

public sealed record HistoricalSource(string Name, string Url);

public sealed record HistoricalTransportSite(string Id, string Kind, string Name, string Location,
    [property: JsonRequired] double Longitude, [property: JsonRequired] double Latitude,
    IReadOnlyList<HistoricalSource>? Sources, int? ContainerVesselCalls, string? SourceGroup = null, string? SourceRecord = null);

public sealed record HistoricalInfrastructure(int ReferenceYear, IReadOnlyList<HistoricalTransportSite> Sites,
    IReadOnlyDictionary<string, IReadOnlyList<HistoricalSource>>? SourceGroups = null)
{
    public static HistoricalInfrastructure Load(string path)
    {
        using var stream = File.OpenRead(path);
        var catalog = JsonSerializer.Deserialize<HistoricalInfrastructure>(stream, ScenarioLoader.JsonOptions);
        if (catalog is not { ReferenceYear: 2000, Sites.Count: > 0 })
        {
            throw new InvalidDataException("The historical infrastructure catalog must contain sites for 2000.");
        }

        if (catalog.SourceGroups?.Values.Any(sources => !AreValid(sources)) == true)
        {
            throw new InvalidDataException("An infrastructure source group must contain valid sources.");
        }

        HashSet<string> ids = new(StringComparer.Ordinal);
        foreach (var site in catalog.Sites)
        {
            if (site is null ||
                string.IsNullOrWhiteSpace(site.Id) || !ids.Add(site.Id) ||
                string.IsNullOrWhiteSpace(site.Name) || string.IsNullOrWhiteSpace(site.Location) ||
                site.Kind is not ("port" or "airport" or "rail" or "canal") ||
                !double.IsFinite(site.Longitude) || site.Longitude is < -180 or > 180 ||
                !double.IsFinite(site.Latitude) || site.Latitude is < -90 or > 90 ||
                (site.ContainerVesselCalls is { } calls && (site.Kind != "port" || calls <= 0)) ||
                (site.SourceGroup is { } group
                    ? catalog.SourceGroups?.ContainsKey(group) != true || string.IsNullOrWhiteSpace(site.SourceRecord)
                    : !AreValid(site.Sources)))
            {
                throw new InvalidDataException($"Invalid historical infrastructure site '{site?.Id}'.");
            }
        }

        return catalog;
    }

    private static bool AreValid(IReadOnlyList<HistoricalSource>? sources) => sources is { Count: > 0 } && sources.All(IsValid);

    private static bool IsValid(HistoricalSource? source) =>
        source is not null && !string.IsNullOrWhiteSpace(source.Name) &&
        Uri.TryCreate(source.Url, UriKind.Absolute, out var url) && url.Scheme == Uri.UriSchemeHttps;
}

