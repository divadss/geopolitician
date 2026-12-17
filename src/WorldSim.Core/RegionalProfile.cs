using System.Text.Json;

namespace WorldSim.Core;

public sealed record RegionalProfile(string Area, double? Income, double? Unemployment, double? Activity,
    double? Industry, int? Beds, int? Visits, long? NationalVisits, double? Stay, string? Island, bool Resort, bool Allocated, double? Urban = null, double? Irrigated = null, string? Sector = null, double? Output = null,
    double Research = 1, double AnnualPopulationTrend = 0, double? Farm = null)
{
    private static readonly Dictionary<string, RegionalProfile> Catalog = Load();
    public static RegionalProfile? For(string region) => Catalog.GetValueOrDefault(region) ?? AmericanState.For(region)?.Profile;
    public static bool RegionalMarket(string country) => country is
        "THA" or "MYS" or "LAO" or "KHM" or "MMR" or "VNM" or "IDN" or "PHL" or "TUR" or "LKA" or "SGP";
    public static bool LargeMarket(string country) => RegionalMarket(country) ||
        ExporterProfile.For(country)?.Gulf == true || country is "USA" or "CAN" or "BRA" or "AUS" or "MEX" or "IND" or "CHN" or "RUS";

    // A regional production estimate alone does not imply a dense
    // domestic passenger network or large labour catchment.
    public static bool ModelRegions(string country) => LargeMarket(country) ||
        country is "IRN" or "DZA" or "AZE" or "EGY" or "IRQ" or "UZB" or "PAK" or "SYR" or "TUR";

    // Broad regional clusters where comparable state accounts are missing. These are estimates.
    public static string? Specialization(string id) => Catalog.GetValueOrDefault(id)?.Sector ?? AmericanState.For(id)?.Sector ?? ExporterProfile.LocalSector(id) ?? id switch
    {
        "IRN-3216" or "DZ-16" or "EG-C" or "TR-34" or "IQ-BG" or "UZ-TK" or "SY-DI" or "PK-IS" => "Finance",
        "IR-10" or "IR-06" or "DZ-30" or "AZ-BA" or "IQ-BA" or "UZ-QA" => "Energy",
        "IR-04" or "IR-01" or "TR-16" or "TR-41" or "EG-ALX" or "PK-SD" => "Vehicles",
        "IR-26" or "IR-30" or "EG-LX" or "TR-07" => "Tourism",
        "IR-13" or "IR-19" or "IR-21" or "IR-27" or "IR-31" or "EG-BH" or "PK-PB" => "Agriculture",
        "IR-15" or "IR-25" => "Mining",
        "CA-AB" or "CA-NT" or "CA-NL" or "AU-WA" or "AU-NT" or "BR-PA" or "RU-KHM" or "RU-YAN"
            or "RU-TYU" or "CN-SX" or "MX-CAM" or "IN-JH" => "Mining",
        "CA-ON" or "BR-SP" or "MX-NLE" or "MX-COA" or "IN-TN" or "RU-SAM" or "AU-VIC" => "Vehicles",
        "CA-BC" or "CA-QC" or "IN-KA" or "IN-TG" or "CN-BJ" or "RU-SPE" => "IT and communications",
        "CN-GD" or "CN-JS" or "MX-BCN" or "BR-AM" => "Electronics",
        "AUS-2654" or "AU-ACT" or "MX-DIF" or "BR-DF" or "IN-MH" or "IN-DL" or "RU-MOS"
            or "CN-SH" => "Finance",
        "AU-QLD" or "BR-RJ" or "MX-ROO" or "MX-BCS" or "IN-GA" or "RU-KDA" or "CN-HI" => "Tourism",
        "CA-SK" or "CA-MB" or "BR-MT" or "BR-MS" or "IN-PB" or "MX-SIN" or "RU-ALT" or "CN-HA" => "Agriculture",
        _ => null
    };

    public static RegionalProfile Estimate(RegionDefinition region)
    {
        var sector = Specialization(region.Id);
        var urban = region.OpeningUrban ?? Math.Clamp(Math.Log10(1 + region.Population /
            Math.Max(1, region.AreaKm2)) / 3.2, .08, .97);
        var income = (.68 + .52 * urban) * (sector switch
        {
            "Finance" => 1.65,
            "IT and communications" or "Mining" => 1.35,
            "Energy" => 2.1,
            "Electronics" or "Vehicles" => 1.22,
            "Agriculture" => .88,
            _ => 1
        });
        var industry = sector switch
        {
            "Mining" or "Vehicles" or "Electronics" => .43,
            "Energy" => .68,
            "Finance" or "Tourism" => .13,
            _ => .21 + .09 * urban
        };
        return new(region.Id, income, null, null, industry, null, null, null, null, null, sector == "Tourism", false);
    }

    private static Dictionary<string, RegionalProfile> Load()
    {
        using var stream = typeof(RegionalProfile).Assembly.GetManifestResourceStream("regions-2000.json")!;
        var catalog = JsonSerializer.Deserialize<Dictionary<string, RegionalProfile>>(stream, JsonSerializerOptions.Web)!;
        using var regional = typeof(RegionalProfile).Assembly.GetManifestResourceStream("regional-markets-2000.json")!;
        foreach (var (id, profile) in JsonSerializer.Deserialize<Dictionary<string, RegionalProfile>>(regional, JsonSerializerOptions.Web)!)
            catalog.Add(id, profile);
        using var north = typeof(RegionalProfile).Assembly.GetManifestResourceStream("north-sea-2000.json")!;
        foreach (var (id, profile) in JsonSerializer.Deserialize<Dictionary<string, RegionalProfile>>(north, JsonSerializerOptions.Web)!)
        {
            if (profile.Output is not > 0) throw new InvalidDataException($"Missing regional account for {id}.");
            catalog[id] = catalog.TryGetValue(id, out var current)
                ? current with { Output = profile.Output, Sector = profile.Sector, Industry = current.Industry ?? profile.Industry }
                : profile;
        }
        using var japan = typeof(RegionalProfile).Assembly.GetManifestResourceStream("japan-2000.json")!;
        foreach (var (id, profile) in JsonSerializer.Deserialize<Dictionary<string, RegionalProfile>>(japan, JsonSerializerOptions.Web)!)
            catalog.Add(id, profile);
        using var venezuela = typeof(RegionalProfile).Assembly.GetManifestResourceStream("venezuela-2000.json")!;
        foreach (var (id, profile) in JsonSerializer.Deserialize<Dictionary<string, RegionalProfile>>(venezuela, JsonSerializerOptions.Web)!)
            catalog.Add(id, profile);
        using var brazil = typeof(RegionalProfile).Assembly.GetManifestResourceStream("brazil-2000.json")!;
        foreach (var (id, profile) in JsonSerializer.Deserialize<Dictionary<string, RegionalProfile>>(brazil, JsonSerializerOptions.Web)!)
            catalog.Add(id, profile);
        using var swiss = typeof(RegionalProfile).Assembly.GetManifestResourceStream("swiss-2000.json")!;
        foreach (var (id, profile) in JsonSerializer.Deserialize<Dictionary<string, RegionalProfile>>(swiss, JsonSerializerOptions.Web)!)
            catalog.Add(id, profile);
        using var provinces = typeof(RegionalProfile).Assembly.GetManifestResourceStream("south-africa-2000.json")!;
        foreach (var (id, profile) in JsonSerializer.Deserialize<Dictionary<string, RegionalProfile>>(provinces, JsonSerializerOptions.Web)!)
            catalog.Add(id, profile);
        return catalog;
    }
}
