using System.Collections.Immutable;

namespace WorldSim.Core;

// A separate ledger keeps player changes out of births, deaths and migration.
public sealed record RegionalEffect(long Population = 0, double Remainder = 0,
    double Productivity = 1, double Crops = 1, double Births = 1, double Deaths = 1, double Wages = 1, bool StockChanged = false,
    double Construction = 1, double SchoolPlaces = 1, double MedicalStaff = 1, double Beds = 1,
    ImmutableDictionary<string, int>? Seats = null, ImmutableDictionary<string, double>? PortFood = null)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public double CareEfficiency { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public double TeachingEfficiency { get; init; }
}

public sealed record NationalEffect(double Admissions = 1, double LoanPremium = 0, double Retraining = 1);
public sealed record InterventionTarget(string Metric, string Id, string Name, string Region, int? OpeningSeats = null);

public sealed record InterventionOrder(Guid Id, Guid Branch, string Country, string Metric, long Credits,
    int Direction, int Version, string? Region = null, string? Partner = null, string? Party = null,
    bool ConfirmWar = false, string? Target = null);
public sealed record InterventionPolicy(bool Enabled, int Version, Dictionary<string, int> Prices);
public sealed record StatChange(string Metric, double Before, double After, string Unit);
public sealed record InterventionReceipt(string EventId, DateOnly Date, long Revision, string World,
    InterventionOrder Order, bool DeclaresWar, StatChange[] Changes,
    string? RegionName = null, string? PartyName = null, string? TargetName = null);
public sealed record InterventionPlan(WorldState World, InterventionReceipt Receipt);
