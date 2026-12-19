using System.Text.Json;

namespace WorldSim.Simulation;

// Scope overrides to one engine, including any successors after secession.
// The live game uses the defaults and never reads a calibration result.
internal sealed record CalibrationParameters
{
    internal static readonly CalibrationParameters Default = new();
    public double ImportResponse { get; init; } = .14;
    public double ExportResponse { get; init; } = .12;
    public double LabourMobility { get; init; } = .045;
    public double InputDependence { get; init; } = .35;
    public double ProductionResponse { get; init; } = .018;
    public double CashRetention { get; init; } = .07;
    public double InformalityResponse { get; init; } = .06;
    public double AdjustmentMonths { get; init; } = 18;
    public double CapitalWear { get; init; } = .005;
    public double CreditShare { get; init; } = .12;
    public double FarmExpansion { get; init; } = .90;
    public double FarmRationing { get; init; } = .52;

    internal sealed record Range(double Minimum, double Maximum, double Initial);
    internal static readonly IReadOnlyDictionary<string, Range> Registry = new Dictionary<string, Range>
    {
        [nameof(ImportResponse)] = new(0, .6, Default.ImportResponse),
        [nameof(ExportResponse)] = new(0, .6, Default.ExportResponse),
        [nameof(LabourMobility)] = new(0, .18, Default.LabourMobility),
        [nameof(InputDependence)] = new(0, .8, Default.InputDependence),
        [nameof(ProductionResponse)] = new(0, .08, Default.ProductionResponse),
        [nameof(CashRetention)] = new(0, .3, Default.CashRetention),
        [nameof(InformalityResponse)] = new(0, .2, Default.InformalityResponse),
        [nameof(AdjustmentMonths)] = new(3, 60, Default.AdjustmentMonths),
        [nameof(CapitalWear)] = new(.002, .012, Default.CapitalWear),
        [nameof(CreditShare)] = new(0, .5, Default.CreditShare),
        [nameof(FarmExpansion)] = new(.3, 1.3, Default.FarmExpansion),
        [nameof(FarmRationing)] = new(.1, .9, Default.FarmRationing)
    };

    internal static CalibrationParameters Read(string json)
    {
        using var document = JsonDocument.Parse(json);
        var names = new HashSet<string>();
        if (document.RootElement.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException("Expected a parameter object.");
        foreach (var item in document.RootElement.EnumerateObject())
        {
            if (!Registry.TryGetValue(item.Name, out var range) || !names.Add(item.Name) ||
                item.Value.ValueKind != JsonValueKind.Number || !item.Value.TryGetDouble(out var value) ||
                !double.IsFinite(value) || value < range.Minimum || value > range.Maximum)
                throw new InvalidDataException($"Invalid calibration parameter {item.Name}.");
        }
        return document.RootElement.Deserialize<CalibrationParameters>()!;
    }
}
