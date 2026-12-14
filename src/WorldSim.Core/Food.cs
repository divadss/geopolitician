using System.Collections.Immutable;

namespace WorldSim.Core;

public sealed record IslandSupply(string Land, int PeakMonth, double Exposure);
public sealed record StapleRegion(string RegionId, double MonthlyDemand, double AnnualHarvest, int HarvestMonth, double OpeningStock,
    IslandSupply? Island = null);
public sealed record FoodCrossing(string? FromPort, string? ToPort);
public sealed record FoodLink(string FromRegionId, string ToRegionId, double MonthlyCapacity, FoodCrossing? Shipping = null);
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

public sealed record FoodTradeFlow(string FromRegionId, string ToRegionId, double Capacity, double Delivered);
public sealed record FoodMarketState(double UnitPriceUsd, ImmutableArray<FoodTradeFlow> Flows);

public sealed record FoodAccounts(double Demand, double Harvest, double Imports, double Exports,
    double Consumed, double ClosingStock, double UnitPrice, string? CauseId, double AidReceived = 0, double AidSent = 0, double Cultivation = 1,
    double ImportedStock = 0, double FarmIncome = 0, double LastHarvestLoss = 0,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    double StorageLoss = 0,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    double IslandReserveMonths = 0)
{
    public double UnmetDemand => Math.Max(0, Demand - Consumed);
}
