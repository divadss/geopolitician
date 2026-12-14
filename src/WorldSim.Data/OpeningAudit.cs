using WorldSim.Core;

namespace WorldSim.Data;

// The audit compares national aggregates. Its references are not regional observations.
internal sealed record OpeningAudit(DateOnly Opening, Dictionary<string, OpeningAudit.Source> Sources,
    Dictionary<string, OpeningAudit.Country> Countries)
{
    internal const string CzechRegionalIncome = "https://apl.czso.cz/pll/rocenka/rocenka.presmsocas?mylang=CZ&priznak=RC%25&typ=2&jak=4&jmeno_tabulka=RC07-1&rokod=1999&rokdo=2001&vystup=obrazovka";
    internal sealed record Country(Comparison AnnualOutputUsd, Comparison EducationCoverage, Comparison PurchasingPower);
    internal sealed record Comparison(string? Source, string Quality);
    internal sealed record Source(string Name, string Url, int? Year);

    public Dictionary<string, RegionalOpeningEvidence> ByRegion(Scenario opening, HistoricalRegionalOutput.Catalog? output)
    {
        var regions = new Dictionary<string, RegionalOpeningEvidence>(StringComparer.Ordinal);
        foreach (var country in opening.Countries)
        {
            if (!Countries.TryGetValue(country.Id, out var audit)) continue;
            var series = output?.Countries.GetValueOrDefault(country.Id);
            var evidence = new RegionalOpeningEvidence(Opening.Year, country.Id,
                series?.SourceUrl, Reference(audit.AnnualOutputUsd),
                Reference(audit.EducationCoverage), Reference(audit.PurchasingPower));
            foreach (var region in country.Regions)
                regions.Add(region.Id, series?.ExcludedRegions?.Contains(region.Id) == true
                    ? evidence with { OutputSource = null } : evidence);
        }
        return regions;
    }

    private OpeningReference? Reference(Comparison comparison) =>
        comparison.Source != null && Sources.TryGetValue(comparison.Source, out var source) &&
        source.Year == Opening.Year && Uri.TryCreate(source.Url, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps
            ? new(source.Name, source.Url, comparison.Quality == "Matches period reference") : null;
}
