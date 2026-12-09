using System.Text.Json;
using System.Text.Json.Serialization;

namespace WorldSim.Data;

public sealed record HistoricalSource(string Name, string Url, string? Definition = null, string? Sha256 = null);

public sealed record HistoricalMeasurement(string Source, string Record, string? Status = null);

public sealed record HistoricalTransportSite(string Id, string Kind, string Name, string Location,
    [property: JsonRequired] double Longitude, [property: JsonRequired] double Latitude,
    IReadOnlyList<HistoricalSource>? Sources, int? ContainerVesselCalls, string? SourceGroup = null, string? SourceRecord = null,
    HistoricalAirportTraffic? Traffic = null, HistoricalContainerThroughput? ContainerThroughput = null,
    HistoricalCargoThroughput? CargoThroughput = null);

public sealed record HistoricalAirportTraffic(int Year, int? Passengers, int? InternationalPassengers, int? Movements,
    int? PassengerBoardings = null, int? CommercialMovements = null,
    IReadOnlyDictionary<string, HistoricalMeasurement>? Evidence = null);
public sealed record HistoricalContainerThroughput(int Year, int ContainerTeu, HistoricalMeasurement? Evidence = null);
public sealed record HistoricalCargoThroughput(int Year, long CargoTonnes, HistoricalMeasurement Evidence);

public sealed record HistoricalInfrastructure(int ReferenceYear, IReadOnlyList<HistoricalTransportSite> Sites,
    IReadOnlyDictionary<string, IReadOnlyList<HistoricalSource>>? SourceGroups = null,
    IReadOnlyDictionary<string, HistoricalSource>? MeasurementSources = null)
{
    public static HistoricalInfrastructure Load(string path)
    {
        using var stream = File.OpenRead(path);
        var catalog = JsonSerializer.Deserialize<HistoricalInfrastructure>(stream, ScenarioLoader.JsonOptions);
        if (catalog is not { ReferenceYear: 2000, Sites.Count: > 0 })
        {
            throw new InvalidDataException("The historical infrastructure catalog must contain sites for 2000.");
        }

        if (catalog.SourceGroups?.Values.Any(sources => !AreValid(sources)) == true ||
            catalog.MeasurementSources?.Values.Any(source => !IsValid(source)) == true)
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
                (site.ContainerThroughput is { } containers && (site.Kind != "port" ||
                    containers.Year != catalog.ReferenceYear - 1 || containers.ContainerTeu <= 0 ||
                    ((containers.Evidence is not null || catalog.MeasurementSources is not null) &&
                        !HasSource(catalog, containers.Evidence)))) ||
                (site.CargoThroughput is { } cargo && (site.Kind != "port" ||
                    cargo.Year != catalog.ReferenceYear - 1 || cargo.CargoTonnes <= 0 || !HasSource(catalog, cargo.Evidence))) ||
                (site.Traffic is { } traffic && (site.Kind != "airport" || traffic.Year != catalog.ReferenceYear - 1 ||
                    traffic.Passengers is <= 0 || traffic.InternationalPassengers is <= 0 || traffic.Movements is <= 0 ||
                    traffic.PassengerBoardings is <= 0 || traffic.CommercialMovements is <= 0 ||
                    (traffic.InternationalPassengers > traffic.Passengers && ReportsComparablePassengers(traffic)) ||
                    !ValidTrafficEvidence(catalog, traffic))) ||
                (site.SourceGroup is { } group
                    ? catalog.SourceGroups?.ContainsKey(group) != true || string.IsNullOrWhiteSpace(site.SourceRecord)
                    : !AreValid(site.Sources)))
            {
                throw new InvalidDataException($"Invalid historical infrastructure site '{site?.Id}'.");
            }
        }

        return catalog;
    }

    private static bool ValidTrafficEvidence(HistoricalInfrastructure catalog, HistoricalAirportTraffic traffic)
    {
        var metrics = new Dictionary<string, int?>(StringComparer.Ordinal)
        {
            ["passengers"] = traffic.Passengers,
            ["internationalPassengers"] = traffic.InternationalPassengers,
            ["movements"] = traffic.Movements,
            ["passengerBoardings"] = traffic.PassengerBoardings,
            ["commercialMovements"] = traffic.CommercialMovements
        };
        return metrics.Values.Any(value => value is not null) &&
            (traffic.Evidence?.All(pair => metrics.GetValueOrDefault(pair.Key) is not null && HasSource(catalog, pair.Value)) ?? true) &&
            (catalog.MeasurementSources is null || metrics.Where(pair => pair.Value is not null)
                .All(pair => traffic.Evidence?.ContainsKey(pair.Key) == true));
    }

    private static bool ReportsComparablePassengers(HistoricalAirportTraffic traffic)
    {
        var total = traffic.Evidence?.GetValueOrDefault("passengers")?.Source;
        var international = traffic.Evidence?.GetValueOrDefault("internationalPassengers")?.Source;
        return total == international || (total == "caaPassengers1999" && international == "caaInternational1999");
    }

    private static bool HasSource(HistoricalInfrastructure catalog, HistoricalMeasurement? evidence) =>
        evidence is not null && !string.IsNullOrWhiteSpace(evidence.Source) && !string.IsNullOrWhiteSpace(evidence.Record) &&
        catalog.MeasurementSources?.ContainsKey(evidence.Source) == true;

    private static bool AreValid(IReadOnlyList<HistoricalSource>? sources) => sources is { Count: > 0 } && sources.All(IsValid);

    private static bool IsValid(HistoricalSource? source) =>
        source is not null && !string.IsNullOrWhiteSpace(source.Name) &&
        Uri.TryCreate(source.Url, UriKind.Absolute, out var url) && url.Scheme == Uri.UriSchemeHttps;
}

