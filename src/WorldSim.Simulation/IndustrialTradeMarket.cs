using WorldSim.Core;

namespace WorldSim.Simulation;

internal readonly record struct IndustrialTradeSettlement(double ExportUnits, double ImportCost);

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
            if (exporter.Institutions?.UsesMoney == false || importer.Institutions?.UsesMoney == false ||
                wars.Contains(BilateralDiplomacy.Key(exporter.Id, importer.Id))) continue;

            var inventory = world.Regions[from].Accounts?.IndustryInventory ?? OpeningIndustry(from) * 0.12;
            var expectedOutput = world.Regions[to].Accounts?.Production.Industry.GrossOutput ?? OpeningIndustry(to);
            offers[from] = inventory * 0.60 * UnitPrice(from) / ExchangeRate(from);
            orders[to] = expectedOutput * 0.15 / ExchangeRate(to);
            openRoutes.Add(route);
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
        return flows;

        double OpeningIndustry(int index) => regions[index].MonthlyOutputMillions * 0.77 * regions[index].IndustrialShare;
        double UnitPrice(int index) => world.Regions[index].Accounts?.NextPrices.Industry ?? world.Regions[index].PriceIndex;
        double ExchangeRate(int index) => world.Currencies[regionCurrencies[index]].UnitsPerDollar;
    }
}
