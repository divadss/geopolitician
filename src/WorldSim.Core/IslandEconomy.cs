namespace WorldSim.Core;

// World 2000 opening parameters. Food uses months of consumption, fuel uses days.
// Sites are economic catchments in the existing atlas, not new administrative areas.
public sealed record IslandEconomy(double FoodMonths, int FuelDays, int Stay, double Atoll,
    double ReefDependence, double DomesticGrowth, double ContractShare = .07)
{
    private static readonly Dictionary<string, IslandEconomy> Profiles = new()
    {
        ["PLW"] = new(3, 55, 6, .18, .90, .027, .62),
        ["FSM"] = new(3, 51, 7, .35, .50, -.012, .21),
        ["MHL"] = new(3.2, 50, 7, 1, .52, .008, .24),
        ["KIR"] = new(3.5, 65, 8, .97, .44, -.025),
        ["TUV"] = new(3.4, 60, 7, 1, .33, -.006),
        ["NRU"] = new(3, 52, 5, .47, .12, -.055, .36),
        ["COK"] = new(2.5, 45, 9, .34, .74, .038),
        ["NIU"] = new(3, 56, 8, .32, .62, -.003),
        ["MDV"] = new(2.2, 40, 8, 1, .94, .038, .37),
        ["SYC"] = new(2.3, 42, 10, .12, .68, -.032, .27),
        ["VUT"] = new(2, 44, 7, .14, .56, -.007),
        ["TON"] = new(2.1, 46, 9, .44, .42, .003),
        ["WSM"] = new(2, 40, 9, .1, .36, .045),
        ["FJI"] = new(1.7, 35, 7, .12, .48, .008)
    };

    public static IslandEconomy? For(string id) => Profiles.GetValueOrDefault(id);

    public static string? Issuer(string unit) => unit switch
    {
        "SIM-PLW" or "SIM-MHL" or "SIM-FSM" => "USD",
        "SIM-NRU" or "SIM-TUV" or "SIM-KIR" => "AUD",
        "SIM-NIU" or "SIM-COK" => "NZD",
        _ => null
    };

    public static bool Compact(string id) => id is "PLW" or "MHL" or "FSM";

    public static bool LabourAccess(string from, string to) => to == "USA" && Compact(from);

    public static double RouteWeight(string destination, string origin) => (destination, origin) switch
    {
        ("PLW", "JPN") => 3,
        ("PLW", "TWN" or "KOR" or "PHL") => 7,
        ("PLW", "USA") => .7,
        ("PLW", _) => .18,
        ("FSM" or "MHL", "USA" or "JPN" or "PHL") => 4,
        ("MDV" or "SYC", "DEU" or "GBR" or "ITA" or "FRA") => 2.4,
        ("COK" or "NIU" or "TON" or "WSM" or "FJI" or "VUT", "AUS" or "NZL") => 6,
        _ => 1
    };
}
