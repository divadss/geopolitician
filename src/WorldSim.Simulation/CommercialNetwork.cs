using WorldSim.Core;

namespace WorldSim.Simulation;

// Sparse contracts, global supplier search. Historical trade values are preserved as base capacity.
internal sealed class CommercialNetwork
{
    internal readonly record struct Offer(CapacitatedLink Route, double Freight, double Tariff, double Quota,
        bool Historical, DateOnly ReviewOn, IndustrialDuties? Duties = null, string? Agreement = null, bool Restricted = false);
    private readonly record struct Pair(int From, int To, double Base, double Distance,
        BilateralRelationship? Opening, string Key, IndustrialBasket? Basket);
    private readonly CustomsUnion? _customs;
    private readonly AccessProfile?[] _access;
    private readonly Pair[][] _markets;
    private readonly int[] _owners;
    private readonly double[] _opening;
    private readonly RegionDefinition[] _regions;
    private readonly Pair[] _historical;
    private readonly int[] _buyers;
    private readonly double[] _rates;
    private readonly double[] _terrain;
    private readonly int[] _currencies;

    public CommercialNetwork(Scenario scenario, RegionDefinition[] regions, int[] owners, int[] currencies,
        Dictionary<string, int> indexes, CustomsUnion? customs = null)
    {
        _customs = customs ?? (scenario.Id == "world-2000" ? new CustomsUnion(scenario) : null);
        _owners = owners;
        _terrain = [.. regions.Select(r => scenario.History?.Terrain.GetValueOrDefault(r.Id)?.SurfaceCapacity ?? 1)];
        _access = [.. scenario.Countries.Select(c => c.Access)];
        _currencies = currencies;
        _rates = [.. scenario.Currencies.Select(c => c.UnitsPerDollar)];
        // Economies without recorded manufacturing still require inputs for services.
        var hubs = scenario.Countries.Select(c => indexes[c.Regions.OrderByDescending(r => r.MonthlyOutputMillions * r.IndustrialShare)
            .ThenByDescending(r => r.MonthlyOutputMillions).First().Id]).ToArray();
        var values = scenario.IndustrialTrade.Where(link => indexes.ContainsKey(link.FromRegionId) && indexes.ContainsKey(link.ToRegionId))
            .GroupBy(link => (owners[indexes[link.FromRegionId]], owners[indexes[link.ToRegionId]]))
            .ToDictionary(g => g.Key, g => g.Sum(link => link.MonthlyValueUsdMillions));
        _regions = regions;
        _opening = new double[hubs.Length];
        for (var i = 0; i < regions.Length; i++)
            _opening[owners[i]] += Opening(i) / _rates[currencies[i]];
        _buyers = [.. Enumerable.Range(0, hubs.Length).OrderByDescending(b => _opening[b]).ThenBy(b => scenario.Countries[b].Id, StringComparer.Ordinal)];
        _markets = new Pair[hubs.Length][];
        for (var b = 0; b < hubs.Length; b++)
        {
            var buyer = scenario.Countries[b].Id;
            var candidates = new List<Pair>(hubs.Length);
            var to = hubs[b];
            for (var s = 0; s < hubs.Length; s++)
            {
                if (b == s) continue;
                var seller = scenario.Countries[s].Id;
                var from = hubs[s];
                var a = regions[from];
                var z = regions[to];
                const double rad = Math.PI / 180;
                var distance = Math.Acos(Math.Clamp(Math.Sin(a.Latitude * rad) * Math.Sin(z.Latitude * rad) +
                    Math.Cos(a.Latitude * rad) * Math.Cos(z.Latitude * rad) * Math.Cos((a.Longitude - z.Longitude) * rad), -1, 1));
                var capacity = values.GetValueOrDefault((s, b));
                var basket = scenario.Id == "world-2000"
                    ? IndustrialAccounts.Route(seller, buyer) ?? MerchandiseData.Basket(seller, buyer) : null;
                candidates.Add(new(from, to, capacity, distance,
                    BilateralDiplomacy.Opening(scenario.Security, buyer, seller), BilateralDiplomacy.Key(buyer, seller), basket));
            }
            _markets[b] = [.. candidates];
        }
        _historical = [.. _markets.SelectMany(m => m).Where(p => p.Base > 0)];
    }

    internal static double StockScore(double available, double requested) =>
        .10 + .90 * Math.Clamp(available / Math.Max(.000001, requested), 0, 1);

    internal static int[] AccountingOwners(int[] initial, int[][]? changedOwners)
    {
        if (changedOwners == null) return initial;
        var owners = (int[])initial.Clone();
        for (var c = 0; c < changedOwners.Length; c++)
            foreach (var i in changedOwners[c]) owners[i] = c;
        return owners;
    }

    private double Opening(int i) => _regions[i].MonthlyOutputMillions * .77 *
        (_regions[i].IndustrialShare > 0 ? _regions[i].IndustrialShare : .05);

    public IEnumerable<Offer> Match(WorldState world, double[] availableUsd, int[][]? changedOwners = null,
        CustomsMonth? customs = null, double[]? transport = null, WaterwayMonth? waterways = null)
    {
        customs ??= _customs?.Review(world, new DateOnly(world.Date.Year, world.Date.Month, 1).AddMonths(1),
            System.Collections.Immutable.ImmutableArray.CreateBuilder<WorldEvent>());
        // Use the entire industrial base, even in countries split into many small regions.
        var owners = AccountingOwners(_owners, changedOwners);
        var volume = new double[_markets.Length];
        var manufacturing = new double[_markets.Length];
        for (var i = 0; i < _regions.Length; i++)
        {
            var c = owners[i];
            var a = world.Regions[i].Accounts;
            var production = a is null ? Opening(i) : _regions[i].IndustrialShare > 0
                ? a.Production.Industry.GrossOutput : .05 * a.Production.Services.GrossOutput;
            var usd = production / world.Currencies[_currencies[i]].UnitsPerDollar;
            volume[c] += usd;
            if (_regions[i].IndustrialShare > 0) manufacturing[c] += usd;
        }
        // Contracts bind national markets. A ceded hub can no longer set the seller's quote.
        var alternatives = changedOwners?.Select(group => group.Length == 0 ? -1 :
            group.MaxBy(i => Opening(i) / _rates[_currencies[i]])).ToArray();
        int Hub(int region) => owners[region] == _owners[region] ? region : alternatives![_owners[region]];
        // Reserve established contracts before quoting estimated business. The
        // indicative book is separate from the stock actually available at settlement.
        var capacity = manufacturing.Select((v, i) => v * .12 * (world.Countries[i].EconomyReport?.Links?.OfferShare ?? .60)).ToArray();
        var room = (double[])capacity.Clone();
        var committed = new double[volume.Length];
        var wars = WarCoalition.HostilePairs(world.Security);
        var commercial = new TransitRoutes.CommercialAccess(world);
        var legacy = _customs == null ? 1 : Math.Exp(-Math.Max(0, world.Date.Year - 2000) / 14d);
        double Indexed(Pair p)
        {
            if (wars.Contains(p.Key) || commercial.Fraction(p.Key) == 0) return 0;
            var from = _owners[p.From];
            var to = _owners[p.To];
            return p.Base * legacy * (p.Basket?.Factor(world.Date.Month) ?? 1)
                * Math.Sqrt(volume[from] / _opening[from] * (volume[to] / _opening[to]));
        }
        foreach (var pair in _historical)
        {
            var amount = Indexed(pair);
            room[_owners[pair.From]] -= amount;
            committed[_owners[pair.To]] += amount;
        }
        var disputes = BilateralDiplomacy.IndexDisputes(world.Security?.Disputes ?? [], new HashSet<string>());
        var restrictions = (world.Security?.Disputes ?? []).Where(d => d.PeaceOn == null && d.WarSince != null)
            .SelectMany(d => d.Politics?.Responses ?? []).Where(r => r.Decision == "Economic sanctions")
            .Select(r => (r.CountryId, r.Partner)).ToHashSet();
        var adjustments = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (var b in _buyers)
        {
            var buyer = world.Countries[b];
            var prior = buyer.EconomyReport?.Suppliers ?? [];
            // Expired contracts still identify established suppliers, but no longer set prices.
            var suppliers = prior.ToDictionary(c => c.Supplier);
            var residents = buyer.Progress?.Diaspora.ToDictionary(x => x.Host, x => x.Residents);
            var freedom = buyer.Institutions?.Practice.Axes.Economic.Trade ?? 60;
            if (buyer.Institutions?.UsesMoney == false) continue;
            // The input basket covers machinery, steel and vehicles, not all merchandise.
            var financing = 1 - .22 * (buyer.EconomyReport?.Funding?.Stress ?? 0);
            if (buyer.Access is { } access)
            {
                var external = buyer.EconomyReport?.External;
                var cover = external is { ImportsUsd: > 0 } ? Math.Min(1, external.LiquidUsd / (3 * external.ImportsUsd)) : 1;
                financing *= (1 - .6 * access.Isolation) * (1 - .8 * access.Isolation * (1 - cover));
            }
            var target = Math.Max(0, volume[b] * (.035 + .020 * freedom / 100) * financing - committed[b]);
            var partnerPlan = EconomicHistory.Development(buyer.Id);
            var links = buyer.EconomyReport?.Links;
            var partners = links?.Partners.DistinctBy(x => x.Country).ToDictionary(x => x.Country);
            var standing = buyer.Progress?.Review?.Affairs?.Production.Contracts.Where(t => t.Until > world.Date)
                .DistinctBy(t => t.Supplier).ToDictionary(t => t.Supplier);
            var supplierLimit = links == null ? 4 : EconomicLinksModel.Suppliers(target, freedom, financing, transport?[b] ?? 1);
            var search = InputSecurity.Search(buyer.Development?.Stocks);
            var normalShare = 1d / supplierLimit;
            var fallback = search > .2 && financing > .3;
            if (fallback) supplierLimit++;
            var portion = 1d / supplierLimit;
            adjustments.Clear();
            foreach (var file in buyer.Society?.Office?.Agenda ?? [])
                if (file is { Stage: "In force", Topic: DiplomaticFlows.Industry, Terms.Delay: 0 } &&
                    file.Updated <= world.Date && file.Terms.SignedOn <= world.Date)
                    adjustments[file.Partner] = 1.24;
            var outlook = world.Security == null ? null : IntelligenceCalendar.Service(world.Security, buyer.Id);
            if (outlook is { Quality: > 0, Assessments: { } reports } && outlook.ReviewedOn <= world.Date)
                foreach (var report in reports)
                {
                    if (report.Stability is not { } stability || report.SharedOn > world.Date) continue;
                    var confidence = report.ConfidenceAt(world.Date);
                    if (confidence == 0) continue;
                    var factor = 1 + Math.Clamp((stability - 68) / 300d, -.18, .07) * confidence / 100;
                    adjustments[report.Subject] = factor * adjustments.GetValueOrDefault(report.Subject, 1);
                }
            target *= links?.OrderFactor ?? 1;
            var options = new List<(double Score, Offer Contract)>(supplierLimit);
            foreach (var pair in _markets[b])
            {
                var originCountry = _owners[pair.From];
                var seller = world.Countries[originCountry];
                var spare = room[originCountry];
                if (seller.Institutions?.UsesMoney == false || pair.Base <= 0 && (target <= 0 || spare <= 0)) continue;
                var dispute = disputes.GetValueOrDefault(pair.Key);
                var affinity = BilateralDiplomacy.Score(buyer.Id, seller.Id, pair.Opening, dispute,
                    world.Security?.DiplomaticRelations, pair.Key).FromFirst;
                var embargo = affinity < 20 && (_access[b]?.Embargo == seller.Id || _access[originCountry]?.Embargo == buyer.Id);
                var payments = commercial.Fraction(pair.Key);
                var quota = embargo || payments == 0 || affinity <= -85 || wars.Contains(pair.Key) ? 0 :
                    affinity < -55 || restrictions.Contains((buyer.Id, seller.Id)) ? .45 : 1;
                // Established contracts still count toward unfilled demand.
                // A prohibited new bid cannot qualify for a concession.
                if (quota == 0 && pair.Base <= 0) continue;
                var standingOrder = standing?.GetValueOrDefault(seller.Id);
                // Separate binding restrictions from routine delivery friction. Only
                // unrestricted partners can expand their orders in response to tariffs.
                var sectorAccess = TradeAccess.Fraction(seller.Id, buyer.Id, world.Date, TradeSector.Industry, world.Security);
                var restricted = quota < 1 || sectorAccess < 1 || payments < 1;
                if (CivilRelations.Link(buyer, seller.Id) is { } civic)
                {
                    quota *= (.72 + .28 * civic.Border) * (.93 + .07 * civic.Commerce);
                    if (civic.Accord && quota > 0) quota = Math.Min(1, quota * 1.06);
                    quota *= 1 - .24 * (1 - (buyer.Society?.Civic?.Autonomy ?? 1)) * (1 - civic.Contact);
                }
                var partner = _access[b]?.Patron == seller.Id || _access[originCountry]?.Patron == buyer.Id;
                quota *= sectorAccess * payments;
                if (standingOrder != null && !restricted)
                    quota *= .92 + .08 * standingOrder.Reliability;
                var demand = dispute?.Politics?.Demand;
                if (demand is { Status: "Accepted", Request: "Trade concessions" } &&
                    demand.Issuer == seller.Id && demand.Deadline.AddMonths(12) > world.Date && !restricted)
                    quota = Math.Min(1, quota + .12);
                else if (seller.Progress?.Review?.Affairs is { } policy && buyer.Progress?.Review?.Affairs is { } client &&
                    client.Patron == seller.Id && client.Dependence > .18 && policy.Doctrine == "Assertive" && affinity < 0)
                    quota *= 1 - .25 * client.Dependence;
                var isolation = Math.Max(buyer.Access?.Isolation ?? 0, seller.Access?.Isolation ?? 0);
                if (pair.Base <= 0 && !partner) quota *= 1 - .88 * isolation * isolation;
                if (quota <= 0 && pair.Base <= 0) continue;
                var terms = customs?.Quote(b, originCountry, pair.Basket?.EffectiveRates);
                var duties = terms is { } quote && pair.Basket != null
                    ? pair.Basket.Apply(quote.Rates, world.Date.Month) : terms?.Rates;
                var tariff = duties is { } applied ? applied.Average
                    : (.008 + .06 * (1 - freedom / 100) + .1 * (1 - quota)) * (affinity > 55 ? .5 : 1);
                var originId = Hub(pair.From);
                var destinationId = Hub(pair.To);
                if (originId < 0 || destinationId < 0) continue;
                var origin = world.Regions[originId];
                var quality = (origin.EnergyCoverage + (seller.Development?.InputCoverage ?? 1)) / 2;
                var infrastructure = Math.Clamp((origin.Technology + world.Regions[destinationId].Technology) / 2, .5, 1.5);
                var inlandCost = transport == null ? 1 : (transport[originCountry] + transport[b]) / 2;
                var charge = pair.Basket?.Freight(world.Date.Month) ?? (.01 + .048 * pair.Distance / infrastructure);
                if (links != null && pair.Distance > 0)
                    charge += Math.Min(1, pair.Distance) * (links.Defence.ShippingPremium +
                        (seller.EconomyReport?.Links?.Defence.ShippingPremium ?? 0)) * .5;
                var preferred = partnerPlan?.Partner == seller.Id;
                if (preferred) quota *= CivilRelations.Access(buyer, seller.Id);
                var burden = 1 - Math.Min(_terrain[originId], _terrain[destinationId]);
                inlandCost *= 1 + .85 * burden / infrastructure;
                var freight = charge * inlandCost * (1 - (waterways?.Discount(seller.Id, buyer.Id) ?? 0)) + .04 * (1 - quality);
                var previous = suppliers.GetValueOrDefault(seller.Id);
                var old = previous?.ReviewOn > world.Date ? previous : null;
                // Historical routes have reserved capacity and do not compete for bid slots.
                if (pair.Base > 0)
                {
                    yield return new Offer(new(pair.From, pair.To, Indexed(pair)), freight, tariff, quota, true,
                        old?.ReviewOn ?? world.Date.AddMonths(6), duties, terms?.Agreement, restricted || quota == 0);
                    continue;
                }
                if (quota <= 0) continue;
                // Recent seaborne fees and delays influence supplier choice without
                // compounding the same freight bill in each subsequent quote.
                var expectedFreight = old == null ? freight : .5 * (old.Freight + freight);
                var diaspora = residents?.GetValueOrDefault(seller.Id) ?? 0;
                expectedFreight *= 1 - Math.Min(.15, diaspora * 3d / Math.Max(1L, buyer.Development?.Observation.Population ?? 0));
                var price = (origin.Accounts?.NextPrices.Industry ?? 1) * _rates[_currencies[originId]] /
                    world.Currencies[_currencies[originId]].UnitsPerDollar;
                var size = Math.Log(1 + Math.Max(0, Math.Min(target, spare)));
                var score = (1 + size * .2) * Math.Clamp(spare / Math.Max(.000001, target * .25), .05, 1) * (.25 + quality) * (1 + affinity / 250) /
                    (Math.Clamp(price, .6, 2) * (1 + 6 * expectedFreight + 4 * tariff));
                if (preferred) score *= 1 + 6 * partnerPlan!.ImportShare;
                if (search > 0)
                {
                    var history = InputSecurity.Fulfilment(previous);
                    // Distance is a cost even for a poor performer. Dividing
                    // keeps the bid positive on a long and unreliable route.
                    score *= (1 + search * (history - .5)) / (1 + search * .35 * pair.Distance);
                }
                // A verified supply agreement affects the next order, never
                // the inventory or transport limit used to fill it.
                if (adjustments.TryGetValue(seller.Id, out var adjustment)) score *= adjustment;
                var patron = partner && affinity > 0;
                score *= quota * (patron ? 1 + 3 * isolation : 1);
                var share = preferred ? Math.Max(portion, partnerPlan!.ImportShare) : patron ? portion + .45 * isolation : portion;
                if (links != null)
                {
                    var history = partners!.GetValueOrDefault(seller.Id);
                    var reliability = history?.Reliability ?? .72;
                    var lead = history?.Months ?? 0;
                    score *= (.6 + .5 * reliability) * (1 + .18 * Math.Min(1, lead / 18d)) /
                        (1 + .05 * pair.Distance + .3 * (seller.EconomyReport?.Links?.Bottleneck ?? 0));
                }
                if (fallback)
                    share = Math.Max(share, InputSecurity.RetainedShare(previous, normalShare, portion));
                var amount = Math.Min(spare, target * share);
                // Keep the requested quantity independent of settlement. For new bids,
                // discount output that has already sold or is reserved for other buyers.
                var reserved = capacity[originCountry] - spare;
                score *= StockScore(availableUsd[originCountry] - reserved, amount);
                if (previous is null && prior.Length > 0)
                    amount *= .5; // New sources ramp up before the first full contract.
                // Retain the best bids within the purchasing capacity. Equal scores keep catalog order.
                var rank = score * (standingOrder?.Reliability > .85 ? 4 : old is null ? 1 : 3 - 1.5 * search);
                var position = options.Count;
                while (position > 0 && rank.CompareTo(options[position - 1].Score) > 0) position--;
                if (position == supplierLimit) continue;
                if (options.Count == supplierLimit) options.RemoveAt(supplierLimit - 1);
                var contract = new Offer(new(pair.From, pair.To, amount), freight, tariff, quota, false,
                    old?.ReviewOn ?? world.Date.AddMonths(6), duties, terms?.Agreement, restricted);
                options.Insert(position, (rank, contract));
            }
            var unfilled = target;
            foreach (var selected in options)
            {
                var contract = selected.Contract;
                if (links != null || fallback)
                {
                    if (unfilled <= 0) break;
                    contract = contract with { Route = contract.Route with { Capacity = Math.Min(unfilled, contract.Route.Capacity) } };
                    unfilled -= contract.Route.Capacity;
                }
                room[_owners[contract.Route.From]] -= contract.Route.Capacity;
                yield return contract;
            }
        }
    }
}
