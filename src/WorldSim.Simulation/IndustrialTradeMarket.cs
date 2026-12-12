using WorldSim.Core;

namespace WorldSim.Simulation;

internal readonly record struct IndustrialTradeSettlement(double ExportUnits, double ImportCost,
    double OrderedUsd = 0, double DeliveredUsd = 0, double TariffDue = 0);

internal sealed class IndustrialTradeMarket(
    IReadOnlyList<IndustrialTradeLink> links, Dictionary<string, int> regionIndex,
    RegionDefinition[] regions, int[] regionCurrencies, int[] regionCountries, CommercialNetwork? network = null)
{
    private readonly CapacitatedLink[] _routes = [.. links
        .Where(link => regionIndex.ContainsKey(link.FromRegionId) && regionIndex.ContainsKey(link.ToRegionId))
        .Select(link => new CapacitatedLink(regionIndex[link.FromRegionId], regionIndex[link.ToRegionId], link.MonthlyValueUsdMillions))];

    public IndustrialTradeSettlement[] Close(WorldState world, int[][]? changedOwners, HashSet<TradeContact> contacts, List<SupplyContract>[]? contracts = null)
    {
        var count = network is null ? regions.Length : world.Countries.Length;
        int Market(int i) => network is null ? i : regionCountries[i];
        var offers = new double[count];
        var orders = new double[count];
        var contracted = new double[count];
        var supply = new double[regions.Length];
        var demand = new double[regions.Length];
        for (var i = 0; i < regions.Length; i++)
        {
            if (changedOwners is not null && !changedOwners[regionCountries[i]].Contains(i)) continue;
            var inventory = world.Regions[i].Accounts?.IndustryInventory ?? OpeningIndustry(i) * .12;
            var output = world.Regions[i].Accounts?.Production.Industry.GrossOutput ?? OpeningIndustry(i);
            if (network is not null && regions[i].IndustrialShare == 0)
                output = .05 * (world.Regions[i].Accounts?.Production.Services.GrossOutput ?? regions[i].MonthlyOutputMillions * .77);
            var exporter = world.Countries[regionCountries[i]];
            var reliability = Math.Clamp(world.Regions[i].EnergyCoverage, 0, 1)
                * (.8 + .2 * (exporter.Development?.InputCoverage ?? 1));
            supply[i] = inventory * .60 * UnitPrice(i) / ExchangeRate(i) * reliability;
            demand[i] = output * .15 / ExchangeRate(i);
            offers[Market(i)] += supply[i];
            orders[Market(i)] += demand[i];
        }

        var wars = (world.Security?.Disputes ?? []).Where(dispute => dispute.WarSince is not null && dispute.PeaceOn is null)
            .Select(dispute => BilateralDiplomacy.Key(dispute.SideA, dispute.SideB)).ToHashSet(StringComparer.Ordinal);
        var terms = new List<CommercialNetwork.Offer>();
        var openRoutes = new List<CapacitatedLink>();
        var candidates = network?.Match(world, offers, changedOwners) ?? _routes.Select(route => new CommercialNetwork.Offer(route, 0, 0, 1, true, world.Date.AddMonths(6)));
        foreach (var offer in candidates)
        {
            var route = offer.Route;
            var (from, to, _) = route;
            if (changedOwners is not null && (!changedOwners[regionCountries[from]].Contains(from) ||
                !changedOwners[regionCountries[to]].Contains(to))) continue;
            var exporter = world.Countries[regionCountries[from]];
            var importer = world.Countries[regionCountries[to]];
            if (exporter.Institutions?.UsesMoney == false || importer.Institutions?.UsesMoney == false) continue;

            contracted[Market(to)] += route.Capacity;
            var embargo = wars.Contains(BilateralDiplomacy.Key(exporter.Id, importer.Id));
            var shock = world.Security?.NuclearAffairs?.MarketShock ?? 0;
            var limit = embargo ? 0 : offer.Quota * (1 - shock);
            terms.Add(offer);
            openRoutes.Add(new(Market(from), Market(to), limit));
        }

        // All routes compete for the same inventory and buyer budget in invoice currency.
        var imports = new double[count];
        var exports = new double[count];
        // Freeze orders before allocation consumes the available budgets and stocks.
        var requested = new double[terms.Count];
        for (var i = 0; i < terms.Count; i++)
        {
            var route = openRoutes[i];
            requested[i] = contracted[route.To] > 0
                ? terms[i].Route.Capacity * Math.Min(1, orders[route.To] / contracted[route.To]) : 0;
            openRoutes[i] = route with { Capacity = route.Capacity * requested[i] };
        }
        var delivered = CapacityAllocator.Allocate([.. openRoutes], [.. offers], [.. orders], imports, exports);
        var duty = new double[count];
        for (var index = 0; index < delivered.Length; index++)
        {
            var offer = terms[index];
            var from = regionCountries[offer.Route.From];
            var to = regionCountries[offer.Route.To];
            duty[Market(offer.Route.To)] += delivered[index] * offer.Tariff;
            contracts?[to].Add(new(world.Countries[from].Id,
                requested[index], delivered[index], offer.Freight, offer.Tariff, offer.Quota, offer.Historical, offer.ReviewOn));
            if (delivered[index] <= 0) continue;
            if (from != to) contacts.Add(new(Math.Min(from, to), Math.Max(from, to)));
        }
        var flows = new IndustrialTradeSettlement[regions.Length];
        for (var i = 0; i < regions.Length; i++)
        {
            var market = Market(i);
            var sent = offers[market] > 0 ? supply[i] / offers[market] : 0;
            var received = orders[market] > 0 ? demand[i] / orders[market] : 0;
            flows[i] = new(exports[market] * sent * ExchangeRate(i) / UnitPrice(i),
                imports[market] * received * ExchangeRate(i), Math.Min(orders[market], contracted[market]) * received,
                imports[market] * received, duty[market] * received * ExchangeRate(i));
        }
        return flows;

        double OpeningIndustry(int index) => regions[index].MonthlyOutputMillions * 0.77 * regions[index].IndustrialShare;
        double UnitPrice(int index) => world.Regions[index].Accounts?.NextPrices.Industry ?? world.Regions[index].PriceIndex;
        double ExchangeRate(int index) => world.Currencies[regionCurrencies[index]].UnitsPerDollar;
    }
}
