using System.Text.Json;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class IrrigationModel
{
    private sealed record Survey(double Cropland = 0, double? Equipped = null, double? FarmWater = null,
        double? EstimatedCoverage = null)
    {
        internal double? Coverage => Equipped is { } area && Cropland > 0 ? Math.Min(1, area / Cropland) : EstimatedCoverage;
    }

    private static readonly Dictionary<string, Survey> Surveys = Load();
    private static Dictionary<string, Survey> Load()
    {
        using var stream = typeof(IrrigationModel).Assembly.GetManifestResourceStream("irrigation-2000.json")!;
        return JsonSerializer.Deserialize<Dictionary<string, Survey>>(stream, JsonSerializerOptions.Web)!;
    }

    internal static double? FarmWater(string country) =>
        Surveys.GetValueOrDefault(country)?.FarmWater ?? DrylandProfile.For(country)?.FarmWater;

    internal static double Coverage(RegionState region, string country) =>
        region.RuralLand?.Land.Irrigation ?? RegionalProfile.For(region.Id)?.Irrigated ??
        Surveys.GetValueOrDefault(country)?.Coverage ?? EconomicHistory.Emerging(country)?.Irrigated ?? 0;

    // Scale regional differences to the national area. To raise the mean,
    // equip the same fraction of each district's remaining rainfed area.
    internal static double[] Opening(CountryDefinition country, double[,] stocks, double fields)
    {
        var result = new double[country.Regions.Length];
        if (fields <= 0) return result;
        var target = Surveys.GetValueOrDefault(country.Id)?.Coverage;
        var fallback = target ?? EconomicHistory.Emerging(country.Id)?.Irrigated ?? .08;
        var equipped = 0d;
        foreach (var (i, region) in country.Regions.Index())
        {
            if (stocks[i, 0] <= 0) continue;
            result[i] = Math.Clamp(RegionalProfile.For(region.Id)?.Irrigated ?? fallback, 0, 1);
            equipped += result[i] * stocks[i, 0];
        }
        if (target is not { } ratio) return result;
        var mean = Math.Clamp(equipped / fields, 0, 1);
        for (var i = 0; i < result.Length; i++)
        {
            if (stocks[i, 0] <= 0) continue;
            if (mean > ratio) result[i] *= ratio / mean;
            else if (mean < ratio) result[i] += (1 - result[i]) * (ratio - mean) / (1 - mean);
        }
        return result;
    }

    // Converting pasture to fields does not build canals. Retain the equipped
    // hectares first when retiring marginal land, up to the fields still in use.
    internal static double AfterPlanting(double equipped, double fields) =>
        fields <= 0 ? 0 : Math.Clamp(equipped / fields, 0, 1);

    // Metered farm pumps are already in the agricultural account. Estimate
    // the share serving other users separately in the public water network.
    internal static double NetworkPower(double pumping, double farmWater, bool metered) =>
        .025 * pumping * (metered ? 1 - Math.Clamp(farmWater, 0, 1) : 1);

    internal static double FarmPower(double agricultural, double load, double normal, double measured)
    {
        var limit = Math.Min(agricultural, .028 * load);
        return agricultural - Math.Clamp(normal, 0, limit) + Math.Clamp(measured, 0, limit);
    }

    // A stressed public water network affects the community harvest once.
    // Irrigation protects against prolonged drought only where pumps can run.
    internal static double LocalHarvest(double rainfall, double stress, double warming, double drought,
        double coverage, double shortage, double groundwater)
    {
        var protection = coverage * (1 - shortage) * Math.Sqrt(groundwater);
        return Math.Clamp(1 + .03 * (rainfall - 1) - .085 * stress - .007 * warming
            - .15 * drought * (1 - protection), .67, 1.03);
    }

    internal static double HarvestFactor(double coverage, double shortage) =>
        1 - .32 * Math.Clamp(coverage, 0, 1) * Math.Clamp(shortage, 0, 1);
}
