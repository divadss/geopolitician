using System.Collections.Immutable;

namespace WorldSim.Core;

public sealed record IslandSupply(string Land, int PeakMonth, double Exposure);
public sealed record StapleRegion(string RegionId, double MonthlyDemand, double AnnualHarvest, int HarvestMonth, double OpeningStock,
    IslandSupply? Island = null, int SecondHarvest = 0, double SecondShare = 0, double YieldPotential = 1)
{
    // A continuous component supplies the same aggregate staple throughout the year.
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public double ContinuousShare { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public int ThirdHarvest { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public double ThirdShare { get; init; }
    public double Fraction(int month) => ContinuousShare / 12 + (1 - ContinuousShare) *
        (month == HarvestMonth ? 1 - SecondShare - ThirdShare :
            month == SecondHarvest ? SecondShare : month == ThirdHarvest ? ThirdShare : 0);
    public int MonthsUntilNext(int month)
    {
        var main = (HarvestMonth - month + 11) % 12;
        if (SecondHarvest == 0) return main;
        var next = Math.Min(main, (SecondHarvest - month + 11) % 12);
        return ThirdHarvest == 0 ? next : Math.Min(next, (ThirdHarvest - month + 11) % 12);
    }
    public IEnumerable<int> Harvests()
    {
        yield return HarvestMonth;
        if (SecondHarvest != 0) yield return SecondHarvest;
        if (ThirdHarvest != 0) yield return ThirdHarvest;
    }
}
public sealed record FoodCrossing(string? FromPort, string? ToPort, double AccessKm = 0, double TransferKm = 0)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool EmergencyImport { get; init; }
}
public sealed record FoodLink(string FromRegionId, string ToRegionId, double MonthlyCapacity, FoodCrossing? Shipping = null)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public bool FlexibleImport { get; init; }
    [System.Text.Json.Serialization.JsonIgnore]
    public bool EmergencyImport => Shipping?.EmergencyImport == true;
}
public sealed record HarvestShortfall(string RegionId, DateOnly Month, double LostShare);

public sealed record SeasonalHarvestShortfall(string CountryId, DateOnly Month, double LostShare, string Source)
{
    public const int HarvestMonth = 8;
}

public sealed record FoodMarketDefinition(double ReferencePriceUsd, ImmutableArray<StapleRegion> Regions,
    ImmutableArray<FoodLink> Links, HarvestShortfall? Shortfall, bool LocalPrices = false)
{
    // Calibrated access to a grant, not a schedule of confirmed future dispatches.
    [System.Text.Json.Serialization.JsonIgnore]
    public ImmutableArray<MaritimeFoodGrant> MaritimeGrants { get; init; } = [];
    [System.Text.Json.Serialization.JsonIgnore]
    public ImmutableArray<FoodReliefProgramme> ReliefProgrammes { get; init; } = [];
}

public sealed record FoodReliefProgramme(string CountryId, double Reach, double? MonthlyUnits, ImmutableArray<int> Routes);
public sealed record MaritimeFoodGrant(string FromRegionId, string ToRegionId, ImmutableArray<string> RecipientRegions,
    DateOnly FirstMonth, DateOnly FinalMonth, double MonthlyUnits);

public sealed record HarvestWeatherDefinition(int Seed, ImmutableArray<HarvestWeatherArea> Areas,
    ImmutableArray<ObservedHarvest>? ObservedHarvests = null);
public sealed record ObservedHarvest(string CountryId, DateOnly Month);
public sealed record HarvestWeatherArea(string Id, string Name, ImmutableArray<string> RegionIds);

public sealed record FoodTradeFlow(string FromRegionId, string ToRegionId, double Capacity, double Delivered,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    FoodCrossing? Shipping = null);
public sealed record FoodMarketState(double UnitPriceUsd, ImmutableArray<FoodTradeFlow> Flows);

public sealed record FoodAccess(double OwnConsumption, double Lower, double Middle, double Upper);

public sealed record FoodAccounts(double Demand, double Harvest, double Imports, double Exports,
    double Consumed, double ClosingStock, double UnitPrice, string? CauseId, double AidReceived = 0, double AidSent = 0, double Cultivation = 1,
    double ImportedStock = 0, double FarmIncome = 0, double LastHarvestLoss = 0,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    double StorageLoss = 0,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    double IslandReserveMonths = 0, FoodAccess? Access = null)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public double HouseholdStock { get; init; }
    // Paid commercial cargo destined for the region, outside ClosingStock.
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public double InTransit { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public NutritionState? Nutrition { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public int? RestrictedReport { get; init; }
    public double UnmetDemand => Math.Max(0, Demand - Consumed);
}

// Stocks are included in ClosingStock. Mortality is a subset of settled regional deaths.
public sealed record NutritionState(int Stage, int ReportedStage, int Months, double Deficit, double Wasting,
    double ChildhoodDamage, double Infection, double InformalPremium, double PriorityMeals,
    bool AidRequested, bool AidBlocked, double ExternalPressure, bool ExportBan, double Unrest,
    long DirectDeaths, long DiseaseDeaths, long TotalDirectDeaths, long TotalDiseaseDeaths,
    double DirectRemainder, double DiseaseRemainder);
