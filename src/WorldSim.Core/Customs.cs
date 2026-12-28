using System.Collections.Immutable;

namespace WorldSim.Core;

public sealed record TariffAnchor(double Rate, int Year);
public sealed record OpeningTariffs(TariffAnchor? Manufactures, TariffAnchor? Primary);

public readonly record struct ChapterWeights(double Machinery, double Electronics, double Metals, double Vehicles);
public readonly record struct IndustrialDuties(double Machinery, double Electronics, double Metals, double Vehicles)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public ChapterWeights? Basket { get; init; }

    public double Average => Basket is { } w
        ? (Machinery * w.Machinery + Electronics * w.Electronics + Metals * w.Metals + Vehicles * w.Vehicles)
            / (w.Machinery + w.Electronics + w.Metals + w.Vehicles)
        : .40 * Machinery + .32 * Electronics + .06 * Metals + .22 * Vehicles;
}

public sealed record TariffDispute(string Initiator, string Respondent, string Sector, string CounterSector,
    string Stage, int Round, double Surcharge, double CounterDuty, DateOnly Started, DateOnly Updated,
    string EventId, string Reason);

public sealed record CustomsReport(string Authority, double Manufactures, double Primary, int? ManufacturesYear,
    int? PrimaryYear, double PolicyAdjustment, ImmutableArray<TariffDispute> Disputes,
    double IndustrialDutyUsd = 0, double FoodDutyUsd = 0, double EnergyDutyUsd = 0, double RedirectedUsd = 0)
{
    // Equipment, components and consumer goods cleared at the following close.
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public double OtherDutyUsd { get; init; }
}
