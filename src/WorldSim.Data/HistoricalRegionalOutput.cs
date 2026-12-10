using WorldSim.Core;

namespace WorldSim.Data;

internal static class HistoricalRegionalOutput
{
    internal sealed record Catalog(int Year, IReadOnlyDictionary<string, Series> Countries);
    internal sealed record Series(string SourceUrl, string Unit, IReadOnlyDictionary<string, double> RegionalGdp);

    public static Scenario Apply(Scenario scenario, Catalog catalog)
    {
        if (catalog.Year != scenario.Start.Year || catalog.Countries is not { Count: > 0 } ||
            catalog.Countries.Keys.Any(id => !scenario.Countries.Any(country => country.Id == id)))
            throw new InvalidDataException("Regional GDP must cover countries in the opening year.");

        var original = new Dictionary<string, double>(StringComparer.Ordinal);
        var countries = scenario.Countries.Select(country =>
        {
            if (!catalog.Countries.TryGetValue(country.Id, out var series)) return country;
            if (series is null || !Uri.TryCreate(series.SourceUrl, UriKind.Absolute, out var url) ||
                url.Scheme != Uri.UriSchemeHttps || string.IsNullOrWhiteSpace(series.Unit) ||
                series.RegionalGdp is not { } gdp || gdp.Count != country.Regions.Length ||
                country.Regions.Any(region => !gdp.TryGetValue(region.Id, out var amount) ||
                    !double.IsFinite(amount) || amount <= 0))
                throw new InvalidDataException($"Invalid opening regional GDP for {country.Id}.");

            var publishedTotal = gdp.Values.Sum();
            var modelTotal = country.Regions.Sum(region => region.MonthlyOutputMillions);
            if (!double.IsFinite(publishedTotal) || !double.IsFinite(modelTotal) || modelTotal <= 0)
                throw new InvalidDataException($"Invalid opening output total for {country.Id}.");

            foreach (var region in country.Regions)
                original.Add(region.Id, region.MonthlyOutputMillions);

            return country with
            {
                Regions = [.. country.Regions.Select(region => region with
                {
                    MonthlyOutputMillions = modelTotal * (gdp[region.Id] / publishedTotal)
                })]
            };
        }).ToArray();

        return scenario with { Countries = [.. countries], OriginalRegionalOutput = original };
    }
}
