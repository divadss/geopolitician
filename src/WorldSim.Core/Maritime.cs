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
    double WaitDays, double RestrictedShare);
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
