using System.Text.Json;

namespace WorldSim.Simulation;

// Scope overrides to one engine, including any successors after secession.
// The live game uses the defaults and never reads a calibration result.
internal sealed record CalibrationParameters
{
    internal static readonly CalibrationParameters Default = new();

    // An audit checkpoint at January 1 includes the last daily transition of
    // December. A resumed probe must apply the same parameters as a full run.
    internal static CalibrationParameters AtClose(Func<DateOnly, CalibrationParameters>? tuning, DateOnly date, DateOnly start) =>
        tuning?.Invoke(date > start ? date.AddDays(-1) : date) ?? Default;

    // Controlled CLI comparison only. Kept out of the optimizer and saved games.
    internal string? TerrainTrial { get; init; }
    internal int AirTechnologyYearOffset { get; init; }

    public double ImportResponse { get; init; } = .135;
    public double ExportResponse { get; init; } = .175;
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

    public double BirthScale { get; init; } = 1;
    public double MortalityScale { get; init; } = 1;
    public double MigrationScale { get; init; } = 1;
    public double UrbanizationScale { get; init; } = 1;
    public double PowerEfficiencyGain { get; init; } = 0.00087;
    public double ExtractionPriceResponse { get; init; } = 0.16;
    public double CareImpact { get; init; } = 1;
    public double EducationImpact { get; init; } = 1;
    public double SkillRetention { get; init; } = 0.99;
    public double HealthBurdenPersistence { get; init; } = 0.8;
    public double CrimeResponse { get; init; } = 0.25;
    public double CoupRisk { get; init; } = 1;
    public double CoupSuccess { get; init; } = 0.40;
    public double ReformRisk { get; init; } = 1;
    public double ProtestResponse { get; init; } = 0.23;
    public double UrbanFertilityGap { get; init; } = 0.24;
    public double DefenseUtilization { get; init; } = 0.75;
    public double FatalityScale { get; init; } = 1;
    public double PeaceMomentum { get; init; } = 3;
    public double NationalConflictPressure { get; init; } = .70;
    public double RegionalIncidentRisk { get; init; } = 1;
    public double HybridPressure { get; init; } = 1;
    public double IntelligenceAdvantage { get; init; } = 0.003;
    public double ElectionBias { get; init; } = 1;

    // Experimental growth and energy channels are opt-in until they pass
    // both periods of the whole-world calibration.
    public double ManufacturingLearning { get; init; }
    public double FieldAppraisal { get; init; }
    public double GridPlanning { get; init; }
    public double PandemicRisk { get; init; } = .0035;
    public double BranchRisk { get; init; } = .055;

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
        [nameof(FarmRationing)] = new(.1, .9, Default.FarmRationing),
        [nameof(BirthScale)] = new(0.9, 1.1, Default.BirthScale),
        [nameof(MortalityScale)] = new(0.9, 1.1, Default.MortalityScale),
        [nameof(MigrationScale)] = new(0.7, 1.3, Default.MigrationScale),
        [nameof(UrbanizationScale)] = new(0.6, 1.4, Default.UrbanizationScale),
        [nameof(PowerEfficiencyGain)] = new(0.0002, 0.0014, Default.PowerEfficiencyGain),
        [nameof(ExtractionPriceResponse)] = new(0.06, 0.26, Default.ExtractionPriceResponse),
        [nameof(CareImpact)] = new(0.6, 1.4, Default.CareImpact),
        [nameof(EducationImpact)] = new(0.7, 1.3, Default.EducationImpact),
        [nameof(SkillRetention)] = new(0.98, 0.999, Default.SkillRetention),
        [nameof(HealthBurdenPersistence)] = new(0.65, 0.88, Default.HealthBurdenPersistence),
        [nameof(CrimeResponse)] = new(0.1, 0.4, Default.CrimeResponse),
        [nameof(CoupRisk)] = new(0.5, 1.5, Default.CoupRisk),
        [nameof(CoupSuccess)] = new(0.32, 0.55, Default.CoupSuccess),
        [nameof(ReformRisk)] = new(0.6, 1.4, Default.ReformRisk),
        [nameof(ProtestResponse)] = new(0.13, 0.33, Default.ProtestResponse),
        [nameof(UrbanFertilityGap)] = new(0.14, 0.34, Default.UrbanFertilityGap),
        [nameof(DefenseUtilization)] = new(0.65, 0.85, Default.DefenseUtilization),
        [nameof(FatalityScale)] = new(0.7, 1.3, Default.FatalityScale),
        [nameof(PeaceMomentum)] = new(1, 5, Default.PeaceMomentum),
        [nameof(NationalConflictPressure)] = new(.55, .90, Default.NationalConflictPressure),
        [nameof(RegionalIncidentRisk)] = new(0.5, 1.5, Default.RegionalIncidentRisk),
        [nameof(HybridPressure)] = new(0.6, 1.4, Default.HybridPressure),
        [nameof(IntelligenceAdvantage)] = new(0.001, 0.005, Default.IntelligenceAdvantage),
        [nameof(ElectionBias)] = new(0.5, 1.5, Default.ElectionBias),
        [nameof(ManufacturingLearning)] = new(0, .05, Default.ManufacturingLearning),
        [nameof(FieldAppraisal)] = new(0, 1, Default.FieldAppraisal),
        [nameof(GridPlanning)] = new(0, 1, Default.GridPlanning),
        [nameof(PandemicRisk)] = new(0, .02, Default.PandemicRisk),
        [nameof(BranchRisk)] = new(0, .2, Default.BranchRisk)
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
