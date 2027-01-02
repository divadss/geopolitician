using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class FoodMarket
{
    private readonly StandbyRoute[] _standby;
    private readonly int[] _standbyLinks;
    private readonly record struct StandbyRoute(int Link, int Loading, int Transit);
    private static StandbyRoute[] StandbyLinks(CivilTransportDefinition? transport, FoodMarketDefinition definition,
        IReadOnlyDictionary<string, int> regions)
    {
        if (!definition.Links.Any(l => l.EmergencyImport)) return [];
        var ports = (transport?.Terminals ?? []).Where(t => t.Mode == "port" && !t.Caspian && !t.SmallLanding)
            .ToDictionary(t => t.Id, t => regions.GetValueOrDefault(t.RegionId, -1));
        return [.. definition.Links.Index().Where(p => p.Item.EmergencyImport).Select(p => new StandbyRoute(p.Index,
            ports.GetValueOrDefault(p.Item.Shipping?.FromPort ?? "", -1),
            ports.GetValueOrDefault(p.Item.Shipping?.ToPort ?? "", -1)))];
    }

    private CapacitatedLink[]? ReserveStandby(WorldState world, ref CapacitatedLink[] routes,
        int[]? owners, CivilTransportNetwork.TerminalMonth? terminals)
    {
        if (_standby.Length == 0) return null;
        if (ReferenceEquals(routes, _routes)) routes = (CapacitatedLink[])routes.Clone();
        CapacitatedLink[]? active = null;
        foreach (var (j, entry) in _standby.Index())
        {
            var route = routes[entry.Link];
            routes[entry.Link] = route with { Capacity = 0 };
            if (route.Capacity <= 0 || owners == null || terminals == null || entry.Loading < 0 || entry.Transit < 0 ||
                world.Regions[route.To].Accounts?.Food is not { Nutrition: { Stage: >= 3, Months: >= 2 } } prior ||
                prior.UnmetDemand < .12 * prior.Demand || prior.Demand <= 0) continue;
            active ??= new CapacitatedLink[_standby.Length];
            active[j] = route;
        }
        return active;
    }

    // A single foreign-exchange window covers all distressed regions of the
    // buyer. Reserve the maximum possible commodity bill at this month's shock.
    // The trade ledger records only the dispatched units at the clearing price.
    internal static double EmergencyImportLimit(CountryState buyer, double referencePrice, double shock)
    {
        if (buyer.EconomyReport is not { } economy || referencePrice <= 0) return 0;
        var available = economy.Links?.Fx.LiquidUsd ?? economy.External.LiquidUsd;
        var limit = .04 * Math.Max(0, available) + .1 * Math.Max(0, economy.External.ExportsUsd);
        return limit / (referencePrice * (1 + .6 * 1.15) * (1 + .4 * Math.Max(0, shock)));
    }

    private void EmergencyImports(WorldState world, DateOnly month, int[] owners,
        CivilTransportNetwork.TerminalMonth terminals, bool record, CapacitatedLink[] routes, CapacitatedLink[] active,
        double[] flows, double[] offers, double[] needs, double[] imports, double[] exports, double[]? priorReceipts)
    {
        var wars = WarCoalition.HostilePairs(world.Security);
        var payments = new TransitRoutes.CommercialAccess(world);
        LandPassages.Month? crossings = null;
        var requests = new double[world.Countries.Length];
        var gaps = new double[needs.Length];
        var offered = new double[needs.Length];
        var orders = false;
        foreach (var (j, entry) in _standby.Index())
        {
            var route = active[j];
            if (route.Capacity <= 0) continue;
            active[j] = default;
            var (from, to, capacity) = route;
            if (offers[from] <= 0 || needs[to] <= 0 || owners[from] == owners[to] || owners[entry.Loading] != owners[from]) continue;
            // Do not order a replacement for a consignment already paid for
            // this month just because the sea passage takes longer than a day.
            var pending = priorReceipts == null ? 0 : Math.Max(0, imports[to] + priorReceipts[to] -
                terminals.FoodReceipts(world.Regions[to].Id, imports[to], record));
            var gap = needs[to] - pending;
            if (gap <= CapacityAllocator.QuantityTolerance) continue;
            var seller = world.Countries[owners[from]];
            var buyer = world.Countries[owners[to]];
            var transit = world.Countries[owners[entry.Transit]];
            var contract = BilateralDiplomacy.Key(seller.Id, buyer.Id);
            if (wars.Contains(contract)) continue;
            capacity *= payments.Fraction(contract);
            if (terminals.Shipping is { } shipping && _definition.Links[entry.Link].Shipping is
                { FromPort: { } source, ToPort: { } destination } &&
                (!shipping.OperatesPort(seller.Id, source) || !shipping.OperatesPort(transit.Id, destination))) continue;
            if (transit.Id != buyer.Id)
            {
                if (transit.Institutions is { HasState: false }) continue;
                if (wars.Contains(BilateralDiplomacy.Key(transit.Id, buyer.Id)) ||
                    wars.Contains(BilateralDiplomacy.Key(transit.Id, seller.Id))) continue;
                capacity *= payments.Fraction(BilateralDiplomacy.Key(seller.Id, transit.Id));
                if (_inland != null)
                {
                    crossings ??= new(_inland.Land.ForOwners(owners), world, null, wars);
                    capacity *= crossings.GatewayAccess(owners[entry.Transit], owners[to]);
                }
                else capacity *= Math.Clamp(InlandTrade.CorridorAccess(world, buyer, transit.Id), 0, 1);
            }
            capacity *= TradeAccess.Fraction(seller.Id, buyer.Id, month, TradeSector.Payments, world.Security);
            capacity = Math.Min(capacity, Math.Min(gap, offers[from]));
            if (capacity <= CapacityAllocator.QuantityTolerance) continue;
            active[j] = route with { Capacity = capacity };
            // Two suppliers may compete for the same shortfall. Never reserve
            // the buyer's currency twice for the same unit of food.
            requests[owners[to]] += Math.Min(capacity, Math.Max(0, gap - offered[to]));
            offered[to] += capacity;
            gaps[to] = gap;
            orders = true;
        }
        if (!orders) return;

        var shock = world.Security?.NuclearAffairs?.MarketShock ?? 0;
        foreach (var (i, buyer) in world.Countries.Index())
            if (requests[i] > 0)
                requests[i] = Math.Min(1, EmergencyImportLimit(buyer, _definition.ReferencePriceUsd, shock) / requests[i]);
        for (var j = 0; j < active.Length; j++)
        {
            var route = active[j];
            if (route.Capacity <= 0) continue;
            var share = Math.Min(1, gaps[route.To] / offered[route.To]) * requests[owners[route.To]];
            routes[_standby[j].Link] = active[j] = route with { Capacity = route.Capacity * share };
        }

        DispatchEmergencyCargo(world, terminals, record, flows, _standbyLinks, active, offers, gaps,
            needs, imports, exports);
    }

    // Only the active routes take part in allocation. Domestic and foreign
    // cargo share the port ledger, transit times and prior dispatches.
    private static double[] DispatchEmergencyCargo(WorldState world, CivilTransportNetwork.TerminalMonth terminals,
        bool record, double[] flows, int[] links, CapacitatedLink[] active, double[] offers, double[] gaps,
        double[] needs, double[] imports, double[] exports)
    {
        var sent = CapacityAllocator.Allocate(active, offers, gaps, new double[gaps.Length], exports);
        if (!sent.Any(amount => amount > 0)) return sent;
        var requested = new double[flows.Length];
        var arrivals = new Dictionary<int, double>();
        foreach (var (j, link) in links.Index())
        {
            if (sent[j] <= 0) continue;
            requested[link] = sent[j];
            var to = active[j].To;
            arrivals.TryAdd(to, terminals.FoodReceipts(world.Regions[to].Id, imports[to], record));
        }
        var delivered = terminals.Settle(TerminalTraffic.Food, requested, record, flows);
        foreach (var (j, link) in links.Index())
        {
            if (sent[j] <= 0) continue;
            var actual = delivered[link];
            var (from, to, _) = active[j];
            flows[link] += actual;
            offers[from] += sent[j] - actual;
            exports[from] -= sent[j] - actual;
            imports[to] += actual;
            sent[j] = actual;
        }
        foreach (var (i, before) in arrivals)
        {
            var landed = terminals.FoodReceipts(world.Regions[i].Id, imports[i], record) - before;
            needs[i] = Math.Max(0, needs[i] - Math.Max(0, landed));
        }
        return sent;
    }
}
