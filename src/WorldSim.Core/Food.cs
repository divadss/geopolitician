using System.Collections.Immutable;

namespace WorldSim.Core;

public sealed record StapleRegion(string RegionId, double MonthlyDemand, double AnnualHarvest, int HarvestMonth, double OpeningStock);
public sealed record FoodLink(string FromRegionId, string ToRegionId, double MonthlyCapacity);
public sealed record HarvestShortfall(string RegionId, DateOnly Month, double LostShare);

public sealed record FoodMarketDefinition(double ReferencePriceUsd, ImmutableArray<StapleRegion> Regions,
    ImmutableArray<FoodLink> Links, HarvestShortfall? Shortfall);

public sealed record FoodTradeFlow(string FromRegionId, string ToRegionId, double Capacity, double Delivered);
public sealed record FoodMarketState(double UnitPriceUsd, ImmutableArray<FoodTradeFlow> Flows);

public sealed record FoodAccounts(double Demand, double Harvest, double Imports, double Exports,
    double Consumed, double ClosingStock, double UnitPrice, string? CauseId, double AidReceived = 0, double AidSent = 0)
{
    public double UnmetDemand => Math.Max(0, Demand - Consumed);
}
