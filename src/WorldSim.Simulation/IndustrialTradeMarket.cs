using WorldSim.Core;

namespace WorldSim.Simulation;

internal readonly record struct IndustrialTradeSettlement(double ExportUnits, double ImportCost,
    double OrderedUsd = 0, double DeliveredUsd = 0, double TariffDue = 0,
    double ExportDiscount = 0, double FoodDuty = 0, double EnergyDuty = 0);

internal sealed class IndustrialTradeMarket(
    IReadOnlyList<IndustrialTradeLink> links, Dictionary<string, int> regionIndex,
    RegionDefinition[] regions, int[] regionCurrencies, int[] regionCountries, CommercialNetwork? network = null, InlandTrade? inland = null)
{
    private readonly CapacitatedLink[] _routes = [.. links
        .Where(link => regionIndex.ContainsKey(link.FromRegionId) && regionIndex.ContainsKey(link.ToRegionId))
        .Select(link => new CapacitatedLink(regionIndex[link.FromRegionId], regionIndex[link.ToRegionId], link.MonthlyValueUsdMillions))];

    public IndustrialTradeSettlement[] Close(WorldState world, int[][]? changedOwners, HashSet<TradeContact> contacts, List<SupplyContract>[]? contracts = null,
        CustomsMonth? customs = null, MaritimeTrade? shipping = null, double[]? transport = null, WaterwayMonth? waterways = null)
    {
        var count = network is null ? regions.Length : world.Countries.Length;
        // The network quotes contracts between countries. Allocate the physical flows to
        // their current accounting regions, including new territory, at local exchange rates.
        var owners = CommercialNetwork.AccountingOwners(regionCountries, changedOwners);
        int Market(int i) => network is null ? i : regionCountries[i];
        int LocalMarket(int i) => network is null ? i : owners[i];
        var offers = new double[count];
        var orders = new double[count];
        var contracted = new double[count];
        var queues = world.CivilTransport?.Maritime?.Ports.GroupBy(p => p.CountryId)
            .ToDictionary(g => g.Key, g => g.Sum(p => p.Waiting) / Math.Max(1d, g.Sum(p => p.Capacity)));
        var supply = new double[regions.Length];
        var demand = new double[regions.Length];
        for (var i = 0; i < regions.Length; i++)
        {
            if (network is null && owners[i] != regionCountries[i]) continue;
            var inventory = world.Regions[i].Accounts?.IndustryInventory ?? OpeningIndustry(i) * .12;
            var output = world.Regions[i].Accounts?.Production.Industry.GrossOutput ?? OpeningIndustry(i);
            if (network is not null && regions[i].IndustrialShare == 0)
                output = .05 * (world.Regions[i].Accounts?.Production.Services.GrossOutput ?? regions[i].MonthlyOutputMillions * .77);
            var exporter = world.Countries[owners[i]];
            var reliability = Math.Clamp(world.Regions[i].EnergyCoverage, 0, 1)
                * (.8 + .2 * (exporter.Development?.InputCoverage ?? 1));
            if (world.Regions[i].Transport is { } localTransport &&
                (world.Regions[i].Community?.Specialization ?? RegionalProfile.Specialization(regions[i].Id)) is "Mining" or "Energy")
                reliability *= MaterialMarket.Corridor(localTransport, queues?.GetValueOrDefault(exporter.Id) ?? 0);
            var chain = exporter.EconomyReport?.Links;
            supply[i] = inventory * (chain?.OfferShare ?? .60) * UnitPrice(i) / ExchangeRate(i) * reliability;
            demand[i] = output * .15 * (chain?.OrderFactor ?? 1) / ExchangeRate(i);
            offers[LocalMarket(i)] += supply[i];
            orders[LocalMarket(i)] += demand[i];
        }

        var wars = WarCoalition.HostilePairs(world.Security);
        var map = inland?.Land.ForOwners(owners);
        var roads = map == null || shipping == null ? null : new LandPassages.Month(map, world, transport, wars);
        var terms = new List<CommercialNetwork.Offer>();
        var openRoutes = new List<CapacitatedLink>();
        var candidates = network?.Match(world, offers, changedOwners, customs, transport, waterways) ?? FixedContracts();
        IEnumerable<CommercialNetwork.Offer> FixedContracts()
        {
            var access = new TransitRoutes.CommercialAccess(world);
            foreach (var route in _routes)
            {
                var source = world.Countries[regionCountries[route.From]].Id;
                var destination = world.Countries[regionCountries[route.To]].Id;
                var payments = access.Fraction(BilateralDiplomacy.Key(source, destination));
                yield return new(route, 0, 0, payments, true, world.Date.AddMonths(6), Restricted: payments < 1);
            }
        }
        foreach (var offer in candidates)
        {
            var route = offer.Route;
            var (from, to, _) = route;
            if (network is null && (owners[from] != regionCountries[from] || owners[to] != regionCountries[to])) continue;
            var exporter = world.Countries[regionCountries[from]];
            var importer = world.Countries[regionCountries[to]];
            if (exporter.Institutions?.UsesMoney == false || importer.Institutions?.UsesMoney == false) continue;

            contracted[Market(to)] += route.Capacity;
            var embargo = wars.Contains(BilateralDiplomacy.Key(exporter.Id, importer.Id));
            var shock = world.Security?.NuclearAffairs?.MarketShock ?? 0;
            var limit = embargo ? 0 : offer.Quota * (1 - shock);
            if (limit > 0)
                limit *= 1 - Math.Max(IndustrialRelations.FreightLoss(exporter), IndustrialRelations.FreightLoss(importer));
            if (inland?.Overseas(exporter.Id, importer.Id) == true)
                limit *= InlandTrade.Factor(exporter, importer);
            terms.Add(offer);
            openRoutes.Add(new(Market(from), Market(to), limit));
        }

        // All routes compete for the same inventory and buyer budget in invoice currency.
        var imports = new double[count];
        var exports = new double[count];
        // Freeze orders before allocation consumes the available budgets and stocks.
        var limits = openRoutes.Select(r => r.Capacity).ToArray();
        var requested = new double[terms.Count];
        for (var i = 0; i < terms.Count; i++)
        {
            var route = openRoutes[i];
            requested[i] = contracted[route.To] > 0
                ? terms[i].Route.Capacity * Math.Min(1, orders[route.To] / contracted[route.To]) : 0;
            openRoutes[i] = route with { Capacity = route.Capacity * requested[i] };
        }
        var diverted = new double[terms.Count];
        var replacement = new double[terms.Count];
        var renegotiate = customs != null && world.Countries.Any(c => c.EconomyReport != null);
        if (renegotiate)
        {
            var spare = new double[terms.Count];
            for (var i = 0; i < spare.Length; i++) spare[i] = requested[i] * .35;
            foreach (var group in Enumerable.Range(0, terms.Count).GroupBy(i => openRoutes[i].To))
            {
                var ordered = group.OrderBy(i => terms[i].Tariff + terms[i].Freight).ToArray();
                var buyer = world.Countries[regionCountries[terms[ordered[0]].Route.To]];
                var search = InputSecurity.Search(buyer.Development?.Stocks);
                if (search > 0 && network != null && buyer.EconomyReport is { } report)
                {
                    // A broken link can be replaced only through an open,
                    // unrestricted seller. It competes for the same spare room
                    // as subsequent tariff changes and cannot spend twice.
                    var history = report.Suppliers.ToDictionary(c => c.Supplier);
                    double Reliability(int i)
                    {
                        var seller = world.Countries[regionCountries[terms[i].Route.From]].Id;
                        return InputSecurity.Fulfilment(history.GetValueOrDefault(seller));
                    }
                    // Apply the same delivery history on both sides. A switch
                    // between two equally unreliable sellers cannot fill a gap.
                    foreach (var i in ordered)
                    {
                        var reliability = Reliability(i);
                        var original = requested[i] - replacement[i];
                        if (original <= 0) continue;
                        var remaining = .5 * original;
                        foreach (var j in ordered)
                        {
                            if (j == i || terms[j].Restricted || offers[openRoutes[j].From] <= 0) continue;
                            var premium = terms[j].Tariff + terms[j].Freight - terms[i].Tariff - terms[i].Freight;
                            var moved = Math.Min(remaining, InputSecurity.Reassign(original, search, limits[i], reliability,
                                Math.Min(limits[j], Reliability(j)), spare[j], premium, report.Funding?.Stress ?? 0));
                            if (moved <= 0) continue;
                            requested[i] -= moved;
                            requested[j] += moved;
                            spare[j] -= moved;
                            remaining -= moved;
                            replacement[j] += moved;
                            openRoutes[i] = openRoutes[i] with { Capacity = limits[i] * requested[i] };
                            openRoutes[j] = openRoutes[j] with { Capacity = limits[j] * requested[j] };
                            if (remaining <= 1e-10) break;
                        }
                    }
                }
                // Suppliers can expand a normal order by 35%, subject to actual available inventory.
                for (var k = ordered.Length - 1; k >= 0; k--)
                {
                    var i = ordered[k];
                    if (terms[i].Restricted || limits[i] <= 0) continue;
                    var original = requested[i] - diverted[i] - replacement[i];
                    foreach (var j in ordered)
                    {
                        if (j == i) break;
                        var gap = terms[i].Tariff - terms[j].Tariff;
                        if (gap <= 0 || terms[j].Restricted || limits[j] <= 0 || terms[i].Freight + gap <= terms[j].Freight) continue;
                        var moved = original + diverted[i] + replacement[i] - requested[i];
                        var transfer = Math.Min(spare[j], original * Math.Min(.6, gap * 1.4) - moved);
                        if (transfer <= 0 || offers[openRoutes[j].From] <= 0) continue;
                        // Reapply existing delivery restrictions after moving orders.
                        openRoutes[i] = openRoutes[i] with { Capacity = limits[i] * (requested[i] - transfer) };
                        openRoutes[j] = openRoutes[j] with { Capacity = limits[j] * (requested[j] + transfer) };
                        requested[i] -= transfer;
                        requested[j] += transfer;
                        diverted[j] += transfer;
                        spare[j] -= transfer;
                    }
                }
            }
        }
        var delivered = CapacityAllocator.Allocate([.. openRoutes], [.. offers], [.. orders], imports, exports);
        var duty = new double[count];
        var discount = new double[count];
        var discountsReceived = new double[count];
        for (var index = 0; index < delivered.Length; index++)
        {
            var offer = terms[index];
            var from = regionCountries[offer.Route.From];
            var to = regionCountries[offer.Route.To];
            var barged = delivered[index] > 0 && network != null
                ? waterways?.Industry(world.Countries[from].Id, world.Countries[to].Id, delivered[index]) ?? 0 : 0;
            TransitDelivery? overland = null;
            if (shipping != null && delivered[index] > barged)
            {
                var balance = delivered[index] - barged;
                overland = roads?.Book(from, to, balance);
                var freight = shipping.Industry(world.Countries[from].Id, world.Countries[to].Id, balance,
                    network is null ? regions[offer.Route.To].Id : null,
                    map?.Adjacent(from, to) == true, overland?.ValueUsd ?? 0);
                var held = balance - freight.Delivered;
                imports[Market(offer.Route.To)] -= held;
                exports[Market(offer.Route.From)] -= held;
                delivered[index] = freight.Delivered + barged;
                offer = offer with { Freight = offer.Freight + freight.Surcharge * (balance / (balance + barged)) };
            }
            // The supplier absorbs 15% of the assessed duty by reducing the
            // invoice. Physical inventory is debited at the original unit price.
            var invoice = delivered[index] / (1 + (renegotiate ? .15 * offer.Tariff : 0));
            var concession = delivered[index] - invoice;
            discount[Market(offer.Route.From)] += concession;
            imports[Market(offer.Route.To)] -= concession;
            discountsReceived[Market(offer.Route.To)] += concession;
            duty[Market(offer.Route.To)] += invoice * offer.Tariff;
            contracts?[to].Add(new(world.Countries[from].Id,
                requested[index] - concession, invoice, offer.Freight, offer.Tariff, offer.Quota, offer.Historical, offer.ReviewOn,
                offer.Duties, offer.Agreement, requested[index] > 0 ? invoice * diverted[index] / requested[index] : 0, concession)
            {
                ReplacementUsd = requested[index] > 0 ? invoice * replacement[index] / requested[index] : 0,
                InlandTransit = overland
            });
            if (delivered[index] <= 0) continue;
            if (from != to) contacts.Add(new(Math.Min(from, to), Math.Max(from, to)));
        }
        // Invoices and customs liabilities accrue when title changes hands.
        // Availability for production changes only when the goods clear the port.
        var receipts = new double[count];
        for (var i = 0; i < count; i++)
        {
            var consigned = imports[i] + discountsReceived[i];
            var buyer = network is null ? regions[i].Id : world.Countries[i].Id;
            receipts[i] = shipping?.Transit("industry", buyer).Landed(consigned) ?? consigned;
        }
        // A plant shutdown can cancel this month's orders without cancelling
        // paid cargo. Credit the receipts to one local warehouse in that case.
        var flows = new IndustrialTradeSettlement[regions.Length];
        for (var i = 0; i < regions.Length; i++)
        {
            var market = LocalMarket(i);
            var sent = offers[market] > 0 ? supply[i] / offers[market] : 0;
            var received = orders[market] > 0 ? demand[i] / orders[market] : receipts[market] > 0 ? 1 : 0;
            flows[i] = new(exports[market] * sent * ExchangeRate(i) / UnitPrice(i),
                imports[market] * received * ExchangeRate(i), Math.Min(orders[market], contracted[market]) * received,
                receipts[market] * received, duty[market] * received * ExchangeRate(i), discount[market] * sent * ExchangeRate(i));
            if (orders[market] <= 0) receipts[market] = 0;
        }
        return flows;

        double OpeningIndustry(int index) => regions[index].MonthlyOutputMillions * 0.77 * regions[index].IndustrialShare;
        double UnitPrice(int index) => world.Regions[index].Accounts?.NextPrices.Industry ?? world.Regions[index].PriceIndex;
        double ExchangeRate(int index) => world.Currencies[regionCurrencies[index]].UnitsPerDollar;
    }
}
