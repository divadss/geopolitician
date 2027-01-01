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
    double WaitDays, bool Rerouted, int Passed = 0)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public CargoTurn? Turn { get; init; }

    // Retain the fraction carried on smaller bulk vessels across diversions.
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public double? SmallHullShare { get; init; }

    // One day each for loading and discharge. A ship changing course on
    // the open sea has already loaded, so only the discharge remains.
    public double SailingProgress()
    {
        var departure = Turn?.Sailed ?? 1;
        return Math.Clamp((Sailed - departure) / Math.Max(1, Days - departure - 1), 0, 1);
    }
}

// The most recent diversion at sea. Earlier passages remain in the path for
// tolls and port reports. Only the remaining journey starts at this fix.
public sealed record CargoTurn(double Longitude, double Latitude, int Passed, double Sailed);
