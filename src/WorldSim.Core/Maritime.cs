using System.Collections.Immutable;

namespace WorldSim.Core;

// Financial registers, not additional personnel or inventory in the simulation.
public sealed record FleetEntry(string Id, string Home, int Personnel, double AgeYears, DateOnly Since,
    ImmutableArray<FleetMonth> History);
public sealed record FleetMonth(DateOnly Month, string Location, int Personnel, double AgeYears, double? Spending);
public sealed record NavyLedger(ImmutableArray<FleetEntry> Fleets, double? AgeCost, double? LocalOrders,
    ImmutableArray<Shipyard> Yards)
{
    public double YardOrdersUsd { get; init; }
}
public sealed record Shipyard(string RegionId, int Jobs, double CapacityUsd, double OutputUsd);

public sealed record MaritimeMonth(DateOnly Month, ImmutableArray<PassageReport> Passages,
    ImmutableArray<PortReport> Ports, ImmutableArray<SeaFreight> Shipments)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public ImmutableArray<CargoBatch>? Afloat { get; init; }
}
public sealed record PassageReport(string Id, double Capacity, double Available, double Used, double FeesUsd,
    double WaitDays, double RestrictedShare)
{
    public ChannelStatus? Channel { get; init; }
}

public sealed record PassageOrder(string Passage, string Mode, string? Target, int Tariff);
public sealed record PassageMonth(DateOnly Month, string Status, double Used, double FeesUsd, double Loss);
public sealed record PassageExposure(string Country, double Share, double CargoUsd);
public sealed record ChannelStatus(string? Operator, ImmutableArray<string> Shores, string Regime,
    string Policy, string? Target, double Fee, double Draft, double Beam, double Improvement,
    double Damage, double Mines, double Blockade, double Escort, double Water, double WaterUsed,
    string Status, ImmutableArray<PassageMonth> History, ImmutableArray<PassageExposure> Exposure,
    ImmutableArray<string> NavalBans, ImmutableArray<string> TradeBans)
{
    public ImmutableArray<PassageDetour> Detours { get; init; } = [];
}
public sealed record PassageDetour(ImmutableArray<string> Via, double CargoUsd);

public sealed partial record SecurityState
{
    // A compact snapshot for daily naval planning, without the freight history.
    public ImmutableDictionary<string, NavalGate>? NavalGates { get; init; }
}
public sealed record NavalGate(string Id, double Loss, ImmutableArray<string> Denied);
public sealed record PortReport(string TerminalId, string CountryId, double Capacity, double Handled, double Waiting,
    double WaitDays, double ReceiptsUsd, int Jobs, Shipyard? Yard)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public int CongestedMonths { get; init; }
}
public sealed record SeaFreight(string Traffic, string From, string To, double ValueUsd, double Slots,
    ImmutableArray<string> Via, double Days, double FeesUsd, bool Rerouted, double HeldUsd,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    double InsuranceUsd = 0)
{
    // Current booking only. For a diversion this applies from RebookedFrom.
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public double BookedTonnes { get; init; }
    // Null means the entire dispatch was received (including legacy saves).
    // A prior-month receipt has no new dispatch, slot purchase or invoice.
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public double? ArrivedUsd { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public double DivertedUsd { get; init; }
    // A replacement booking after departure only reserves the remaining
    // corridor. Passage indexes before this point were already settled.
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public int? RebookedFrom { get; init; }
    // A landlocked trading partner is different from the port's operator.
    // Leave the common case implicit to keep the monthly register compact.
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? Seller { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? Buyer { get; init; }
}
