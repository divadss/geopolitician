using WorldSim.Core;

namespace WorldSim.Simulation;

internal readonly record struct FoodSupply(double Demand, double Harvest, double Imports, double Exports,
    double UnitPriceUsd, double TradePriceUsd, double ReferencePriceUsd, bool ExposedToShortfall);

internal sealed record FoodSettlement(FoodSupply?[] Supplies, FoodMarketState Market);

internal sealed class FoodMarket
{

    private readonly FoodMarketDefinition _definition;
    private readonly (int Index, StapleRegion Profile)[] _profiles;
    private readonly CapacitatedLink[] _routes;
    private readonly int _shortfallIndex;

    public FoodMarket(FoodMarketDefinition definition, IReadOnlyDictionary<string, int> regionIndex)
    {
        _definition = definition;
        _profiles = [.. definition.Regions.Select(profile => (regionIndex[profile.RegionId], profile))];
        _routes = [.. definition.Links.Select(link =>
            new CapacitatedLink(regionIndex[link.FromRegionId], regionIndex[link.ToRegionId], link.MonthlyCapacity))];
        _shortfallIndex = definition.Shortfall is { } shortfall ? regionIndex[shortfall.RegionId] : -1;
    }

    public FoodSettlement Close(WorldState world, DateOnly month, bool shortfallEnabled,
        CivilTransportNetwork.TerminalMonth? terminals = null, FoodAidAllocation[]? aid = null, double[]? stapleCapacities = null,
        bool recordTerminals = true, IReadOnlyDictionary<int, HarvestAdjustment>? harvestAdjustments = null)
    {
        var routes = stapleCapacities is null ? _routes :
            _routes.Select((route, index) => route with { Capacity = stapleCapacities[index] }).ToArray();
        var count = world.Regions.Length;
        var harvests = new double[count];
        var offers = new double[count];
        var needs = new double[count];
        var imports = new double[count];
        var exports = new double[count];

        var shortfall = shortfallEnabled && _definition.Shortfall?.Month == month ? _definition.Shortfall : null;
        double totalDemand = 0;
        foreach (var (index, profile) in _profiles)
        {
            var harvest = month.Month == profile.HarvestMonth ? profile.AnnualHarvest : 0;
            harvest *= 1 - (harvestAdjustments?.GetValueOrDefault(index).LostShare ?? 0);
            if (shortfall is not null && index == _shortfallIndex)
            {
                harvest *= 1 - shortfall.LostShare;
            }

            harvests[index] = harvest;
            var humanitarian = aid?[index] ?? default;
            var available = world.Regions[index].FoodStock + harvest + humanitarian.Received - humanitarian.Sent;
            // Keep the full domestic staple requirement at the origin before making export offers.
            offers[index] = Math.Max(0, available - Math.Max(profile.MonthlyDemand, humanitarian.Received));
            needs[index] = Math.Max(0, profile.MonthlyDemand - available);
            totalDemand += profile.MonthlyDemand;
        }

        double[]? normalImports = null;
        if (shortfall is not null)
        {
            var profile = _profiles.First(item => item.Index == _shortfallIndex).Profile;
            var normalOffers = (double[])offers.Clone();
            var normalNeeds = (double[])needs.Clone();
            var humanitarian = aid?[_shortfallIndex] ?? default;
            var normalHarvest = profile.AnnualHarvest * (1 - (harvestAdjustments?.GetValueOrDefault(_shortfallIndex).LostShare ?? 0));
            var normalBalance = world.Regions[_shortfallIndex].FoodStock + normalHarvest +
                humanitarian.Received - humanitarian.Sent - profile.MonthlyDemand;
            normalOffers[_shortfallIndex] = Math.Max(0, normalBalance - Math.Max(0, humanitarian.Received - profile.MonthlyDemand));
            normalNeeds[_shortfallIndex] = Math.Max(0, -normalBalance);
            normalImports = new double[count];
            Allocate(routes, normalOffers, normalNeeds, normalImports, new double[count], terminals, record: false);
        }

        var flows = Allocate(routes, offers, needs, imports, exports, terminals, record: recordTerminals);
        var scarcity = needs.Sum() / totalDemand;
        var price = _definition.ReferencePriceUsd * (1 + 0.6 * scarcity);
        var supplies = new FoodSupply?[count];
        foreach (var (index, profile) in _profiles)
        {
            var localPrice = price;
            if (_definition.LocalPrices)
            {
                var assistance = aid?[index] ?? default;
                var remaining = world.Regions[index].FoodStock + harvests[index] + imports[index] - exports[index] +
                    assistance.Received - assistance.Sent - profile.MonthlyDemand;
                var lowStock = Math.Clamp(1 - remaining / profile.MonthlyDemand, 0, 1);
                var unmetShare = Math.Clamp(needs[index] / profile.MonthlyDemand, 0, 1);
                var importShare = Math.Clamp(imports[index] / profile.MonthlyDemand, 0, 1);
                localPrice *= 1 + 0.10 * lowStock + 0.65 * unmetShare + 0.06 * importShare;
            }
            supplies[index] = new(profile.MonthlyDemand, harvests[index], imports[index], exports[index],
                localPrice, price, _definition.ReferencePriceUsd,
                normalImports is not null && normalImports[index] - imports[index] > CapacityAllocator.QuantityTolerance);
        }
        var shipments = _definition.Links.Select((link, index) =>
            new FoodTradeFlow(link.FromRegionId, link.ToRegionId, routes[index].Capacity, flows[index]));
        return new(supplies, new(price, [.. shipments]));
    }

    private static double[] Allocate(CapacitatedLink[] routes, double[] offers, double[] needs, double[] imports, double[] exports,
        CivilTransportNetwork.TerminalMonth? terminals, bool record)
    {
        var intended = CapacityAllocator.Allocate(routes, offers, needs, imports, exports);
        if (terminals is null)
        {
            return intended;
        }

        var delivered = terminals.Settle(TerminalTraffic.Food, intended, record);
        for (var index = 0; index < routes.Length; index++)
        {
            var undelivered = intended[index] - delivered[index];
            var route = routes[index];
            imports[route.To] -= undelivered;
            exports[route.From] -= undelivered;
            needs[route.To] += undelivered;
        }
        return delivered;
    }
}
