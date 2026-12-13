using WorldSim.Core;

namespace WorldSim.Simulation;

internal readonly record struct FoodSupply(double Demand, double Harvest, double Imports, double Exports,
    double UnitPriceUsd, double TradePriceUsd, double ReferencePriceUsd, bool ExposedToShortfall, double Cultivation = 1,
    double LastHarvestLoss = 0);

internal sealed record FoodSettlement(FoodSupply?[] Supplies, FoodMarketState Market);

internal sealed class FoodMarket
{
    private readonly FoodMarketDefinition _definition;
    private readonly (int Index, StapleRegion Profile)[] _profiles;
    private readonly CapacitatedLink[] _routes;
    private readonly int _shortfallIndex;
    private readonly int _openingYear;
    private readonly IReadOnlyDictionary<string, long>? _openingPopulation;

    public FoodMarket(FoodMarketDefinition definition, IReadOnlyDictionary<string, int> regionIndex, DateOnly start,
        IReadOnlyDictionary<string, long>? openingPopulation = null)
    {
        _definition = definition;
        _openingYear = start.Year;
        _openingPopulation = openingPopulation;
        _profiles = [.. definition.Regions.Select(profile => (regionIndex[profile.RegionId], profile))];
        _routes = [.. definition.Links.Select(link =>
            new CapacitatedLink(regionIndex[link.FromRegionId], regionIndex[link.ToRegionId], link.MonthlyCapacity))];
        _shortfallIndex = definition.Shortfall is { } shortfall ? regionIndex[shortfall.RegionId] : -1;
    }

    public FoodSettlement Close(WorldState world, DateOnly month, bool shortfallEnabled,
        CivilTransportNetwork.TerminalMonth? terminals = null, FoodAidAllocation[]? aid = null, double[]? stapleCapacities = null,
        bool recordTerminals = true, IReadOnlyDictionary<int, HarvestAdjustment>? harvestAdjustments = null,
        IReadOnlyDictionary<string, long>? populationChanges = null)
    {
        var routes = stapleCapacities is null ? _routes :
            _routes.Select((route, index) => route with { Capacity = stapleCapacities[index] }).ToArray();
        var count = world.Regions.Length;
        var harvests = new double[count];
        var cultivation = new double[count];
        var losses = new double[count];
        var offers = new double[count];
        var needs = new double[count];
        var imports = new double[count];
        var exports = new double[count];
        var demand = new double[count];
        if (_openingPopulation is not null)
            populationChanges ??= DisplacementLedger.PresenceChanges(world.Security, world.Migration);

        var shortfall = shortfallEnabled && _definition.Shortfall?.Month == month ? _definition.Shortfall : null;
        var harvestProductivity = _openingPopulation is null ? 1 :
            Math.Pow(1.0125, Math.Clamp(month.Year - _openingYear, 0, 30)) *
            Math.Pow(1.006, Math.Clamp(month.Year - _openingYear - 30, 0, 30));
        // Opening harvests already incorporate the dated evidence, including the Slovak drought.
        double LocalYield(int index)
        {
            var crops = world.Security?.PlayerEffects?.GetValueOrDefault(world.Regions[index].Id)?.Crops ?? 1;
            if (month.Year == _openingYear) return crops;
            var region = world.Regions[index];
            var yield = (region.Community?.HarvestFactor ?? 1) * crops;
            if (_openingPopulation == null || month.Year <= _openingYear + 5 || region.Accounts?.Food is not { Demand: > 0 } food)
                return yield;
            // Under pressure from a growing resident population, funded technology adoption
            // can raise yields. Local water stress and weather still apply to the entire harvest.
            var growth = populationChanges!.GetValueOrDefault(region.Id) / (double)Math.Max(1L, _openingPopulation[region.Id]);
            var adoption = region.Technology / Math.Max(.01, region.TechnologyReference ?? 1) - 1;
            var gain = Math.Clamp(Math.Min(growth * .5, adoption * .5), 0, .18);
            var scarce = Math.Clamp(1 - region.FoodStock / (food.Demand * 4), 0, 1);
            return yield * (1 + gain * scarce * Math.Clamp((month.Year - _openingYear - 5) / 5d, 0, 1));
        }
        double totalDemand = 0;
        foreach (var (index, profile) in _profiles)
        {
            var region = world.Regions[index];
            var prior = region.Accounts?.Food;
            var harvesting = month.Month == profile.HarvestMonth;
            cultivation[index] = prior?.Cultivation ?? 1;
            if (harvesting && _openingPopulation is not null && month.Year > _openingYear &&
                profile.AnnualHarvest > 0 && prior is { Demand: > 0 })
            {
                var coverage = profile.AnnualHarvest * harvestProductivity * prior.Cultivation / (12 * prior.Demand);
                // Respond to actual lost consumption as well as today's inventory.
                // A chronically undersupplied season needs planting before the last bag is gone.
                var stockMonths = region.FoodStock / prior.Demand;
                var expectedYield = LocalYield(index) * (1 - .5 * prior.LastHarvestLoss);
                var pressure = Math.Clamp(1 - coverage * expectedYield, 0, .12);
                var response = pressure * Math.Clamp(1 - stockMonths / 3, 0, 1);
                cultivation[index] = Math.Min(1.50, NextCultivation(prior.Cultivation, stockMonths, coverage)
                    + prior.Cultivation * response);
            }
            var expectedHarvest = harvesting ? profile.AnnualHarvest * harvestProductivity * cultivation[index] * LocalYield(index) : 0;
            var harvest = expectedHarvest * (1 - (harvestAdjustments?.GetValueOrDefault(index).LostShare ?? 0));
            if (shortfall is not null && index == _shortfallIndex)
            {
                harvest *= 1 - shortfall.LostShare;
            }

            losses[index] = expectedHarvest > 0 ? Math.Clamp(1 - harvest / expectedHarvest, 0, 1) : prior?.LastHarvestLoss ?? 0;
            harvests[index] = harvest;
            var humanitarian = aid?[index] ?? default;
            var available = world.Regions[index].FoodStock + harvest + humanitarian.Received - humanitarian.Sent;
            var people = _openingPopulation?.GetValueOrDefault(profile.RegionId) ?? 0;
            demand[index] = people > 0 ? profile.MonthlyDemand * Math.Max(1, people + populationChanges!.GetValueOrDefault(profile.RegionId)) / people
                : profile.MonthlyDemand;
            offers[index] = ExportOffer(profile, available, demand[index], humanitarian.Received);
            needs[index] = Math.Max(0, demand[index] - available);
            totalDemand += demand[index];
        }

        double[]? normalImports = null;
        if (shortfall is not null)
        {
            var profile = _profiles.First(item => item.Index == _shortfallIndex).Profile;
            var normalOffers = (double[])offers.Clone();
            var normalNeeds = (double[])needs.Clone();
            var humanitarian = aid?[_shortfallIndex] ?? default;
            var normalHarvest = profile.AnnualHarvest * harvestProductivity * cultivation[_shortfallIndex] * LocalYield(_shortfallIndex)
                * (1 - (harvestAdjustments?.GetValueOrDefault(_shortfallIndex).LostShare ?? 0));
            var affectedDemand = demand[_shortfallIndex];
            var normalBalance = world.Regions[_shortfallIndex].FoodStock + normalHarvest +
                humanitarian.Received - humanitarian.Sent - affectedDemand;
            normalOffers[_shortfallIndex] = ExportOffer(profile, normalBalance + affectedDemand, affectedDemand, humanitarian.Received);
            normalNeeds[_shortfallIndex] = Math.Max(0, -normalBalance);
            normalImports = new double[count];
            Allocate(routes, normalOffers, normalNeeds, normalImports, new double[count], terminals, record: false);
        }

        var flows = Allocate(routes, offers, needs, imports, exports, terminals, record: recordTerminals);
        if (_openingPopulation is not null)
        {
            // Reserve purchases use only spare capacity after actual consumption orders.
            // Terminal movements have already been settled and cannot be booked twice.
            var spare = new CapacitatedLink[routes.Length];
            for (var i = 0; i < routes.Length; i++)
                spare[i] = routes[i] with { Capacity = Math.Max(0, routes[i].Capacity - flows[i]) };
            terminals?.ExcludeTerminalRoutes(TerminalTraffic.Food, spare);
            var restock = new double[count];
            foreach (var (index, profile) in _profiles)
            {
                var assistance = aid?[index] ?? default;
                var available = world.Regions[index].FoodStock + harvests[index] + assistance.Received -
                    assistance.Sent - exports[index] + imports[index];
                var remaining = available - demand[index];
                var untilHarvest = (profile.HarvestMonth - month.Month + 11) % 12;
                // Keep the entire remaining season at the origin for discretionary sales.
                offers[index] = imports[index] > 0 ? 0 : Math.Max(0, Math.Min(available - assistance.Received,
                    remaining - demand[index] * untilHarvest));
                if (exports[index] == 0 && needs[index] <= CapacityAllocator.QuantityTolerance)
                {
                    var seasonalGap = demand[index] * untilHarvest - remaining;
                    restock[index] = Math.Max(0, Math.Min(demand[index] * .65,
                        Math.Max(demand[index] * Math.Min(2, untilHarvest) - remaining,
                            seasonalGap / Math.Max(1, untilHarvest))));
                }
            }
            var buffers = CapacityAllocator.Allocate(spare, offers, restock, imports, exports);
            for (var i = 0; i < flows.Length; i++) flows[i] += buffers[i];
        }
        var scarcity = needs.Sum() / totalDemand;
        var price = _definition.ReferencePriceUsd * (1 + 0.6 * scarcity) * (1 + .4 * (world.Security?.NuclearAffairs?.MarketShock ?? 0));
        var supplies = new FoodSupply?[count];
        foreach (var (index, _) in _profiles)
        {
            var localPrice = price;
            if (_definition.LocalPrices)
            {
                var assistance = aid?[index] ?? default;
                var remaining = world.Regions[index].FoodStock + harvests[index] + imports[index] - exports[index] +
                    assistance.Received - assistance.Sent - demand[index];
                var lowStock = Math.Clamp(1 - remaining / demand[index], 0, 1);
                var unmetShare = Math.Clamp(needs[index] / demand[index], 0, 1);
                var importShare = Math.Clamp(imports[index] / demand[index], 0, 1);
                localPrice *= 1 + 0.10 * lowStock + 0.65 * unmetShare + 0.06 * importShare;
            }
            supplies[index] = new(demand[index], harvests[index], imports[index], exports[index],
                localPrice, price, _definition.ReferencePriceUsd,
                normalImports is not null && normalImports[index] - imports[index] > CapacityAllocator.QuantityTolerance, cultivation[index], losses[index]);
        }
        var shipments = _definition.Links.Select((link, index) =>
            new FoodTradeFlow(link.FromRegionId, link.ToRegionId, routes[index].Capacity, flows[index]));
        return new(supplies, new(price, [.. shipments]));

        double ExportOffer(StapleRegion profile, double available, double domesticDemand, double humanitarianReceipts)
        {
            var untilHarvest = (profile.HarvestMonth - month.Month + 11) % 12;
            var reserve = _openingPopulation is null ? 0 : domesticDemand * .72 * untilHarvest;
            return Math.Max(0, available - Math.Max(domesticDemand + reserve, humanitarianReceipts));
        }
    }

    // One adjustment per harvest. Last season's sparse reserves encourage planting,
    // while repeated unsold surpluses reduce cultivation. Weather affects yield separately.
    internal static double NextCultivation(double previous, double monthsInStock, double harvestCoverage = 1)
    {
        var adjustment = Math.Clamp(.008 * (2.75 - monthsInStock), -.05, .015);
        // Empty granaries and an undersized local harvest justify a faster response.
        var extra = Math.Clamp(1 - harvestCoverage, 0, .07) * Math.Clamp(1 - monthsInStock, 0, 1);
        return Math.Clamp(previous * (1 + adjustment) + previous * extra, .10, 1.50);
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
