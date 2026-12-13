namespace WorldSim.Core;

// A separate ledger keeps player changes out of births, deaths and migration.
public sealed record RegionalEffect(long Population = 0, double Remainder = 0,
    double Productivity = 1, double Crops = 1, double Births = 1, double Deaths = 1, double Wages = 1, bool StockChanged = false);

public sealed record InterventionOrder(Guid Id, Guid Branch, string Country, string Metric, long Credits,
    int Direction, int Version, string? Region = null, string? Partner = null, string? Party = null,
    bool ConfirmWar = false);
public sealed record InterventionPolicy(bool Enabled, int Version, Dictionary<string, int> Prices);
public sealed record StatChange(string Metric, double Before, double After, string Unit);
public sealed record InterventionReceipt(string EventId, DateOnly Date, long Revision, string World,
    InterventionOrder Order, bool DeclaresWar, StatChange[] Changes,
    string? RegionName = null, string? PartyName = null);
public sealed record InterventionPlan(WorldState World, InterventionReceipt Receipt);
