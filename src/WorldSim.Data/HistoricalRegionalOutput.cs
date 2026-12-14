using WorldSim.Core;

namespace WorldSim.Data;

internal static class HistoricalRegionalOutput
{
    internal sealed record Catalog(int Year, IReadOnlyDictionary<string, Series> Countries);
    internal sealed record Series(string SourceUrl, string Unit, IReadOnlyDictionary<string, double> RegionalGdp,
        string[]? ExcludedRegions = null);

    public static Scenario Apply(Scenario scenario, Catalog catalog)
    {
        if (catalog.Year != scenario.Start.Year || catalog.Countries is not { Count: > 0 } ||
            catalog.Countries.Keys.Any(id => !scenario.Countries.Any(country => country.Id == id)))
            throw new InvalidDataException("Regional GDP must cover countries in the opening year.");

        var original = new Dictionary<string, double>(StringComparer.Ordinal);
        var countries = scenario.Countries.Select(country =>
        {
            if (!catalog.Countries.TryGetValue(country.Id, out var series)) return country;
            var excluded = series?.ExcludedRegions ?? [];
            if (series is null || !Uri.TryCreate(series.SourceUrl, UriKind.Absolute, out var url) ||
                url.Scheme != Uri.UriSchemeHttps || string.IsNullOrWhiteSpace(series.Unit) ||
                series.RegionalGdp is not { Count: > 0 } gdp || gdp.Count + excluded.Length != country.Regions.Length ||
                country.Regions.Any(region => excluded.Contains(region.Id)
                    ? gdp.ContainsKey(region.Id)
                    : !gdp.TryGetValue(region.Id, out var amount) || !double.IsFinite(amount) || amount <= 0))
                throw new InvalidDataException($"Invalid opening regional GDP for {country.Id}.");

            var publishedTotal = gdp.Values.Sum();
            // Only redistribute existing output within the statistical territory.
            var modelTotal = country.Regions.Where(region => gdp.ContainsKey(region.Id)).Sum(region => region.MonthlyOutputMillions);
            if (!double.IsFinite(publishedTotal) || !double.IsFinite(modelTotal) || modelTotal <= 0)
                throw new InvalidDataException($"Invalid opening output total for {country.Id}.");

            // Assign the floating-point remainder to the last region. In currencies
            // such as the 2000 Turkish lira the national sum spans billions of units.
            var regions = country.Regions.ToBuilder();
            var allocated = 0d;
            var remaining = gdp.Count;
            for (var i = 0; i < regions.Count; i++)
            {
                var region = regions[i];
                if (!gdp.TryGetValue(region.Id, out var published)) continue;
                original.Add(region.Id, region.MonthlyOutputMillions);
                var amount = --remaining == 0 ? modelTotal - allocated : modelTotal * (published / publishedTotal);
                if (amount <= 0) throw new InvalidDataException($"Invalid GDP share for {region.Id}.");
                regions[i] = region with { MonthlyOutputMillions = amount };
                allocated += amount;
            }
            return country with { Regions = regions.ToImmutable() };
        }).ToArray();

        return scenario with { Countries = [.. countries], OriginalRegionalOutput = original };
    }
}
