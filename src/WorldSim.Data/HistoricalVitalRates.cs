using System.Text.Json;
using WorldSim.Core;

namespace WorldSim.Data;

internal static class HistoricalVitalRates
{
    private sealed record AreaRate(string Name, double BirthsPerThousand, double DeathsPerThousand);

    private sealed record Catalog(int Year, string Source, Dictionary<string, AreaRate> Areas,
        Dictionary<string, string> GovernmentAreas, Dictionary<string, string> RegionAreas);

    public static SecurityDefinition Apply(Scenario scenario, SecurityDefinition security, string path)
    {
        using var stream = File.OpenRead(path);
        var catalog = JsonSerializer.Deserialize<Catalog>(stream, ScenarioLoader.JsonOptions)
            ?? throw new InvalidDataException("A demographic rates catalog is required.");
        if (catalog.Year != scenario.Start.Year || !Uri.TryCreate(catalog.Source, UriKind.Absolute, out var source)
            || source.Scheme != Uri.UriSchemeHttps || catalog.Areas is not { Count: > 0 } ||
            catalog.Areas.Any(item => string.IsNullOrWhiteSpace(item.Key) || string.IsNullOrWhiteSpace(item.Value.Name)
                || !ValidRate(item.Value.BirthsPerThousand) || !ValidRate(item.Value.DeathsPerThousand)) ||
            catalog.GovernmentAreas is null || catalog.RegionAreas is null)
            throw new InvalidDataException("Invalid historical demographic rate data.");

        var governments = scenario.Countries.Select(item => item.Id).ToHashSet(StringComparer.Ordinal);
        var regions = scenario.Countries.SelectMany(item => item.Regions.Select(region => region.Id)).ToHashSet(StringComparer.Ordinal);
        ValidateAliases(catalog.GovernmentAreas, governments, catalog.Areas);
        ValidateAliases(catalog.RegionAreas, regions, catalog.Areas);
        var evidence = catalog.Areas.ToDictionary(item => item.Key,
            item => new VitalRateEvidence(item.Key, item.Value.Name, catalog.Year, catalog.Source), StringComparer.Ordinal);
        var overrides = (security.VitalRates ?? []).Select(item => item.RegionId).ToHashSet(StringComparer.Ordinal);
        var rates = scenario.Countries.SelectMany(country => country.Regions.Select(region =>
        {
            var countryArea = catalog.GovernmentAreas.GetValueOrDefault(country.Id, country.Id);
            var regionArea = catalog.RegionAreas.GetValueOrDefault(region.Id, region.Id);
            return (Region: region.Id, Area: catalog.Areas.ContainsKey(regionArea) ? regionArea : countryArea);
        })).Where(item => !overrides.Contains(item.Region) && catalog.Areas.ContainsKey(item.Area)).Select(item =>
        {
            var area = catalog.Areas[item.Area];
            return new RegionalVitalRate(item.Region, area.BirthsPerThousand / 1_000,
                area.DeathsPerThousand / 1_000, evidence[item.Area]);
        });
        return security with { VitalRates = [.. security.VitalRates ?? [], .. rates] };
    }

    private static void ValidateAliases(Dictionary<string, string> aliases, HashSet<string> ids, Dictionary<string, AreaRate> rates)
    {
        if (aliases.Any(alias => !ids.Contains(alias.Key) || string.IsNullOrWhiteSpace(alias.Value) || !rates.ContainsKey(alias.Value)))
            throw new InvalidDataException("Invalid geographic mapping for a demographic rate.");
    }

    private static bool ValidRate(double rate) => rate >= 0 && rate <= 1_000;
}
