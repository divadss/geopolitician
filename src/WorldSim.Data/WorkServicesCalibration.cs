using System.Text.Json;
using WorldSim.Core;

namespace WorldSim.Data;

internal sealed class WorkServicesCalibration(IReadOnlyDictionary<string, WorkServicesCalibration.Observation> regions)
{
    internal sealed record Observation(string RegionId, double? IndustrialJobShare = null, double? MonthlyHoursPerJob = null,
        double? MonthlyWageIndex = null, int? AnnualSchoolEntrants = null, int? AnnualSchoolPlaces = null,
        double? IntakeTeachers = null, double? CurativeBeds = null, long AirportPassengers = 0, long PortCargoTonnes = 0);

    public static WorkServicesCalibration Load(string? file, string scenarioPath)
    {
        if (file is null) return new(new Dictionary<string, Observation>());
        if (file != Path.GetFileName(file) || string.IsNullOrWhiteSpace(file)) throw new InvalidDataException("Invalid work and services catalog filename.");
        var catalog = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(scenarioPath))!, "..", "catalogs", file);
        using var stream = File.OpenRead(catalog);
        var rows = JsonSerializer.Deserialize<Observation[]>(stream, ScenarioLoader.JsonOptions)
            ?? throw new InvalidDataException("Missing work and services observations.");
        if (rows.Any(row => string.IsNullOrWhiteSpace(row.RegionId) || row.IndustrialJobShare is < 0 or > 1 ||
                row.MonthlyHoursPerJob is <= 0 or > 240 || row.MonthlyWageIndex is <= 0 || row.CurativeBeds is < 0 ||
                row.AnnualSchoolEntrants is < 0 || row.AnnualSchoolPlaces is < 0 || row.IntakeTeachers is < 0 ||
                row.AirportPassengers < 0 || row.PortCargoTonnes < 0))
            throw new InvalidDataException("Invalid work and services observation.");
        return new(rows.ToDictionary(item => item.RegionId, StringComparer.Ordinal));
    }

    public CountryDefinition CalibrateLabor(CountryDefinition country)
    {
        var observations = country.Regions.Where(region => regions.GetValueOrDefault(region.Id) is
        { IndustrialJobShare: not null, MonthlyHoursPerJob: not null, MonthlyWageIndex: not null }).ToArray();
        if (observations.Length == 0) return country;
        double ResidentsAtWork(RegionDefinition region)
        {
            var opening = region.Opening ?? country.Opening ?? OpeningStatistics.Default;
            return region.Population * opening.Employment * opening.LaborForceShare;
        }
        var baselineWage = observations.Sum(region => region.MonthlyOutputMillions) /
            Math.Max(1, observations.Sum(ResidentsAtWork));
        var labor = observations.ToDictionary(region => region.Id, region =>
        {
            var row = regions[region.Id];
            var wageRatio = row.MonthlyWageIndex!.Value * baselineWage * ResidentsAtWork(region) / region.MonthlyOutputMillions;
            return new RegionalLaborBaseline(row.IndustrialJobShare!.Value, row.MonthlyHoursPerJob!.Value,
                Math.Clamp(wageRatio, 0.6, 1.35), region.Labor?.ReferenceMonthlyHoursPerJob ?? region.Labor?.MonthlyHoursPerJob);
        }, StringComparer.Ordinal);
        var wageScale = observations.Sum(region => region.MonthlyOutputMillions * labor[region.Id].WageMultiplier) /
            observations.Sum(region => region.MonthlyOutputMillions);
        return country with
        {
            Regions = [.. country.Regions.Select(region => labor.TryGetValue(region.Id, out var baseline)
                ? region with { Labor = baseline with { WageMultiplier = baseline.WageMultiplier / wageScale } } : region)]
        };
    }

    public ServiceCapacityDefinition? School(string id, int pupilsPerTeacher) => regions.GetValueOrDefault(id) is
    { AnnualSchoolEntrants: { } entrants, AnnualSchoolPlaces: { } places, IntakeTeachers: { } teachers }
        ? new(entrants, entrants, places, teachers, pupilsPerTeacher, 0.13) : null;

    public double? CurativeBeds(string id) => regions.GetValueOrDefault(id)?.CurativeBeds;

    public ServiceCapacityDefinition? Hospital(string id, long inhabitants, double coverage, double stayDays, int? estimatedBeds)
    {
        if ((CurativeBeds(id) ?? estimatedBeds) is not { } beds) return null;
        // Estimate completed inpatient stays from the bed stock and typical occupancy and length of stay.
        var physical = (int)Math.Round(beds * (365d / 12) * 0.85 / stayDays);
        var demand = (int)Math.Round(inhabitants * 0.013);
        var funded = (int)Math.Round(demand * Math.Clamp(coverage, 0.15, 1));
        return new(demand, funded, physical, physical / 10d, 10, 0.1);
    }

    public long AirportPassengers(string id) => regions.GetValueOrDefault(id)?.AirportPassengers ?? 0;

    public double PortCapacityFactor(string id)
    {
        var tonnes = regions.GetValueOrDefault(id)?.PortCargoTonnes ?? 0;
        return tonnes > 0 ? Math.Clamp(Math.Sqrt(tonnes / 10_000_000d), 0.65, 2.5) : 1;
    }
}
