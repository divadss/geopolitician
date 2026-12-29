using System.Collections.Immutable;

namespace WorldSim.Core;

// The beneficiary can be inland or abroad from the port. Region is the final
// delivery point for food and for contracts on regional (non-global) markets.
public readonly record struct CargoOrder(string Traffic, string Seller, string Buyer, string? Region = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    bool Relief = false);

// One cohort still in transit at a monthly close. Quantities retain the market's
// original unit. ValueUsd is the cargo value in millions at loading, even if
// exchange rates or commodity prices change during the voyage.
public sealed record CargoBatch(CargoOrder Order, DateOnly Loaded, string From, string To,
    ImmutableArray<string> Via, double Quantity, double ValueUsd, double Days, double Sailed,
    double WaitDays, bool Rerouted, int Passed = 0);
