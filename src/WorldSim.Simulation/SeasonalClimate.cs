using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class SeasonalClimate
{
    // One seeded wet-season anomaly per basin. Apply it separately to local
    // rainfall and river flow, without feeding seasonality into next year's draw.
    internal static double Monsoon(int seed, DateOnly month, string country)
    {
        var basin = country switch
        {
            "IND" or "NPL" or "BTN" or "BGD" or "PAK" => "South Asia",
            "VNM" or "LAO" or "PHL" or "THA" or "KHM" or "MMR" => "Southeast Asia",
            "IDN" or "MYS" or "SGP" => "Maritime",
            "LKA" => "South Asia",
            _ => null
        };
        if (basin == null) return 0;
        var season = basin == "Maritime" ? month.AddMonths(-6) : month;
        var anomaly = RandomEventCalendar.Sample(seed, new DateOnly(season.Year, 1, 1), "monsoon", basin) - .5;
        var intensity = season.Month switch { 6 or 7 or 8 or 9 => 1, 5 or 10 => .4, _ => 0 };
        return intensity * (.25 + .48 * anomaly) - .10;
    }

    // Five months of elevated risk. The same calendar applies in both directions
    // and wraps across New Year. These are seasonal averages, not storm forecasts.
    internal static double SeaRisk(IslandSupply? island, int month)
    {
        if (island == null) return 0;
        var distance = Math.Abs(month - island.PeakMonth) % 12;
        return island.Exposure * Math.Max(0, 1 - Math.Min(distance, 12 - distance) / 3d);
    }

    internal static double ExtraReserve(IslandSupply? island, int month, double drought)
    {
        if (island == null) return 0;
        // Order ahead of the roughest seas, then release the buffer for consumption.
        return island.Exposure * (.25 + .5 * drought) + 1.25 * SeaRisk(island, month + 2);
    }

    // One potential onset per 6° x 8° cell per year. Reconstruct the active episodes
    // from past seeds so a reload or a change of borders never resets the weather.
    internal static double RainDeficit(int seed, int startYear, DateOnly month, RegionDefinition region, double aridShare)
    {
        // WFP recorded a drought in the Horn in 2000. Location and magnitude are
        // estimates. The dated opening crop is already protected in FoodMarket.
        if (month.Year == 2000 && region.Id is "ET-SO" or "ET-AF") return .38;
        var row = (int)Math.Floor((region.Latitude + 90) / 6);
        var column = (int)Math.Floor((region.Longitude + 180) / 8);
        var cell = seed ^ (row * 64 + column);
        var risk = .045 + .035 * aridShare;
        var deficit = 0d;
        for (var year = Math.Max(startYear, month.Year - 3); year <= month.Year; year++)
        {
            var origin = new DateOnly(year, 1, 1);
            var draw = RandomEventCalendar.Sample(cell, origin, "climate", "drought");
            if (draw >= risk) continue;
            var onset = (int)(12 * RandomEventCalendar.Sample(cell, origin, "climate", "onset"));
            var age = (month.Year - year) * 12 + month.Month - 1 - onset;
            if (age is < 0 or >= 30) continue;
            var intensity = Math.Min(1, Math.Min((age + 1) / 4d, (30 - age) / 6d));
            deficit = Math.Max(deficit, intensity * (.26 + .20 * draw / risk));
        }
        return deficit;
    }

    // Soil and groundwater recover more slowly than a rain gauge. Only a funded
    // local water priority can soften the carry-over. It does not change rainfall.
    internal static double NextDroughtStress(double previous, double rainfall, double waterEffort)
        => Math.Clamp(.97 * previous + .11 * Math.Max(0, .9 - rainfall)
            - .10 * Math.Max(0, rainfall - 1.05) - .025 * waterEffort, 0, 1);
}
