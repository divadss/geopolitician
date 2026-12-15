namespace WorldSim.Core;

// WDI ER.H2O.FWAG.ZS, 2000. Buffer months and end-user price ceilings are estimates.
public sealed record DrylandProfile(double FarmWater, double Buffer, double? PowerCeiling)
{
    private static readonly Dictionary<string, DrylandProfile> Profiles = new()
    {
        ["IRN"] = new(.938, 1.65, .71),
        ["DZA"] = new(.607, 1.45, .81),
        ["EGY"] = new(.864, 1.60, .76),
        ["AZE"] = new(.900, 1.35, .85),
        ["KAZ"] = new(.667, 1.40, null),
        ["UZB"] = new(.909, 1.50, .79),
        ["SAU"] = new(.877, 1.50, .74),
        ["IRQ"] = new(.788, 1.30, .77),
        ["SYR"] = new(.875, 1.40, .80),
        ["PAK"] = new(.943, 1.35, null),
        ["TUR"] = new(.800, 1.25, null)
    };

    public static DrylandProfile? For(string id) => Profiles.GetValueOrDefault(id);
}
