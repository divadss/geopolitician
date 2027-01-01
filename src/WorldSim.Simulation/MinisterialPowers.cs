using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

// Budget limits refer to a share of the source chapter. A ministry can
// request funds only for its own services. Finance can rebalance the whole law.
public sealed record Portfolio(string Role, int BasePercent, int TransferLimit, string[] Chapters,
    string? Emergency = null, int ReliefLimit = 0, bool Priority = false)
{
    private static readonly string[] CoreMinistries = ["Finance", "Social affairs", "Administration", "Education", "Foreign affairs"];
    internal static readonly Portfolio[] Ministries =
    [
        new("Finance", 46, 20, []),
        new("Defence", 42, 10, ["Defence"]),
        new("Foreign affairs", 38, 0, []),
        new("Interior", 34, 8, ["PublicOrder"], "services", 3),
        new("Economy", 30, 9, ["Economy"], "power", 3),
        new("Administration", 26, 6, ["Administration"], Priority: true),
        new("Healthcare", 22, 7, ["Healthcare"], "services", 2),
        new("Transport", 18, 6, ["Maintenance", "Construction"], Priority: true),
        new("Social affairs", 14, 5, ["Benefits"], "food", 2),
        new("Education", 10, 4, ["Education"], Priority: true),
        new("Research", 6, 3, ["Research"])
    ];

    public static Portfolio? For(string role) => Ministries.FirstOrDefault(m => m.Role == role);

    internal int Share(ExecutivePowers powers, bool countersign)
    {
        if (countersign) return BasePercent;
        var power = Role switch
        {
            "Finance" => powers.Taxes,
            "Foreign affairs" => powers.Treaty,
            "Defence" or "Administration" or "Interior" => Power.Decide,
            _ when Priority => Power.Decide,
            _ => powers.Budget
        };
        return BasePercent + (power switch { Power.Decide => 2, Power.Consent => 1, _ => 0 });
    }

    internal bool Allows(string action) => action switch
    {
        "budget" => TransferLimit > 0,
        "prioritize" => Priority,
        "emergency" => Emergency != null,
        "tax" => Role == "Finance",
        "levy" => Role == "Finance",
        "posture" or "staff" or "serviceFocus" or "operationalReserve" or "mobilization" or "service" or "doctrine" or "front" or "procurement" or "recruitment" => Role == "Defence",
        "strategy" => Role == "Economy",
        "border" => Role == "Interior",
        "rationing" => Role == "Social affairs",
        "tradeCase" => Role is "Economy" or "Foreign affairs",
        "audit" => Role is "Administration" or "Interior",
        "delegation" or "intelligence" => Role == "Defence",
        "treaty" or "peace" => Role == "Foreign affairs",
        _ => false
    };

    // Preserve the coalition and the five existing appointments in older
    // campaigns. A constitutionally sized council keeps its actual seats.
    internal static ImmutableArray<Minister> Expand(ImmutableArray<Minister> cabinet, CountryState country,
        CountryDefinition definition)
    {
        if (cabinet.Length != 5 || country.PublicAccounts == null || country.Institutions is not { HasState: true } institutions ||
            Legislation.Current(institutions).Council ||
            (institutions.Government?.Charter ?? definition.Charter)?.Sharing != null) return cabinet;
        if (!CoreMinistries.All(id => cabinet.Any(m => m.Office == id)))
            return cabinet;
        var offices = cabinet.ToDictionary(m => m.Office);
        var result = cabinet.ToBuilder();
        foreach (var ministry in Ministries)
        {
            if (offices.ContainsKey(ministry.Role)) continue;
            var predecessor = ministry.Role switch
            {
                "Research" => "Education",
                "Healthcare" => "Social affairs",
                "Economy" or "Transport" => "Finance",
                _ => "Administration"
            };
            result.Add(offices[predecessor] with { Office = ministry.Role, Name = "" });
        }
        return result.ToImmutable();
    }
}
