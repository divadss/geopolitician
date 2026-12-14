using System.Text.Json;

namespace WorldSim.Core;

// Annual counts and current USD receipts. Sector and water shares are fractions.
public sealed record Exposure(double? Arrivals = null, double? Departures = null, double? Spending = null,
    double? Agriculture = null, double? Manufacturing = null, double? Stress = null,
    double? Digital = null, double? Royalties = null, double? Electronics = null)
{
    private static readonly Dictionary<string, Exposure> Profiles = Load();
    private static readonly Exposure Unknown = new();
    public static Exposure For(string country) => Profiles.GetValueOrDefault(country, Unknown);
    public static IEnumerable<(string From, string To)> LandCrossings(Scenario scenario)
    {
        foreach (var edge in scenario.Security?.FormationNetwork?.Links ?? [])
            if (!edge.SeaCrossing && !edge.FleetOnly)
                yield return (edge.From, edge.To);
        if (scenario.Id != "world-2000") yield break;
        // Johor–Singapore Causeway and the Second Link both predate the opening.
        yield return ("MY-01", "SG-03");
        yield return ("MY-01", "SG-05");
    }

    private static Dictionary<string, Exposure> Load()
    {
        using var stream = typeof(Exposure).Assembly.GetManifestResourceStream("exposure-2000.json")!;
        return JsonSerializer.Deserialize<Dictionary<string, Exposure>>(stream, JsonSerializerOptions.Web)!;
    }
}
