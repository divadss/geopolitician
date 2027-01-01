using System.Collections.Immutable;

namespace WorldSim.Core;

// Areas in ha, timber in m³, N in tonnes, feed in kt, water in m³ and pumping in TWh.
// The three contributions below are in exactly the same unit as FoodAccounts.Harvest.
public sealed record LandUse(double Area, double Fields, double Permanent, double Pasture, double Woods, double Built,
    double Protected, double BaseFields, double BasePasture, double BaseWoods, double Fertility, double Salt,
    double Erosion, double Irrigation, double Young, double Carbon, double Water, double Pumping, double FarmWaterStress);

public sealed record FarmMonth(double Machinery, double Seed, double Skills, double Age, double Labour, double Credit,
    double Debt, double Failures, double Protest, double Herd, double Recovery, double Storage, double StorageQuality,
    double Cost, double Gate, double Panic, double TargetStock, double Crops, double Animals, double Fish, double Feed,
    double NitrogenCoverage, double SeasonalWorkers, double Damage, double StockReserve = 0)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public double AffectedJobs { get; init; }
}

public sealed record ForestMonth(double Volume, double Growth, double Harvest, double Illegal, double Damage,
    double Salvage, double Planted, double Cleared, double Capacity, double CarbonChange, string? Hazard,
    double Density, double AnnualCut, double Lost, double Regrowth)
{
    public ImmutableArray<double> Plantings { get; init; } = [];
}

public sealed record RuralDistrict(LandUse Land, FarmMonth Farm, ForestMonth Forest, double Marine,
    double Aquaculture, double HerdShare, double FishShare, double FishingStock, double FishTonnes, double AnnualCatch);

public sealed record RuralPolicy(long Mandate, int Term, int Days = 30, int Export = 100, int Logging = 100,
    int Protected = 10, int Licences = 100, bool Emergency = false,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    ImmutableArray<RuralGrant> Grants = default);
public sealed record RuralGrant(string Name, int Level, double Paid);
// The last published flows belong to the reporting government. Only opening
// stocks and plant are carried over to a successor's first monthly close.
public sealed record RuralInventory(double Nitrogen, double Feed, double Timber, double MillCapacity,
    double Paper, double Recycled);

public sealed record RuralGoods(double Opening, double Produced, double Demand, double Imports, double Exports,
    double Used, double Closing, double Price, ImmutableArray<MineralDelivery> Deliveries)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public double StorageLoss { get; init; }
    public double Coverage => Demand > 0 ? Math.Clamp(Used / Demand, 0, 1) : 1;
}
public sealed record RuralYear(DateOnly Date, double Food, double Demand, double Fish, double Logs,
    double Forest, double Stock, double Volume, double Crops = 0);
public sealed record RuralReport(DateOnly Date, RuralGoods Timber, RuralGoods Nitrogen, RuralGoods Feed,
    double MillCapacity, double Sawn, double Pulp, double Paper, double Recycled, double Bioenergy, double Fuelwood,
    double Concessions, double CropOutput, double AnimalOutput, double FishOutput, double Catch, double FishJobs,
    double FishValue, double Balance, double Stock, double Water, double Pumping, double Storage, double Reserve,
    double Forest, double Volume, double Growth, double Damage, double FarmJobsLost, double Protests,
    double FoodImportShare, double FeedImportShare, double TimberImportShare, double FertiliserImportShare,
    bool Emergency, ImmutableArray<RuralYear> History)
{
    public double Consumption { get; init; }
    public double FoodExports { get; init; }
    public double MarineCatch { get; init; }
    public bool CanLicense => History.Length >= 12 && MarineCatch > 10 && MarineCatch > .3 * Catch;
}
