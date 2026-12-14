using System.Text.Json;
using WorldSim.Core;

namespace WorldSim.Data;

internal sealed partial class WorldCalibration
{
    private static Scenario CivilInputs(Scenario world, string path)
    {
        if (world.Id != "world-2000" || !world.GlobalCalibration || world.OpeningCalibrationCatalog != "opening-calibration-2000.json")
            return world;
        var file = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path))!, "..", "catalogs", "civil-calibration-2000.json");
        // A reduced scenario can omit the supplemental catalog. Still validate
        // all observations whenever the supplement is supplied.
        if (!File.Exists(file)) return world;
        using var stream = File.OpenRead(file);
        var data = JsonSerializer.Deserialize<CivilCalibration>(stream, ScenarioLoader.JsonOptions)
            ?? throw new InvalidDataException("Missing civil observations.");
        if (data.Satisfaction.Values.Any(score => score is < 0 or > 100) ||
            data.WaterServices.Values.Any(row => new[] { row.PublicSupply, row.Collection, row.Treated, row.UrbanTreatment, row.Tertiary }
                .Any(observation => observation is { Year: < 1999 or > 2001 } or { Share: < 0 or > 1 })) ||
            data.Homes.Values.Any(n => n < 0) || data.Registered.Any(r => r.From == r.To || r.Annual <= 0) ||
            data.Permits.Length != 3 || data.Permits.Any(n => n < 0) ||
            data.Transit.Values.Any(rows => rows.Length != 2 || rows.Where((row, i) =>
                row.Year != 2000 + i || row.AnnualTrips <= 0 || row.FareCoverage is < 0 or > 1).Any()) ||
            data.Japan.Any(j => j.Finances is < 0 or > 1 || j.Nonfinancial is < 0 or > 1 || j.Happiness is < 0 or > 1) ||
            data.VitalProfiles.Values.Any(rows => rows.Length != 6 ||
                rows.Where((row, i) => row.Year != 2000 + i || row.Exposure.Length != 9 ||
                    row.Exposure.Any(n => n < 0) || row.Exposure.Sum() <= 0 || row.Mortality.Length != 18 ||
                    row.Mortality.Any(m => m is < 0 or > 1) || row.Mortality.Sum() <= 0).Any()))
            throw new InvalidDataException("Invalid civil observations.");
        return world with
        {
            Civil = data,
            Countries = [.. world.Countries.Select(country => country.Opening is { } current &&
                data.Satisfaction.TryGetValue(country.Id, out var value)
                ? country with
                {
                    Opening = current with { Satisfaction = value },
                    // HistoricalWorldLoader copies the national opening into each
                    // member region. Replace that inherited score there as well.
                    Regions = [.. country.Regions.Select(r => r.Opening is { } regional &&
                        regional.Satisfaction == current.Satisfaction
                        ? r with { Opening = regional with { Satisfaction = value } }
                        : r)]
                }
                : country)]
        };
    }

    private long AvailablePlaces(RegionDefinition region) =>
        _world.Civil?.Homes.GetValueOrDefault(region.Id, Math.Max(1L, region.Population / 40)) ??
        Math.Max(1L, region.Population / 40);

    // Registration totals cover both countries. Split the unassigned monthly
    // demand by population and distance, retaining authored routes first.
    private IEnumerable<MigrationRoute> RegisteredRoutes(MigrationDefinition original)
    {
        foreach (var flow in _world.Civil?.Registered ?? [])
        {
            var origin = _nations.FirstOrDefault(n => n.Id == flow.From);
            var target = _nations.FirstOrDefault(n => n.Id == flow.To);
            if (origin == null || target == null) continue;
            var prior = original.Routes.Where(r => _owners[r.FromRegionId].Id == flow.From &&
                _owners[r.ToRegionId].Id == flow.To).ToArray();
            var remaining = (int)Math.Round(flow.Annual / 12d) - prior.Sum(r => r.BaseMonthlyDemand);
            if (remaining <= 0) continue;
            var pairs = (from a in origin.Country.Regions
                         from b in target.Country.Regions
                         where !prior.Any(r => r.FromRegionId == a.Id && r.ToRegionId == b.Id)
                         select (From: a.Id, To: b.Id, Weight: (double)a.Population * b.Population /
                             Math.Max(1, Distance(a, b)))).ToArray();
            var total = pairs.Sum(p => p.Weight);
            if (total <= 0) continue;
            var running = 0d;
            var assigned = 0;
            foreach (var pair in pairs)
            {
                running += pair.Weight;
                var cumulative = (int)Math.Round(remaining * running / total);
                var count = cumulative - assigned;
                assigned = cumulative;
                if (count > 0) yield return new("registered-" + pair.From + "-to-" + pair.To,
                    pair.From, pair.To, count * 2, count);
            }
        }
    }
}
