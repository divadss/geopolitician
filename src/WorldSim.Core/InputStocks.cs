using System.Text.Json.Serialization;

namespace WorldSim.Core;

// Imported intermediate goods, in millions of USD at loading prices. The
// strategic allocation is part of the closing total, never extra production.
public sealed record InputStocks(double OpeningUsd, double DispatchedUsd, double ArrivedUsd, double InTransitUsd,
    double DemandUsd, double UsedUsd, double ClosingUsd, double StrategicUsd, double ReleasedUsd,
    double Days, double TargetDays, double Dependence, double Reliability, double Concentration,
    string? MainSupplier, double MainShare, double Pressure, int ShortMonths, double ReplacementUsd)
{
    // Spot purchases are already invoiced. They join usable inventories
    // only after a full settlement of testing and adaptation.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double AdaptingUsd { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double AdaptedUsd { get; init; }

    public InputStocks Portion(double share) => this with
    {
        OpeningUsd = OpeningUsd * share,
        DispatchedUsd = DispatchedUsd * share,
        ArrivedUsd = ArrivedUsd * share,
        InTransitUsd = InTransitUsd * share,
        DemandUsd = DemandUsd * share,
        UsedUsd = UsedUsd * share,
        ClosingUsd = ClosingUsd * share,
        StrategicUsd = StrategicUsd * share,
        ReleasedUsd = ReleasedUsd * share,
        ReplacementUsd = ReplacementUsd * share,
        AdaptingUsd = AdaptingUsd * share,
        AdaptedUsd = AdaptedUsd * share
    };
}
