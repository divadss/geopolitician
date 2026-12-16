using System.Text.Json;

namespace WorldSim.Core;

public sealed record RuralProfile(double? Farm, double? Industry, double? Services, double? Electricity,
    double? Water, double[]? Mortality, double? FarmOutput)
{
    private static readonly Dictionary<string, RuralProfile> Catalog = Load();
    private static Dictionary<string, RuralProfile> Load()
    {
        using var stream = typeof(RuralProfile).Assembly.GetManifestResourceStream("rural-2000.json")!;
        return JsonSerializer.Deserialize<Dictionary<string, RuralProfile>>(stream, JsonSerializerOptions.Web)!;
    }

    public static RuralProfile? For(string country) => Catalog.GetValueOrDefault(country);

    // Share of production per farm worker relative to national output per worker.
    public double Productivity => Farm is > 0 && FarmOutput is > 0 ? Math.Clamp(FarmOutput.Value / Farm.Value, .06, 3) : 1;
    public double Smallholders => Math.Clamp(((Farm ?? 0) - .12) / .63, 0, 1) * Math.Clamp(1.2 - Productivity, 0, 1);

    public static double RegionalIncome(RegionDefinition region)
    {
        var urban = region.OpeningUrban ?? .3;
        var density = Math.Log10(1 + region.Population / Math.Max(1, region.AreaKm2));
        return region.Id switch
        {
            "UG-CENTRAL" => 1.53,
            "UG-EASTERN" => .82,
            "UG-NORTHERN" => .61,
            "UG-WESTERN" => 1.02,
            _ => Math.Clamp(.51 + 1.28 * urban + .105 * density, .48, 2.45)
        };
    }

    // Month of the wettest part of the growing season, with optional second rains.
    public static (int First, int Second) Rains(string country, RegionDefinition region) => country switch
    {
        "RUS" when region.Latitude < 48 => (5, 0),
        "RUS" when region.Latitude >= 58 || region.Longitude > 75 => (7, 0),
        "RUS" => (6, 0),
        "UGA" when region.Id == "UG-NORTHERN" => (7, 0),
        "UGA" or "RWA" or "BDI" => (4, 10),
        "KEN" when region.Latitude < 1.5 => (4, 11),
        "TZA" when region.Latitude > -5 => (4, 11),
        "TZA" or "MWI" or "ZMB" or "ZWE" or "MOZ" or "MDG" or "AGO" => (1, 0),
        "ETH" or "SSD" or "SDN" or "MLI" or "NER" or "BFA" or "SEN" or "TCD" => (8, 0),
        "NGA" or "GHA" or "CIV" or "BEN" or "TGO" when region.Latitude < 8 => (6, 10),
        "THA" when region.Latitude < 11 => (5, 11),
        "THA" or "KHM" or "VNM" or "LAO" => (9, 0),
        "MYS" or "IDN" => (1, 11),
        "LKA" => (5, 10),
        "IND" or "BGD" or "NPL" or "PAK" or "MMR" or "PHL" => (7, 0),
        _ => (0, 0)
    };

    public static double Season((int First, int Second) rains, int month)
    {
        if (rains.First == 0) return 0;
        double Wave(int peak) => Math.Cos((month - peak) * Math.PI / 6);
        return rains.Second == 0 ? .29 * Wave(rains.First) :
            .25 * (Math.Max(Wave(rains.First), Wave(rains.Second)) - .61) * 1.6;
    }
}

public sealed record RuralConditions(double? Electricity, double? DrinkingWater, long UnderFiveDeaths,
    double? UnderFiveRisk, double OwnConsumption, double LowerCoverage, double MiddleCoverage, double UpperCoverage,
    string? Gateway, double TransitAvailability);
