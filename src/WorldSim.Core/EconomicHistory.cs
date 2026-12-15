using System.Text.Json;

namespace WorldSim.Core;

public sealed record TradeBaseline(double Imports, double Exports, double Investment, double Outward, double? Reserves);
public sealed record ProvincialAccounts(double Output, double Urban, long Employed, double Wage, long Nonlocal);

public static class EconomicHistory
{
    private static readonly Dictionary<string, TradeBaseline> Trade = Read<TradeBaseline>("commerce");
    private static readonly Dictionary<string, ProvincialAccounts> Provinces = Read<ProvincialAccounts>("china-provinces");

    public static TradeBaseline? Commerce(string country) => Trade.GetValueOrDefault(country);
    public static ProvincialAccounts? Province(string region) => Provinces.GetValueOrDefault(region);
    public static bool ManagedFloat(string currency, DateOnly month) =>
        currency == "CNY" && month >= new DateOnly(2005, 7, 1);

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
