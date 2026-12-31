using System.Text.Json;

namespace WorldSim.Core;

public sealed record TradeBaseline(double Imports, double Exports, double Investment, double Outward, double? Reserves);
internal sealed record DiamondProduction(double Carats, bool Estimated = false, double? ExportMillions = null);
public sealed record ProvincialAccounts(double Output, double Urban, long Employed, double Wage, long Nonlocal);

public sealed record DevelopmentBaseline(string Partner, double ImportShare, string Sponsor, double AnnualAidUsd,
    double ProjectShare, double PowerSales, double IndustrialLoad, bool Monsoon, double Connections, double Life, double AnnualChange);

// Model coefficients for structural change. Annual urbanization applies to rural residents.
public sealed record EmergingEconomy(double Life, double AnnualChange, double Urbanization,
    double GrowthOverlap, double Outsourcing, double Imports, double Exports, double Capital,
    double FarmExit, double Devolution, double FoodReserve, double Irrigated,
    double Connections = 0, double ElectricityGrowth = 0, double ArrivalsFactor = 1);

public sealed record AdvancedEconomy(double Life, double AnnualChange, double LaterChange, double ReserveDemand,
    double Intervention, double Devolution, double Overlap);

public static class EconomicHistory
{
    private static readonly Dictionary<string, AdvancedEconomy> AdvancedMarkets = Read<AdvancedEconomy>("advanced");
    public static AdvancedEconomy? Advanced(string country) => AdvancedMarkets.GetValueOrDefault(country);

    private static readonly Dictionary<string, EmergingEconomy> Economies = Read<EmergingEconomy>("emerging");
    public static EmergingEconomy? Emerging(string country) => Economies.GetValueOrDefault(country);

    private static readonly Dictionary<string, DevelopmentBaseline> Programs = Read<DevelopmentBaseline>("development");
    public static DevelopmentBaseline? Development(string country) => Programs.GetValueOrDefault(country);

    private static readonly Dictionary<string, DiamondProduction> DiamondSurvey = Read<DiamondProduction>("rough-diamonds");
    internal static IReadOnlyDictionary<string, DiamondProduction> RoughDiamonds => DiamondSurvey;

    private static readonly Dictionary<string, TradeBaseline> Trade = Read<TradeBaseline>("commerce");
    private static readonly Dictionary<string, ProvincialAccounts> Provinces = Read<ProvincialAccounts>("china-provinces");

    public static IEnumerable<string> TradeCountries => Trade.Keys;
    public static TradeBaseline? Commerce(string country) => Trade.GetValueOrDefault(country);
    public static ProvincialAccounts? Province(string region) => Provinces.GetValueOrDefault(region);
    public static bool Northern(string id) => id is "DNK" or "SWE" or "NOR" or "FIN" or "ISL";
    public static bool OpenMarket(string id) => Northern(id) || id is "NLD" or "BEL" or "AUT" or "IRL" or "PRT";



    // Both currency boards quote USD through the Hong Kong dollar.
    public static LocalCurrency? Local(string region) => region switch
    {
        "HKG" => new("HKD", 7.8),
        "MAC" => new("MOP", 7.8 * 1.03),
        _ => null
    };

    private static Dictionary<string, T> Read<T>(string name)
    {
        using var stream = typeof(EconomicHistory).Assembly.GetManifestResourceStream($"{name}-2000.json")!;
        return JsonSerializer.Deserialize<Dictionary<string, T>>(stream)!;
    }
}

public sealed record LocalCurrency(string Code, double UnitsPerDollar)
{
    public double Convert(double nationalAmount, double nationalRate) => nationalAmount * UnitsPerDollar / nationalRate;
}
