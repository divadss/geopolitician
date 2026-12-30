using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace WorldSim.Core;

// Mineral accounts use tonnes throughout. Public stocks are ring-fenced WITHIN inventory.
// Recovered scrap bypasses raw stores. Used measures primary feedstock only.
public sealed record MaterialUse(double RefiningCapacity, double Recycled, double Substituted,
    double StrategicStock, int TargetDays, double Released, double CriticalDemand, double CriticalUsed,
    double DefenceDemand, double DefenceDelivered, double ComponentOutput, int ShortageMonths)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool CoordinatedCut { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double Quota { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Emergency { get; init; }
}

// The buyer owns the record. A contract with zero delivered still has a legal term.
public sealed record MineralDelivery(string Supplier, double Contract, DateOnly Until,
    double Delivered, double Spot, string Route, double Diverted = 0);

public sealed record MineSite(string Region, double Initial, double Annual, double Grade,
    double Geological, double Economic, double Capacity, double Output, double Discovery,
    double Pollution, double Opposition, int LossMonths, int BuildMonths, double Project,
    double Modernisation, string? Investor = null, double ForeignShare = 0, bool Nationalised = false,
    bool Occupied = false, double Quality = 1, bool Finite = false);

public sealed record MineralDirective(string Mineral, int? TargetDays = null, int ExportPercent = 100,
    string? Embargo = null, bool EmergencyMandate = false, double ExplorationUsd = 0, double ExpansionUsd = 0,
    long Mandate = 0, int Term = 0, bool Takeover = false);

public sealed partial record MineralAccount
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public MaterialUse? Processing { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public ImmutableArray<MineSite> Sites { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public ImmutableArray<MineralDelivery> Deliveries { get; init; }
    [JsonIgnore]
    public double Coverage => Demand <= 0 ? 1 :
        Math.Clamp((Used + (Processing?.Recycled ?? 0) + (Processing?.Substituted ?? 0)) / Demand, 0, 1);
    [JsonIgnore]
    public double CivilCoverage => Processing is not { CriticalDemand: > 0 } p ? Coverage :
        Demand <= p.CriticalDemand ? 1 : Math.Clamp((Demand * Coverage - p.CriticalUsed) / (Demand - p.CriticalDemand), 0, 1);
    [JsonIgnore] public double StockDays => Demand > 0 ? Inventory * 30 / Demand : 0;
    [JsonIgnore]
    public double Dependence => Deliveries.IsDefaultOrEmpty || Demand <= 0 ? 0 :
        Math.Min(1, Deliveries.Max(d => d.Delivered) / Math.Max(Imported, Demand));
    [JsonIgnore] public bool Critical => Demand > 0 && (Coverage < .85 || StockDays < 30 && Dependence >= .8);
}
