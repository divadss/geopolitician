using System.Buffers;
using System.Collections.Immutable;
using WorldSim.Core;
using static WorldSim.Simulation.MerchandiseData;

namespace WorldSim.Simulation;

public sealed partial class WorldEngine
{
    private sealed record FreightOption(string Mode, string? Via, int Days, double Room, double Rate);

    private sealed class Quote(int buyer, int seller, double limit, Lane lane)
    {
        internal readonly int Buyer = buyer, Seller = seller;
        internal readonly Lane Lane = lane;
        internal readonly double[] Values = new double[Count];
        internal double Limit = limit, Amount, Freight, Duty, FreightRate, ExtraDuty, PaymentRisk, Forward;
        internal double Industrial, Services, Retaliation, Price = 1, Control, Room, Load;
        internal int Days, Offset;
        internal string? Via, Origin;
        internal string Mode = "land";
        internal IndustrialDuties Rates;
        internal TradeInvoice? Prior;
        internal FreightOption? Standby;
        internal TradeShipment? Initial, Additional;
        internal DateOnly Until;

        internal double SupplierRoom(MarketBook book, CommerceDirective policy) =>
            book.TotalDemand * policy.SupplierLimit / 100 - Amount - Freight - Duty;
    }

    // Keep the strongest bids on both sides and rotate some places for entrants.
    // Compare buyers in money, not the percentage of each buyer's own basket.
    internal static void Shortlist(double[] weights, double[] demand, double[] supply, int month)
    {
        int n = demand.Length;
        var cutoff = new double[n];
        var row = new double[n];
        for (int i = 0; i < n; i++)
        {
            var sum = 0d;
            for (int j = 0; j < n; j++) sum += weights[i * n + j];
            var scale = sum > 0 ? demand[i] / sum : 0;
            for (int j = 0; j < n; j++)
            {
                weights[i * n + j] *= scale;
                row[j] = weights[i * n + j];
            }
            Array.Sort(row);
            cutoff[i] = row[Math.Max(0, n - 24)];
        }
        for (int j = 0; j < n; j++)
        {
            for (int i = 0; i < n; i++) row[i] = weights[i * n + j];
            Array.Sort(row);
            var bid = row[Math.Max(0, n - 12)];
            var kept = 0d;
            var untrimmed = 0d;
            var shortlisted = false;
            for (int i = 0; i < n; i++)
            {
                var k = i * n + j;
                untrimmed += weights[k];
                if (weights[k] > 0 && weights[k] >= cutoff[i]) shortlisted = true;
                else if (weights[k] < bid && (j + i + month) % 53 != 0)
                    weights[k] = 0;
                kept += weights[k];
            }
            // A shortlist changes which bids compete, not what buyers can pay.
            // Reoffer dropped invitations to the remaining eligible customers.
            // Size that second look by the geometric mean of initial interest
            // and capacity. MatchOrders still caps every buyer and seller.
            if (kept <= 0 || kept >= untrimmed) continue;
            var stranded = !shortlisted && kept * n < supply[j];
            var redirected = stranded ? supply[j] : Math.Min(supply[j], Math.Sqrt(untrimmed * supply[j]));
            if (kept >= redirected) continue;
            var scale = redirected / kept;
            for (int i = 0; i < n; i++) weights[i * n + j] *= scale;
        }
    }

    private void ClearMarkets(WorldState world, int[][]? moved, CustomsMonth? customs, CrossBorder[] accounts,
        Action<int, int, double> record, MarketBook[] books, double[] weights, double[] demand, double[] quotes, double[] supply,
        TradeGeography geography, IReadOnlySet<string> wars, double[] requested, double fill, double[] sellers, double[] buyers,
        WaterwayMonth? waterways)
    {
        int n = books.Length;
        var date = world.Date.AddMonths(-1);
        var settlement = SettlementCurrencies(Conversions(world.Europe), date);
        Shortlist(weights, quotes, supply, 12 * (date.Year - _scenario.Start.Year) + date.Month);
        MatchOrders(weights, quotes, supply, requested, fill);
        var sea = world.CivilTransport?.Maritime;
        var passages = sea?.Passages.ToDictionary(p => p.Id);
        var roads = moved == null ? _inland?.Land :
            _inland?.Land.ForOwners(CommercialNetwork.AccountingOwners(_regionCountries, moved));
        var land = roads == null ? null : new LandPassages.Month(roads, world, null, wars);
        var trains = land
            ?.ReserveTrains((from, to) =>
            {
                var order = weights[to * n + from] * books[to].GoodsShare;
                if (order <= 0 || geography.Lanes[to, from].Km >= 3200) return 0;
                var seller = books[from].Country.Id;
                var buyer = books[to].Country.Id;
                if (TradeTrial?.CutTransit == seller || TradeTrial?.CutTransit == buyer ||
                    TradeAccess.Fraction(seller, buyer, date, TradeSector.Industry) <= 0) return 0;
                return order;
            }, .4);
        var routes = new List<Quote>(n * 28);
        var (start, end, step) = TradeTrial?.ReverseOffers == true ? (n - 1, -1, -1) : (0, n, 1);
        for (int i = start; i != end; i += step)
        {
            var b = books[i];
            var buyer = b.Country;
            for (int j = start; j != end; j += step)
            {
                var value = weights[i * n + j];
                if (value <= 0) continue;
                var a = books[j];
                var seller = a.Country;
                var q = new Quote(i, j, value, geography.Lanes[i, j]);
                q.Prior = b.Last.GetValueOrDefault(seller.Id);
                var reverse = a.Last.GetValueOrDefault(buyer.Id);
                var negotiation = buyer.Society?.Office?.Agenda.Any(f => f.Partner == seller.Id &&
                    f is { Stage: "In force", Topic: DiplomaticFlows.Industry, Terms.Delay: 0 }) == true;
                var ties = CivilRelations.Link(buyer, seller.Id);
                var accepts = b.Policy?.Partner == seller.Id && b.Policy.Instrument != "control" && (ties?.Recognized ?? true) &&
                    (q.Prior?.Amount > 0 || (ties?.Commerce ?? 0) > .05) && a.FxRisk < .75;
                var ongoing = q.Prior?.Until > date;
                q.Until = ongoing ? q.Prior!.Until : negotiation || accepts ? date.AddMonths(24) :
                    q.Prior?.Amount > .05 * b.Past && b.FxRisk < .45 ? date.AddMonths(6) : date;
                if (q.Until > date)
                {
                    q.Forward = Math.Min(value, (q.Prior?.Amount ?? value) * (negotiation || accepts ? .76 : .45));
                    q.Price = ongoing ? q.Prior!.Price : a.Items.Average(p => p.Price);
                }
                var tariff = TrialDuty(seller.Id, buyer.Id);
                var unfair = a.Policy?.Instrument == "subsidy" && q.Prior?.Amount > .08 * b.Past;
                var threatened = TrialDuty(buyer.Id, seller.Id) > 0 || b.Policy?.Mode == "protect" && unfair;
                q.Retaliation = negotiation ? 0 : threatened ? Math.Min(.28, (q.Prior?.Retaliation ?? 0) + .045)
                    : Math.Max(0, (q.Prior?.Retaliation ?? 0) - .035);
                q.Rates = customs?.MerchandiseRates(i, j, buyer.PublicAccounts?.Law.Taxes.ImportLevy ?? 0) ?? default;
                q.ExtraDuty = tariff + q.Retaliation;
                q.Control = unfair ? .08 : 0;
                q.PaymentRisk = settlement[i] == settlement[j] ? 0 : .16 * b.FxRisk + .08 * a.FxRisk;
                var defaultRisk = (q.Prior?.Arrears ?? 0) / Math.Max(.001, q.Prior?.Amount ?? 0);
                q.Industrial = TradeAccess.Fraction(seller.Id, buyer.Id, date, TradeSector.Industry);
                q.Services = TradeAccess.Fraction(seller.Id, buyer.Id, date, TradeSector.Services);
                var adjacent = roads?.Adjacent(i, j) == true;
                var inland = _inland?.Overseas(seller.Id, buyer.Id) == true;
                var empty = Math.Clamp(1 - (reverse?.Amount ?? 0) / value, 0, 1);
                var delay = (int)(10 * (a.Congestion + b.Congestion)) + (q.Prior == null && b.Old != null ? 4 : 0);
                var multiplier = (1 + .35 * empty + b.Congestion + a.Congestion) / (a.Civil * b.Civil);
                var closed = TradeTrial?.CutTransit == buyer.Id || TradeTrial?.CutTransit == seller.Id;
                bool Blocked(string? route) => closed || route != null && _countryIndex.TryGetValue(route, out var via) &&
                    (wars.Contains(geography.Keys[i, via]) || wars.Contains(geography.Keys[j, via]));

                if (adjacent)
                {
                    q.Mode = "land";
                    q.Days = 1 + (int)(q.Lane.Km / 540);
                    // A direct road or river still crosses a border. Either
                    // neighbour may close the crossing without banning services.
                    q.Room = value * 2 * land!.GatewayAccess(j, i);
                }
                else
                {
                    q.Mode = inland ? "mixed" : "sea";
                    q.Via = inland ? b.Gateway ?? a.Gateway : null;
                    q.Room = 2 * value * (inland ? Math.Min(a.Gate, b.Gate) : 1);
                    q.Days = (inland ? 7 : 3) + (int)(q.Lane.Km / 680);
                    foreach (var name in q.Lane.Via)
                    {
                        if (passages?.GetValueOrDefault(name) is not { } p) continue;
                        if (p.RestrictedShare > .01) q.Via ??= name;
                        if (p.RestrictedShare >= .99 && name == "Hormuz") q.Room = 0;
                        else if (p.RestrictedShare >= .99) { q.Days += 14; q.Room *= .76; }
                        else q.Room *= 1 - .75 * p.RestrictedShare;
                        q.Days += (int)Math.Min(10, p.WaitDays);
                    }
                }
                if (Blocked(q.Via)) q.Room = 0;
                q.Days += delay;
                q.FreightRate = Math.Clamp(BaseFreight(q.Days) * multiplier, .004, .35);
                if (trains != null && trains.TryGetValue((j, i), out var trip) && !Blocked(trip.Via))
                {
                    // A train is an early dispatch. A full train does not
                    // cancel the regular service for later spot purchases.
                    if (q.Room > 0) q.Standby = new(q.Mode, q.Via, q.Days, q.Room, q.FreightRate);
                    q.Mode = "rail";
                    q.Via = trip.Via;
                    q.Room = trip.ValueUsd;
                    q.Days = (int)Math.Ceiling(trip.Journey!.Days) + delay;
                    q.FreightRate = Math.Clamp(BaseFreight(q.Days) * multiplier, .004, .35);
                }
                q.Limit *= Math.Clamp(1 - .42 * defaultRisk - .45 * q.PaymentRisk, .3, 1);
                routes.Add(q);
            }
        }

        if (waterways != null)
        {
            var roadsOnly = routes.Where(q => q.Mode == "land" && q.Room > 0 && q.Industrial > 0).ToArray();
            var discounts = waterways.DirectFreightDiscounts(roadsOnly.Select(q =>
                (books[q.Seller].Country.Id, books[q.Buyer].Country.Id, weights[q.Buyer * n + q.Seller] * books[q.Buyer].GoodsShare)));
            foreach (var q in roadsOnly)
            {
                var lane = (books[q.Seller].Country.Id, books[q.Buyer].Country.Id);
                if (!discounts.TryGetValue(lane, out var discount)) continue;
                q.Mode = "river";
                q.FreightRate = Math.Max(.004, q.FreightRate * (1 - discount));
            }
        }

        // Provisional contracts clear first. Spare orders then compete on the spot market.
        // Every additional dispatch consumes remaining buyer funds and seller capacity.
        var budget = (double[])demand.Clone();
        AllocateOrders(routes, books, demand, budget, supply, world, customs);
        foreach (var q in routes)
        {
            if (q.Amount <= 0) continue;
            var i = q.Buyer;
            var j = q.Seller;
            var cargo = 0d;
            for (int k = 0; k < Count; k++)
            {
                var product = books[i].Items[k];
                var amount = q.Values[k];
                if (k < Goods) cargo += amount;
                product.Squares += amount * amount;
                if (amount <= product.Largest) continue;
                product.Largest = amount;
                product.Supplier = books[j].Country.Id;
            }
            record(j, i, q.Amount);
            buyers[i] += q.Amount;
            sellers[j] += q.Amount;
            books[j].SalesSquares += q.Amount * q.Amount;
            if (q.Initial is { } first)
            {
                var extra = cargo - first.Amount;
                if (extra > 0)
                {
                    q.Additional = new(q.Mode, q.Via, q.Days, extra, q.Freight - first.Freight);
                    Transit(q.Via, extra, q.Additional.Freight);
                }
                // Restore the originally booked route even if nothing else shipped.
                q.Mode = first.Mode;
                q.Via = first.Via;
                q.Days = first.Days;
                Transit(first.Via, first.Amount, first.Freight);
            }
            else Transit(q.Via, cargo, q.Freight);

            void Transit(string? via, double goods, double freight)
            {
                if (goods <= 0 || via == null || !_countryIndex.TryGetValue(via, out var hub) || hub == j || hub == i) return;
                var fee = .26 * freight;
                books[hub].TransitFees += fee;
                accounts[hub].TransitRevenue += fee;
                accounts[hub].TransitCargo += goods;
                record(hub, j, fee);
            }
        }
        var actual = routes.Where(q => q.Amount > 0).ToDictionary(q => (q.Buyer, q.Seller));
        for (int i = 0; i < n; i++)
        {
            var b = books[i];
            foreach (var old in b.Last.Values)
                if ((!_countryIndex.TryGetValue(old.Seller, out var j) || !actual.ContainsKey((i, j))) &&
                    old.Deferred + old.Arrears > .0001 && _countryIndex.TryGetValue(old.Seller, out j))
                    routes.Add(new(i, j, 0, geography.Lanes[i, j]) { Prior = old, Until = date });
        }
        foreach (var q in routes)
        {
            if (q.Amount <= 0 && q.Prior == null) continue;
            if (q.Amount <= 0 && (q.Prior!.Deferred + q.Prior.Arrears <= .0001 ||
                books[q.Buyer].Invoices.Any(t => t.Seller == books[q.Seller].Country.Id))) continue;
            var reverse = actual.GetValueOrDefault((q.Seller, q.Buyer));
            SettleInvoice(world, books, q, reverse, settlement);
        }
        foreach (var (i, b) in books.Index())
        {
            var buys = b.Purchases;
            var stages = accounts[i].Other?.Orders ?? new(0, 0, 0, 0);
            // Multiple exchange rates can make part of an approved order
            // unavailable to the buyer before the first quote.
            stages = stages with { MatchedUsd = b.TotalDemand - Math.Max(0, budget[i]) };
            accounts[i].Other = new OtherTrade(buys[0], buys[1], buys[2], buys[3], 0) { Orders = stages };
            accounts[i].Merchandise = CloseBook(world, moved, i, b, stages, sellers[i], buyers[i]);
        }
    }

    // A small residual participates in the next round through a square root.
    // Keep the low digits when adding small orders to national totals so that
    // changing the order of offers cannot create a new purchase.
    private struct TradeSum
    {
        private double _sum, _error;
        internal readonly double Total => _sum + _error;

        internal void Add(double value)
        {
            // Neumaier summation. All orders and payments are non-negative.
            var next = _sum + value;
            _error += _sum >= value ? (_sum - next) + value : (value - next) + _sum;
            _sum = next;
        }
    }

    internal struct Reservation
    {
        private TradeSum _requested;
        internal double Share;
        internal void Request(double value) => _requested.Add(value);
        internal readonly double Granted(double request) => request * Share;
        internal void Allocate(double available) => Share = ShareAvailable(available, _requested.Total);
    }

    private struct Offer
    {
        internal double Value, Tariff, Price, ForeignShare;
    }

    // Each pass uses the same opening stocks for every offer. Assign physical
    // goods first, then share cash, border capacity and shipping space before
    // the first invoice is paid. Reuse the buffer across passes and months.
    private void AllocateOrders(List<Quote> routes, MarketBook[] books, double[] demand, double[] budget,
        double[] supply, WorldState world, CustomsMonth? customs)
    {
        var pool = ArrayPool<Offer>.Shared;
        var pending = pool.Rent(checked(Count * routes.Count));
        try
        {
            // Settle the committed basket at its agreed price first. A
            // rejected contract line can compete later only at the spot price.
            var contracts = routes.Exists(q => q.Forward >= OneCent);
            for (int pass = contracts ? -1 : 0; pass < 4; pass++)
            {
                foreach (var book in books)
                {
                    book.Cost = book.Cargo = book.Sea = default;
                    foreach (var item in book.Items) item.NextRound();
                    if (book.Focus >= 0 && book.Policy?.Instrument == "subsidy")
                    {
                        var line = book.Items[book.Focus];
                        line.Subsidy = line.Offer > line.Sold
                            ? Math.Clamp((book.SupportBudget - book.Support) / (line.Offer - line.Sold), 0, .04) : 0;
                    }
                }
                var count = 0;
                foreach (var q in routes)
                {
                    var i = q.Buyer;
                    var j = q.Seller;
                    q.Offset = -1;
                    if (pass < 0 && q.Forward < OneCent) continue;
                    var b = books[i];
                    var limit = Math.Min(budget[i], supply[j] - books[j].Proceeds.Total);
                    if (limit < OneCent) continue;
                    if (b.Policy is { } rule)
                        limit = Math.Min(limit, q.SupplierRoom(b, rule));
                    var amount = Math.Min(limit, pass switch
                    {
                        -1 => Math.Min(q.Forward, q.Limit),
                        0 => q.Limit - q.Amount,
                        1 => .75 * q.Limit,
                        2 => 1.8 * q.Limit,
                        _ => 3 * q.Limit
                    });
                    if (amount < OneCent) continue;
                    if (q.Standby is { } option && q.Room < OneCent && pass >= 0 &&
                        b.ShipSpace > OneCent && books[j].ShipSpace > OneCent)
                    {
                        var shipped = 0d;
                        for (int k = 0; k < Goods; k++) shipped += q.Values[k];
                        q.Initial = new(q.Mode, q.Via, q.Days, shipped, q.Freight);
                        q.Standby = null;
                        q.Mode = option.Mode;
                        q.Via = option.Via;
                        q.Room = option.Room;
                        q.Days = option.Days;
                        q.FreightRate = option.Rate;
                    }
                    if (!Bid(q, b, books[j], amount, pass, world, customs, pending.AsSpan(count, Count))) continue;
                    q.Offset = count;
                    count += Count;
                }
                if (count == 0 && pass >= 0) break;
                if (pass < 0)
                    foreach (var q in routes) q.Forward = 0;
                if (count == 0) continue;

                // One exporter cannot offer the same units to every buyer.
                // Allocate orders against stocks available after seller quotas.
                foreach (var book in books)
                    foreach (var item in book.Items)
                        item.Asks.Allocate(item.Offer - item.Sold);
                foreach (var q in routes)
                {
                    if (q.Offset < 0) continue;
                    var bids = pending.AsSpan(q.Offset, Count);
                    var first = books[q.Seller].Items;
                    var second = books[q.Buyer].Items;
                    for (int k = 0; k < Count; k++)
                    {
                        if (bids[k].Value <= 0) continue;
                        bids[k].Value *= first[k].Asks.Share;
                        second[k].Bids.Request(bids[k].Value);
                    }
                }
                foreach (var book in books)
                    foreach (var item in book.Items)
                        item.Bids.Allocate(item.Need - item.Bought);
                foreach (var q in routes)
                    if (q.Offset >= 0)
                        QuoteCost(q, books[q.Buyer], pending.AsSpan(q.Offset, Count));
                for (int i = 0; i < books.Length; i++) books[i].Cost.Allocate(budget[i]);

                // A bidder with cash for only a fraction of the invoice must
                // not occupy a ship or border slot for the unfunded part.
                foreach (var q in routes)
                    if (q.Offset >= 0 && q.Load > 0) ReserveFreight(q, books[q.Buyer], books[q.Seller]);
                foreach (var b in books)
                {
                    b.Cargo.Allocate(b.Border);
                    b.Sea.Allocate(b.ShipSpace);
                }
                foreach (var q in routes)
                {
                    if (q.Offset < 0) continue;
                    var charges = q.Duty + q.Freight;
                    var invoiced = Dispatch(q, books[q.Buyer], books[q.Seller], pending.AsSpan(q.Offset, Count));
                    if (pass < 0) q.Forward = invoiced;
                    var buyer = books[q.Buyer];
                    buyer.Payments.Add(invoiced + (q.Duty + q.Freight - charges));
                    budget[q.Buyer] = demand[q.Buyer] - buyer.Payments.Total;
                    books[q.Seller].Proceeds.Add(invoiced);
                }
            }
        }
        finally
        {
            pool.Return(pending);
        }
    }

    private const double OneCent = 1e-8;

    private static double ShareAvailable(double available, double requested) =>
        available >= requested || requested <= 0 ? 1 : Math.Max(0, available) / requested;

    private bool Bid(Quote q, MarketBook b, MarketBook a, double ceiling, int pass,
        WorldState world, CustomsMonth? customs, Span<Offer> proposals)
    {
        Span<double> shares = stackalloc double[Count];
        var sum = 0d;
        var contracted = pass < 0;
        var buyer = b.Country.Id;
        var seller = a.Country.Id;
        var language = q.Lane.Language + (CivilRelations.Link(b.Country, seller)?.Contact ?? 0);
        var switching = q.Prior == null && b.Old != null ? .93 : 1;
        var historic = Math.Exp(-Math.Max(0, world.Date.Year - _scenario.Start.Year) / 12d);
        for (int k = 0; k < Count; k++)
        {
            var p = b.Items[k];
            var s = a.Items[k];
            var need = p.Need - p.Bought;
            var offer = s.Offer - s.Sold;
            shares[k] = 0;
            // Values are in millions of USD. A residual smaller than a cent
            // after proportional settlement is not another order. Including
            // it in the square-root weights magnifies summation error.
            if (need < OneCent || offer < OneCent || (k < Goods ? q.Industrial : q.Services) <= 0) continue;
            if (k == a.Focus && a.Policy?.Instrument == "control" &&
                (a.Policy.Partner == null || a.Policy.Partner == buyer)) continue;
            if (k == 10 && a.Country.Exposure?.TechnologyGap > .75) continue;
            var preference = k < Goods ? 1 + 4 * (q.Lane.Mix?[k] ?? 0) * historic :
                k == 15 ? (1 + language + a.Digital) * (1 + .42 * (b.Wealth - a.Wealth)) :
                k == 19 ? 1 + a.Digital * a.Skills : 1;
            shares[k] = contracted && q.Prior is { Amount: > 0 } signed ? signed.Goods[k] :
                Math.Sqrt(need * offer) * preference * s.Quality;
            sum += shares[k];
        }
        if (sum <= 0) return false;
        // A missing component cannot transfer its contracted volume to
        // another line or to services that are exempt from the restriction.
        if (contracted && q.Prior is { Amount: > 0 } prior) sum = prior.Amount;
        proposals.Clear();
        var cargo = 0d;
        var any = false;
        for (int k = 0; k < Count; k++)
        {
            if (shares[k] <= 0) continue;
            var p = b.Items[k];
            var s = a.Items[k];
            var service = k >= Goods;
            var quality = Math.Max(0, p.Quality - s.Quality);
            var price = Math.Max(.4, (contracted ? q.Price : s.Price) *
                (.84 + .16 * s.Quality - s.Subsidy + .08 * q.PaymentRisk));
            var extra = q.ExtraDuty + (k == a.Focus ? q.Control : 0) +
                (b.Policy?.Mode == "protect" ? .065 : b.Policy?.Mode == "open" ? -.04 : 0);
            var tariff = service ? 0 : ImportDuty(q.Rates, k, extra);
            var foreignShare = 0d;
            // Only stocks on hand can be resold. Reserve the same units per
            // invoiced dollar across routes, up to 26% of each shipment.
            if (!service && s.Foreign > .18 * s.Opening && a.Hub >= .96 &&
                s.PriorOrigin is { } source && source != buyer)
            {
                foreignShare = Math.Min(.26, s.Foreign * price / (s.Offer - s.Sold));
                if (customs != null && _countryIndex.TryGetValue(source, out var origin))
                {
                    var rates = customs.MerchandiseRates(q.Buyer, origin, b.Country.PublicAccounts?.Law.Taxes.ImportLevy ?? 0);
                    tariff += foreignShare * (ImportDuty(rates, k, extra) - tariff);
                }
            }
            // The ceiling is an invoice amount. QuoteCost adds tariffs
            // and shipping to the cash call once the products are allocated.
            var value = Math.Min(p.Need - p.Bought, Math.Min(s.Offer - s.Sold,
                ceiling * shares[k] / sum * switching * (service ? q.Services : q.Industrial) /
                (1 + quality * (pass == 0 ? 1.2 : .2))));
            if (value <= 0) continue;
            proposals[k] = new() { Value = value, Tariff = tariff, Price = price, ForeignShare = foreignShare };
            if (!service) cargo += q.Mode == "rail" ? value : value / price;
        }
        // Never reserve a product for a route that cannot carry it. Service
        // orders do not need freight capacity on the same pair of countries.
        var routeShare = ShareAvailable(q.Room, cargo);
        if (b.Policy is { } policy)
        {
            // The cabinet cap is all-in. A bid for the remaining invoice
            // value alone can overshoot it on the very first shipment.
            double requested = 0;
            for (int k = 0; k < Count; k++)
            {
                ref readonly var bid = ref proposals[k];
                requested += k < Goods ? bid.Value * routeShare * (1 + bid.Tariff + q.FreightRate) : bid.Value;
            }
            var allowed = ShareAvailable(q.SupplierRoom(b, policy), requested);
            if (allowed < 1)
                for (int k = 0; k < Count; k++) proposals[k].Value *= allowed;
        }
        for (int k = 0; k < Count; k++)
        {
            ref var bid = ref proposals[k];
            if (bid.Value <= 0) continue;
            if (k < Goods && routeShare < 1)
            {
                b.Items[k].FreightClaims.Deny(bid.Value * (1 - routeShare));
                bid.Value *= routeShare;
                if (bid.Value <= 0) continue;
            }
            a.Items[k].Asks.Request(bid.Value);
            any = true;
        }
        return any;
    }

    private static double ImportDuty(IndustrialDuties rates, int product, double extra)
    {
        var duty = product switch
        {
            5 or 6 => rates.Metals,
            9 or 10 => rates.Electronics,
            11 or 12 => rates.Vehicles,
            _ => rates.Machinery
        };
        return Math.Clamp(duty + extra, 0, .85);
    }

    private static void QuoteCost(Quote q, MarketBook b, Span<Offer> bids)
    {
        var cargo = 0d;
        for (int k = 0; k < Count; k++)
        {
            ref var bid = ref bids[k];
            if (bid.Value <= 0) continue;
            var value = bid.Value * b.Items[k].Bids.Share;
            // Freight contracts and duties are ad valorem. A price increase
            // does not change the space occupied by the same consignment.
            if (k < Goods) cargo += value / bid.Price;
            bid.Value = value;
            b.Cost.Request(value * (1 + bid.Tariff + (k < Goods ? q.FreightRate : 0)));
        }
        q.Load = cargo;
    }

    private static void ReserveFreight(Quote q, MarketBook b, MarketBook a)
    {
        var cargo = b.Cost.Granted(q.Load);
        a.Cargo.Request(cargo);
        b.Cargo.Request(cargo);
        if (q.Mode is "mixed" or "sea")
        {
            a.Sea.Request(cargo);
            b.Sea.Request(cargo);
        }
    }

    private static double Dispatch(Quote q, MarketBook b, MarketBook a, ReadOnlySpan<Offer> bids)
    {
        var seller = a.Country.Id;
        var spent = 0d;
        var sea = q.Mode is "mixed" or "sea";
        var shipping = Math.Min(b.Cargo.Share, a.Cargo.Share);
        if (sea) shipping = Math.Min(shipping, Math.Min(a.Sea.Share, b.Sea.Share));
        var funded = b.Cost.Granted(shipping);
        for (int k = 0; k < Count; k++)
        {
            ref readonly var bid = ref bids[k];
            if (bid.Value <= 0) continue;
            var service = k >= Goods;
            var value = bid.Value * (service ? b.Cost.Share : funded);
            if (!service && b.Cost.Share > funded) b.Items[k].FreightClaims.Deny(bid.Value * (b.Cost.Share - funded));
            if (value <= 0) continue;
            var s = a.Items[k];
            var p = b.Items[k];
            var tariff = bid.Tariff;
            var quality = Math.Max(0, p.Quality - s.Quality);
            var units = value / bid.Price;
            if (!service)
            {
                // A booked rail passage is contractually limited in dollars.
                q.Room -= q.Mode == "rail" ? value : units;
                a.Border -= units;
                b.Border -= units;
                if (sea) { a.ShipSpace -= units; b.ShipSpace -= units; }
            }

            var freight = service ? 0 : value * q.FreightRate;
            var delayed = service ? 0 : units * Math.Min(.96, q.Days / 31d);
            var forwarded = bid.ForeignShare * units;
            if (forwarded > 0)
            {
                q.Origin ??= s.PriorOrigin;
                s.Foreign = Math.Max(0, s.Foreign - forwarded);
                s.Reexport += forwarded;
                a.Turnover += forwarded * bid.Price;
            }
            var received = units - delayed;
            var fromSeller = received * (1 - bid.ForeignShare);
            if (fromSeller > p.OriginVolume)
            {
                p.Origin = seller;
                p.OriginVolume = fromSeller;
            }
            p.Received += received;
            p.Shipped += units;
            p.Purchases.Add(value);
            p.Freight += freight;
            p.Duty += value * tariff;
            p.Substitution += quality * value;
            s.Sales.Add(value);
            s.Exported += units;
            q.Freight += freight;
            q.Duty += value * tariff;
            q.Values[k] += value;
            b.Purchases[Use(k)] += value;
            a.Support += s.Subsidy * value;
            q.Amount += value;
            spent += value;
        }
        return spent;
    }
}
