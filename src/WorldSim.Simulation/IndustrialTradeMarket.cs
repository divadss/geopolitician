using WorldSim.Core;

namespace WorldSim.Simulation;

internal readonly record struct IndustrialTradeSettlement(double ExportUnits, double ImportCost,
    double OrderedUsd = 0, double DeliveredUsd = 0);

internal sealed class IndustrialTradeMarket(
    IReadOnlyList<IndustrialTradeLink> links, Dictionary<string, int> regionIndex,
    RegionDefinition[] regions, int[] regionCurrencies, int[] regionCountries)
{
    private readonly CapacitatedLink[] _routes = [.. links
        .Where(link => regionIndex.ContainsKey(link.FromRegionId) && regionIndex.ContainsKey(link.ToRegionId))
        .Select(link => new CapacitatedLink(regionIndex[link.FromRegionId], regionIndex[link.ToRegionId], link.MonthlyValueUsdMillions))];

    public IndustrialTradeSettlement[] Close(WorldState world, int[][]? changedOwners, HashSet<TradeContact> contacts)
    {
        var count = regions.Length;
        var offers = new double[count];
        var orders = new double[count];
        var contracted = new double[count];
        var openRoutes = new List<CapacitatedLink>();
        var wars = (world.Security?.Disputes ?? []).Where(dispute => dispute.WarSince is not null && dispute.PeaceOn is null)
            .Select(dispute => BilateralDiplomacy.Key(dispute.SideA, dispute.SideB)).ToHashSet(StringComparer.Ordinal);
        foreach (var route in _routes)
        {
            var (from, to, _) = route;
            if (changedOwners is not null && (!changedOwners[regionCountries[from]].Contains(from) ||
                !changedOwners[regionCountries[to]].Contains(to))) continue;
            var exporter = world.Countries[regionCountries[from]];
            var importer = world.Countries[regionCountries[to]];
            if (exporter.Institutions?.UsesMoney == false || importer.Institutions?.UsesMoney == false) continue;

            var inventory = world.Regions[from].Accounts?.IndustryInventory ?? OpeningIndustry(from) * 0.12;
            var expectedOutput = world.Regions[to].Accounts?.Production.Industry.GrossOutput ?? OpeningIndustry(to);
            contracted[to] += route.Capacity;
            orders[to] = expectedOutput * 0.15 / ExchangeRate(to);
            if (wars.Contains(BilateralDiplomacy.Key(exporter.Id, importer.Id))) continue;
            var reliability = Math.Clamp(world.Regions[from].EnergyCoverage, 0, 1)
                * (0.8 + 0.2 * (exporter.Development?.InputCoverage ?? 1));
            offers[from] = inventory * 0.60 * UnitPrice(from) / ExchangeRate(from) * reliability;
            var shock = world.Security?.NuclearAffairs?.MarketShock ?? 0;
            openRoutes.Add(exporter.Id == importer.Id || shock == 0 ? route : route with { Capacity = route.Capacity * (1 - shock) });
        }

        // All routes compete for the same inventory and buyer budget in invoice currency.
        var imports = new double[count];
        var exports = new double[count];
        var delivered = CapacityAllocator.Allocate([.. openRoutes], offers, orders, imports, exports);
        for (var index = 0; index < delivered.Length; index++)
        {
            if (delivered[index] <= 0) continue;
            var from = regionCountries[openRoutes[index].From];
            var to = regionCountries[openRoutes[index].To];
            if (from != to) contacts.Add(new(Math.Min(from, to), Math.Max(from, to)));
        }
        var flows = new IndustrialTradeSettlement[count];
        foreach (var (from, to, _) in openRoutes)
        {
            flows[from] = flows[from] with { ExportUnits = exports[from] * ExchangeRate(from) / UnitPrice(from) };
            flows[to] = flows[to] with { ImportCost = imports[to] * ExchangeRate(to) };
        }
        for (var index = 0; index < count; index++)
            flows[index] = flows[index] with { OrderedUsd = Math.Min(orders[index], contracted[index]), DeliveredUsd = imports[index] };
        return flows;

        double OpeningIndustry(int index) => regions[index].MonthlyOutputMillions * 0.77 * regions[index].IndustrialShare;
        double UnitPrice(int index) => world.Regions[index].Accounts?.NextPrices.Industry ?? world.Regions[index].PriceIndex;
        double ExchangeRate(int index) => world.Currencies[regionCurrencies[index]].UnitsPerDollar;
    }
}
