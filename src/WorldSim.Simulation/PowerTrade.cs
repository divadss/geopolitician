using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class PowerMarket
{
    private readonly record struct Offer(Book Seller, Route Route, double Price, double Fee, double Access, double Score,
        double TransitRent = 0);

    // Price at the destination includes the bargaining margin of pipeline
    // intermediaries. A producer able to divert its whole surplus to other
    // physical outlets (including LNG) can decline their terms.
    internal static double PipelineRent(double extraction, double domestic, double alternate, int transit)
    {
        if (extraction <= 0 || transit == 0) return 0;
        var captive = Math.Clamp((extraction - domestic - Math.Max(0, alternate)) / extraction, 0, 1);
        return .55 * captive * Math.Min(1, transit / 3d);
    }

    // After repeated outages, an isolated grid procures a firm share of
    // this month's generator fuel before the ordinary spot round. Contracts
    // clear first. Local production, stocks and deliveries reduce the order.
    internal static double EssentialFuel(double deficit, double power, double demand, double available) =>
        Math.Max(0, Math.Min(demand, .85 * power / Conversion[2]) * deficit - available);

    // A failed offer is not an invoice. After all substitutes have traded,
    // a queue can claim each unit of residual demand and seller stock once.
    internal sealed class FuelQueue
    {
        private readonly Dictionary<string, double> _demand = [];
        private readonly Dictionary<string, double> _stock = [];

        internal double Claim(string buyer, string seller, double unshipped, double need, double available)
        {
            var pending = _demand.GetValueOrDefault(buyer);
            var held = _stock.GetValueOrDefault(seller);
            var claim = Math.Min(unshipped, Math.Min(need - pending, available - held));
            if (claim <= 1e-9) return 0;
            _demand[buyer] = pending + claim;
            _stock[seller] = held + claim;
            return claim;
        }
    }

    private Dictionary<(string, string), double> EnergyRestrictions(WorldState world, DateOnly month)
    {
        var end = month.AddMonths(1);
        var active = (world.Security?.Sanctions ?? []).Where(a => a.ImplementedOn < end && !(a.EndedOn <= month))
            .ToDictionary(a => a.Id);
        return (_scenario.Security?.Sanctions ?? []).Where(s => s.Instrument == SanctionInstrument.Energy && active.ContainsKey(s.Id))
            .GroupBy(s => (s.Issuer, s.Target)).ToDictionary(g => g.Key, g => g.Max(s =>
            {
                var record = active[s.Id];
                var first = Math.Max(month.DayNumber, record.ImplementedOn!.Value.DayNumber);
                var until = Math.Min(end.DayNumber, (record.EndedOn ?? end).DayNumber);
                return s.RestrictedShare * Math.Max(0, until - first) / (end.DayNumber - month.DayNumber);
            }));
    }

    private void Trade(int k, Dictionary<string, Book> books, double[] flows, MaritimeTrade? shipping,
        WorldState world, Dictionary<string, DisputeState> disputes, IReadOnlySet<string> wars, DateOnly month, double price, Link?[] network,
        CustomsMonth? customs, Dictionary<(string, string), double> bans)
    {
        var partners = Atlas.Partners[k];
        double Access(string a, string b, string? pair = null)
        {
            if (wars.Count > 0 && wars.Contains(pair ?? BilateralDiplomacy.Key(a, b))) return 0;
            return 1 - bans.GetValueOrDefault((a, b));
        }
        foreach (var b in books.Values)
        {
            var gap = Math.Clamp((b.Need[k] - b.Output[k]) / Math.Max(.001, b.Need[k]), -1, 1);
            var rate = k switch
            {
                4 => .68 * price + .32 * b.Plants.Sum(p => p.Output * p.Cost) / (45 * Math.Max(.001, b.Output[4])),
                1 => .82 * price + .18 * (b.Old?.GasPrice ?? price),
                _ => price
            };
            b.Prices[k] = Math.Clamp(rate * (1 + (k is 1 or 4 ? .17 : .045) * gap), .35, 4);
            if (k == 4) b.Wholesale = b.Prices[k];
        }
        var sellers = books.Values.Where(s => Available(s) > 1e-9).ToDictionary(s => s.Id);
        double Available(Book s) => k == 4
            ? Math.Max(0, s.GridOutput - s.GridDemand + s.Imports[k] - s.Exports[k])
            : s.Available(k);
        double Need(Book b) => k == 4
            ? b.GridDemand - b.GridOutput + b.Exports[k] - b.Imports[k]
            : b.Need[k] + b.Target[k] - b.Balance(k) - b.Afloat[k] +
                Math.Min(b.Overdue[k], Math.Max(0, b.Need[k] - b.Balance(k)));

        // Count each functioning border once. The path atlas may contain
        // many downstream destinations behind the same border.
        if (k == 1)
        {
            foreach (var link in network)
            {
                if (link?.Line is not { Carrier: 1, Capacity: > 0 } gas) continue;
                if (sellers.TryGetValue(gas.A, out var a))
                    a.PipelineCapacity += gas.Capacity * Access(gas.A, gas.B) *
                        TradeAccess.Fraction(gas.A, gas.B, month, TradeSector.Energy, world.Security);
                if (sellers.TryGetValue(gas.B, out var b))
                    b.PipelineCapacity += gas.Capacity * Access(gas.B, gas.A) *
                        TradeAccess.Fraction(gas.B, gas.A, month, TradeSector.Energy, world.Security);
            }
        }

        var observed = new HashSet<(string, string)>();
        Offer? Quote(Book b, Book s, Route route, EnergyContract? deal = null)
        {
            // The measured opening profile is gross border traffic, including
            // transit. Do not book a second through-flow on the same border.
            foreach (var i in route.Legs)
            {
                if (network[i] is not { Remaining: > 1e-10 } edge) return null;
                if (route.Via.Length > 0 && observed.Contains((edge.Line.A, edge.Line.B))) return null;
            }
            var pair = BilateralDiplomacy.Key(b.Id, s.Id);
            var access = Access(s.Id, b.Id, pair);
            if (TradeAccess.Fraction(s.Id, b.Id, month, TradeSector.Energy, world.Security) == 0) return null;
            var prior = s.Id;
            foreach (var id in route.Via)
            {
                if (!books.ContainsKey(id)) return null;
                access = Math.Min(access, Math.Min(Access(prior, id), Math.Min(Access(id, s.Id), Access(id, b.Id))));
                prior = id;
            }
            if (route.Mode != "pipeline" && route.Mode != "grid" && _links.TryGetValue((s.Id, b.Id), out var link))
                access = Math.Min(access, Math.Clamp(flows[link] / Math.Max(.001, _scenario.EnergyLinks[link].MonthlyUnits), 0, 1));
            if (access <= 0) return null;
            var affinity = BilateralDiplomacy.Score(b.Id, s.Id, null,
                disputes.GetValueOrDefault(pair), world.Security?.DiplomaticRelations, pair).FromFirst;
            if (affinity <= -85) return null;
            var buyer = world.Countries[b.Index];
            var demand = disputes.GetValueOrDefault(pair)?.Politics?.Demand;
            if (demand is { Request: "Trade concessions", Status: "Pending" or "Refused" }
                && demand.Issuer == s.Id && demand.Deadline.AddMonths(3) > month)
                access *= 1 - .35 * demand.Leverage;
            var policy = _scenario.Countries[b.Index].Access;
            var supplier = _scenario.Countries[s.Index].Access;
            var preferred = policy?.Patron == s.Id && affinity >= 0;
            if ((policy?.Embargo == s.Id || supplier?.Embargo == b.Id) && affinity < 20) return null;
            if (buyer.Access is { } controls)
            {
                if (!preferred) access *= 1 - .55 * controls.Isolation * controls.Isolation;
                // Exceptional credit from a friendly supplier softens a shortage
                // of hard currency. Sanctions and route limits still apply.
                if (buyer.EconomyReport?.External is { ImportsUsd: > 0 } external)
                {
                    var liquidity = (external.ExportsUsd + external.LiquidUsd / 3) / external.ImportsUsd;
                    var shortage = Math.Clamp(1 - liquidity, 0, 1);
                    access *= 1 - shortage * controls.Isolation * (preferred ? .35 : .9);
                }
            }
            var fee = route.Mode switch
            {
                "grid" => .025,
                "pipeline" => .035,
                "LNG" => .16,
                "rail" => .06,
                _ => .09
            };
            fee += .025 * route.Via.Length;
            if (route.Mode is "LNG" or "freight")
                fee += .0006 * _supplierRank[b.Index][s.Index];
            if (route.Gateway != null) fee += .035;
            var rate = deal == null ? s.Prices[k] : .94 * deal.Price + .06 * s.Prices[k];
            var established = partners.Contains(b.Id + "-" + s.Id);
            var exportBias = k == 4 && Atlas.NetImports.GetValueOrDefault(s.Id) < 0 && month.Year == _scenario.Start.Year
                ? .16 : 0;
            var rent = 0d;
            if (k == 1 && route.Via.Length > 0 && route.Mode == "pipeline")
            {
                // Legs are stored from the buyer to the supplier. Exclude
                // the seller's current outlet from the alternatives.
                var outlet = network[route.Legs[^1]]!.Line.Capacity * Access(s.Id, route.Via[0]);
                var alternate = s.Liquefy + Math.Max(0, s.PipelineCapacity - outlet);
                rent = rate * PipelineRent(s.Output[k], s.Need[k], alternate, route.Via.Length);
            }
            var duty = (rate + fee - .025 * route.Via.Length - rent) * (customs?.Primary(b.Index, s.Index, true) ?? 0);
            var score = rate + fee + duty - (preferred ? .15 : 0) - exportBias - (established ? .11 : 0) - Math.Clamp(affinity, -80, 80) * .00025;
            if (k == 4)
            {
                score /= 1 - .018 * route.Via.Length;
                if (EconomicHistory.Northern(b.Id) && EconomicHistory.Northern(s.Id))
                {
                    // Price priority in the Nordic spot market. Existing
                    // contracts without a minimum do not reserve grid capacity.
                    var water = s.Id is "NOR" or "SWE" ? .19 * (s.Runoff - 1) : 0;
                    if (deal == null || deal.Minimum == 0) rate = Math.Max(.1, rate - water);
                    score = (rate + fee + duty) / (1 - .018 * route.Via.Length);
                }
            }
            return new(s, route, rate, fee, access, score, rent);
        }

        double Limit(Book b, Offer offer)
        {
            var s = offer.Seller;
            double used = 0;
            foreach (var p in b.Purchases)
                if (p.Carrier == k && p.Supplier == s.Id && p.Mode == offer.Route.Mode) used += p.Volume;
            var cap = offer.Route.Mode switch
            {
                "grid" or "pipeline" => double.PositiveInfinity,
                "LNG" => Math.Min(b.Receive, s.Liquefy),
                "rail" => b.Need[k] * (k == 0 ? .12 : .8),
                _ => Math.Min(b.Need[k] * .8, s.Output[k] * .65)
            };
            cap = cap * offer.Access - used;
            if (offer.Route.Mode == "LNG") cap = Math.Min(cap, Math.Min(b.Receive - b.AtSea, s.Liquefy - s.Sent));
            foreach (var i in offer.Route.Legs)
            {
                var edge = network[i]!;
                var allowed = offer.Access >= 1 ? edge.Remaining :
                    Math.Min(edge.Remaining, edge.Line.Capacity * offer.Access - used);
                cap = Math.Min(cap, allowed);
            }
            return Math.Max(0, cap);
        }

        List<(Book Buyer, Offer Bid, double Missing)>? delayed = null;
        double Deliver(Book b, Offer offer, double volume, EnergyContract? contract = null)
        {
            var cap = Limit(b, offer);
            var q = Math.Min(volume, cap);
            if (q <= 1e-9) return 0;
            var s = offer.Seller;
            var route = offer.Route;
            if (route.Mode is "LNG" or "freight")
            {
                var traffic = CargoType(k);
                var committed = Math.Min(q, contract?.Minimum ?? 0);
                q = shipping!.Fuel(route.OriginPort ?? s.Id, route.Gateway ?? b.Id, traffic, q, UnitPrice[k] * offer.Price, s.Id, b.Id);
                if (committed - q > 1e-9) (delayed ??= []).Add((b, offer, committed - q));
                if (q <= 0) return 0;
                var outstanding = shipping.Transit(traffic, b.Id).Closing;
                b.Imports[k] += Math.Max(0, q - (outstanding - b.Afloat[k]));
                b.Afloat[k] = outstanding;
                if (route.Mode == "LNG") s.Sent += q;
            }
            foreach (var i in route.Legs)
            {
                var leg = network[i]!;
                leg.Line = leg.Line with { Used = leg.Line.Used + q };
            }
            if (route.Mode is not ("LNG" or "freight")) b.Imports[k] += q;
            s.Exports[k] += q;
            var transit = q * UnitPrice[k] * .025;
            if (offer.TransitRent > 0) transit += q * UnitPrice[k] * offer.TransitRent / route.Via.Length;
            foreach (var id in route.Via) books[id].Fees += transit;
            var invoice = q * UnitPrice[k] * (offer.Price + offer.Fee);
            b.Paid += invoice;
            s.Earned += invoice - transit * route.Via.Length;
            if (contract == null && (route.Legs.Length > 0 || route.Mode == "LNG" || partners.Contains(b.Id + "-" + s.Id)) &&
                !b.Contracts.Any(c => c.Carrier == k && c.Supplier == s.Id))
            {
                var client = world.Countries[b.Index];
                var longTerm = route.Mode == "LNG" && b.Output[k] < .25 * b.Need[k] && (client.EconomyReport?.Funding?.Stress ?? 0) < .35 &&
                    (client.Progress?.Review?.Affairs?.Credibility ?? .5) >= .4;
                contract = new(k, s.Id, route.Mode, longTerm ? 120 : 24,
                    k == 4 ? 0 : longTerm ? .72 * Math.Min(q, b.Need[k] * .35) : .65 * q, offer.Price);
                b.Contracts.Add(contract);
            }
            // The contract carries the delivered commodity quote forward.
            // Only the settled flow reports the producer's net price. Never
            // compound the transit deduction when a contract is renewed.
            b.Purchases.Add(new(s.Id, k, route.Mode, q, cap, offer.Price - offer.TransitRent,
                offer.Fee + offer.TransitRent, route.Via.FirstOrDefault(),
                contract?.Months ?? 0, route.Via, invoice, transit * route.Via.Length, contract?.Minimum ?? 0));
            return q;
        }

        // A measured flow can fulfil a contract without resetting its term or fixed price.
        foreach (var b in books.Values)
            foreach (var c in b.Old?.Contracts ?? [])
                if (c.Carrier == k && c.Months > 1)
                    b.Contracts.Add(c with { Months = c.Months - 1 });
        var matched = new HashSet<(string Seller, string Buyer)>();

        // Observed gross exchange represents different hours in the month. Match
        // counterflows first, then schedule the residual within available production.
        if (k == 4)
        {
            // Reserve a firm tranche before spot bids. The normal route checks
            // still enforce generation, transmission, transit and embargo limits.
            if (books.TryGetValue("BRA", out var brazil) && books.ContainsKey("PRY") &&
                _paths[(4, "BRA")].Any(p => p.Supplier == "PRY" && p.Legs.Length == 1) &&
                !brazil.Contracts.Any(c => c.Carrier == 4 && c.Supplier == "PRY" && c.Minimum > 0) &&
                month < _scenario.Start.AddYears(20))
            {
                brazil.Contracts.RemoveAll(c => c.Carrier == 4 && c.Supplier == "PRY");
                brazil.Contracts.Add(new(4, "PRY", "grid", 12 * (20 + _scenario.Start.Year - month.Year)
                    + _scenario.Start.Month - month.Month, ItaipuMonthly, .70));
            }
            if (month == _scenario.Start)
                foreach (var seller in books.Values)
                    if (EconomicHistory.Development(seller.Id) is { PowerSales: > 0 } plan &&
                        books.TryGetValue(plan.Partner, out var buyer) &&
                        _paths[(4, buyer.Id)].Any(p => p.Supplier == seller.Id && p.Legs.Length == 1))
                        buyer.Contracts.Add(new(4, seller.Id, "grid", 240, plan.PowerSales / 12, .70));
            var retention = Math.Max(0, 1 - .1 * (month.Year - _scenario.Start.Year));
            var patterns = Atlas.Exchanges.Where(e => e.Month == month.Month && retention > 0)
                .ToDictionary(e => (e.A, e.B), e => e with { Volume = e.Volume * retention });
            // Intramonth off-peak purchases and peak sales net to zero. Both directions
            // use actual line capacity, bilateral access and separately invoiced deliveries.
            if (books.TryGetValue("CHE", out var alpine))
            {
                foreach (var neighbor in new[] { "FRA", "DEU", "ITA", "AUT" })
                {
                    if (patterns.ContainsKey(("CHE", neighbor)) || patterns.ContainsKey((neighbor, "CHE")) ||
                        !books.TryGetValue(neighbor, out var partner)) continue;
                    var peak = Math.Min(alpine.GridOutput, partner.GridOutput) *
                        (neighbor == "AUT" ? .025 : .065) * Math.Clamp(.55 + alpine.Reservoir / 8.8, .55, 1.4);
                    patterns[("CHE", neighbor)] = new("CHE", neighbor, month.Month, peak);
                    patterns[(neighbor, "CHE")] = new(neighbor, "CHE", month.Month, peak);
                }
            }
            foreach (var e in patterns.Values.Where(e => string.CompareOrdinal(e.A, e.B) < 0))
            {
                if (!books.TryGetValue(e.A, out var a) || !books.TryGetValue(e.B, out var b)) continue;
                var ab = _paths[(4, b.Id)].FirstOrDefault(p => p.Supplier == a.Id && p.Legs.Length == 1);
                var ba = _paths[(4, a.Id)].FirstOrDefault(p => p.Supplier == b.Id && p.Legs.Length == 1);
                var dealAB = b.Contracts.FirstOrDefault(c => c.Carrier == k && c.Supplier == a.Id);
                var dealBA = a.Contracts.FirstOrDefault(c => c.Carrier == k && c.Supplier == b.Id);
                if (ab == null || ba == null || Quote(b, a, ab, dealAB) is not { } x ||
                    Quote(a, b, ba, dealBA) is not { } y) continue;
                var reverse = patterns[(e.B, e.A)].Volume;
                var paired = Math.Min(Math.Min(e.Volume, reverse), Math.Min(a.Output[4], b.Output[4]) * .5);
                paired = Math.Min(paired, Math.Min(Limit(b, x), Limit(a, y)) * .5);
                void Profile(Book buyer, Offer offer, double volume, EnergyContract? contract)
                {
                    if (volume <= 1e-9) return;
                    contract ??= buyer.Contracts.FirstOrDefault(c => c.Carrier == k && c.Supplier == offer.Seller.Id);
                    if (Deliver(buyer, offer, volume, contract) > 0) matched.Add((offer.Seller.Id, buyer.Id));
                }
                Profile(b, x, paired, dealAB);
                Profile(a, y, paired, dealBA);
                // A country with a net import can still export in some hours.
                // Cap the historic profile by current production and available grid.
                if (e.Volume > reverse) Profile(b, x, Math.Min(e.Volume - reverse, Math.Max(0, a.GridOutput - a.Exports[4])), dealAB);
                else Profile(a, y, Math.Min(reverse - e.Volume, Math.Max(0, b.GridOutput - b.Exports[4])), dealBA);
                if (retention == 1 && e.A != "CHE" && e.B != "CHE")
                {
                    observed.Add((a.Id, b.Id));
                    observed.Add((b.Id, a.Id));
                }
            }
        }

        var orders = books.Values.OrderBy(b => k == 4 && (SouthernAfrica.Sacu(b.Id) || b.Id == "ZWE") &&
            b.Contracts.Any(c => c.Carrier == 4 && c.Minimum > 0) ? -1 :
            k == 4 && b.Origin.Generation.Sum() < .4 * b.Origin.Demand ? 0 : 1)
            .ThenBy(b => RandomEventCalendar.Sample(_scenario.EventSeed, month, "power-trade", b.Id)).ToArray();
        // Port ownership is fixed throughout this clearing. Keep the same two
        // first destinations for every seller, including the second land leg.
        var ports = new Dictionary<string, string[]>(StringComparer.Ordinal);
        string[] Hubs(string id)
        {
            if (!ports.TryGetValue(id, out var hubs))
                ports[id] = hubs = _borders[id].Where(shipping!.HasPort).Order(StringComparer.Ordinal).Take(2).ToArray();
            return hubs;
        }
        IEnumerable<Route> Routes(Book b, Book? contracted = null)
        {
            if (k is 0 or 1 or 4)
                foreach (var route in _paths[(k, b.Id)])
                    if (contracted == null ? sellers.ContainsKey(route.Supplier) : route.Supplier == contracted.Id) yield return route;
            if (b.DirectRoutes != null)
                foreach (var (carrier, direct) in b.DirectRoutes)
                    if (carrier == k && (contracted == null ? sellers.ContainsKey(direct.Supplier) : direct.Supplier == contracted.Id))
                        yield return direct;
            if (k == 4) yield break;
            foreach (var s in sellers.Values)
            {
                if (contracted != null && contracted != s) continue;
                if (s == b || Available(s) <= 1e-9) continue;
                if (k != 1 && _borders[b.Id].Contains(s.Id))
                    yield return new(s.Id, [], [], "rail");
                // The Doba project commissions its export pipeline together with the field.
                // Keep Chad as the seller, pay Cameroon for transit and use its actual port.
                if (k == 0 && s.Id == "TCD" && b.Id != "CMR" && books.ContainsKey("CMR") &&
                    world.Countries[s.Index].Progress?.Industry is { Sector: "Oil", OperatingShare: > 0 } &&
                    shipping != null && shipping.HasPort("CMR") && shipping.HasPort(b.Id))
                    yield return new(s.Id, ["CMR"], [], "freight", OriginPort: "CMR");
                if (shipping == null || !shipping.HasPort(s.Id)) continue;
                if (!shipping.HasPort(b.Id))
                {
                    if (k == 0)
                    {
                        foreach (var inland in _paths[(0, b.Id)].Where(r => r.Legs.Length <= 2 &&
                            r.Supplier != s.Id && shipping.HasPort(r.Supplier)))
                            yield return new(s.Id, [inland.Supplier, .. inland.Via], inland.Legs, "freight", inland.Supplier);
                    }
                    if (k is 2 or 3 || k == 0 && _paths[(0, b.Id)].Length == 0)
                    {
                        var hubs = Hubs(b.Id);
                        foreach (var hub in hubs)
                            if (hub != s.Id) yield return new(s.Id, [hub], [], "freight", hub);
                        // Double-landlocked buyers need a second land leg after unloading.
                        if (hubs.Length == 0)
                            foreach (var via in _borders[b.Id].Order(StringComparer.Ordinal))
                                foreach (var hub in Hubs(via))
                                    if (hub != s.Id) yield return new(s.Id, [hub, via], [], "freight", hub);
                    }
                    continue;
                }
                if (k == 1 && (b.Receive <= b.AtSea || s.Liquefy <= s.Sent)) continue;
                yield return new(s.Id, [], [], k == 1 ? "LNG" : "freight");
            }
        }
        // The Southern African pool serves firm exports before spot sales,
        // including off-peak deliveries in a month with a small local shortfall.
        // Preserve at least 95% of domestic load and book each delivery once.
        if (k == 4 && books.TryGetValue("ZAF", out var hub))
        {
            foreach (var b in orders)
            {
                var deal = b.Contracts.FirstOrDefault(c => c.Carrier == 4 && c.Supplier == hub.Id && c.Minimum > 0);
                if (deal == null) continue;
                var free = Math.Max(0, hub.GridOutput - hub.Exports[4] - .95 * hub.GridDemand);
                var quantity = Math.Min(free, Math.Min(Need(b), deal.Minimum));
                if (quantity <= 1e-9) continue;
                var route = Routes(b, hub).FirstOrDefault(r => r.Mode == "grid" && r.Legs.Length == 1);
                if (route != null && Quote(b, hub, route, deal) is { } offer && Deliver(b, offer, quantity, deal) > 0)
                    matched.Add((hub.Id, b.Id));
            }
        }
        // Contracts survive outages. Honour the minimum only when it can be
        // transported and stored. No charge is booked for unavailable goods.
        foreach (var b in orders)
        {
            IEnumerable<EnergyContract> contracts = b.Contracts;
            if (k == 4) contracts = contracts.OrderByDescending(c => c.Minimum);
            foreach (var deal in contracts)
            {
                if (k == 4 && deal.Minimum == 0 && EconomicHistory.Northern(b.Id)) continue;
                if (deal.Carrier != k || matched.Contains((deal.Supplier, b.Id))) continue;
                if (!sellers.TryGetValue(deal.Supplier, out var s) || Available(s) <= 1e-9) continue;
                var request = Need(b);
                if (k != 4)
                    request = Math.Max(Math.Min(request, deal.Minimum / .65), Math.Min(deal.Minimum, request + b.Need[k] * .35));
                else if (deal.Minimum > 0)
                {
                    var factor = EconomicHistory.Development(s.Id)?.Monsoon == true ? Flow(month.Month) : 1;
                    request = Math.Min(request, deal.Minimum * factor);
                }
                if (request <= 1e-9) continue;
                var route = Routes(b, s).FirstOrDefault(r => r.Mode == deal.Mode &&
                    r.Legs.All(i => network[i] is { Remaining: > 1e-9 }));
                if (route != null && Quote(b, s, route, deal) is { } offer)
                    Deliver(b, offer, Math.Min(Available(s), request), deal);
            }
        }
        // Treat emergency fuel and existing contracts first. A promise gives
        // access to remaining routes but does not displace current consumption
        // to fill reserves. Count prior purchases and outstanding arrears once.
        void HonourMinimums(bool reserves)
        {
            void Request(Book b, string supplier, double minimum)
            {
                if (observed.Contains((supplier, b.Id)) || !sellers.TryGetValue(supplier, out var s)) return;
                var delivered = b.Purchases.Where(p => p.Carrier == k && p.Supplier == s.Id).Sum(p => p.Volume);
                var remaining = Math.Min(minimum - delivered, Math.Min(Need(b) - (reserves ? 0 : b.Target[k]), Available(s)));
                if (remaining <= 1e-9) return;
                Offer? best = null;
                foreach (var route in Routes(b, s))
                    if (route.Supplier == s.Id && Quote(b, s, route) is { } bid && Limit(b, bid) > 1e-9 &&
                        (best == null || bid.Score < best.Value.Score)) best = bid;
                if (best.HasValue) Deliver(b, best.Value, remaining);
            }
            foreach (var b in orders)
            {
                foreach (var file in world.Countries[b.Index].Society?.Office?.Agenda ?? [])
                    if (file is { Topic: DiplomaticFlows.Energy, Stage: "In force", Terms: { } terms } && terms.Carrier == k)
                        Request(b, file.Partner, AgreementPerformance.Requested(terms, file.Offer));
                if (world.PlayerStates?.Find(b.Id) is not { Obligations.IsDefaultOrEmpty: false } buyer) continue;
                foreach (var contract in buyer.Obligations)
                    if (contract.From == b.Id && contract.Terms is { Minimum: > 0 } offer &&
                        contract.Kind == (k switch { 0 => "oil", 1 => "gas", 4 => "electricity", _ => "" }))
                        Request(b, contract.To, contract.Volume * offer.Minimum / 100);
            }
        }
        // Let every importer cover current consumption before discretionary
        // stock rebuilding. Reconsider diversification if only one source remains.
        var options = new List<(Offer Bid, int Order)>();
        for (var pass = k == 3 ? -1 : 0; pass < (k == 4 ? 1 : 2); pass++)
        {
            if (pass >= 0) HonourMinimums(pass > 0);
            foreach (var b in orders)
            {
                if (pass < 0 && IslandEconomy.For(b.Id) == null) continue;
                var deficit = pass < 0 ? IslandDeficit(b.Old?.History) : 0;
                double Order() => pass < 0
                    ? EssentialFuel(deficit, b.Plants[2].Output, b.Need[3], b.Balance(3))
                    : Need(b) - (pass == 0 ? b.Target[k] : 0);
                if (Order() > 1e-9)
                {
                    options.Clear();
                    var multipleSellers = false;
                    foreach (var route in Routes(b))
                    {
                        if (observed.Contains((route.Supplier, b.Id))) continue;
                        var seller = sellers[route.Supplier];
                        if (Available(seller) <= 1e-9 || Quote(b, seller, route) is not { } bid) continue;
                        if (options.Count > 0 && seller != options[0].Bid.Seller) multipleSellers = true;
                        options.Add((bid, options.Count));
                    }
                    // Equal prices from the same supplier retain route discovery order.
                    options.Sort(static (a, b) =>
                    {
                        var price = a.Bid.Score.CompareTo(b.Bid.Score);
                        if (price != 0) return price;
                        var supplier = string.CompareOrdinal(a.Bid.Seller.Id, b.Bid.Seller.Id);
                        return supplier != 0 ? supplier : a.Order.CompareTo(b.Order);
                    });
                    var diversify = pass == 0 && k != 4 && (b.Old?.Concentration ?? 0) > .53 && multipleSellers;
                    foreach (var (offer, _) in options)
                    {
                        if (Order() <= 1e-9) break;
                        var limit = diversify ? Math.Max(0, .6 * b.Need[k] -
                            b.Purchases.Where(p => p.Supplier == offer.Seller.Id && p.Carrier == k).Sum(p => p.Volume)) : Need(b);
                        Deliver(b, offer, Math.Min(limit, Math.Min(Order(), Available(offer.Seller))));
                    }
                }
                if (pass <= 0 && k != 4) continue;
                var volume = b.Purchases.Where(f => f.Carrier == k).Sum(f => f.Volume);
                if (volume > 0) b.Prices[k] = b.Purchases.Where(f => f.Carrier == k)
                    .Sum(f => (f.InvoiceUsd + (f.InvoiceUsd - f.TransitUsd) *
                        (customs?.Primary(b.Index, books[f.Supplier].Index, true) ?? 0)) / UnitPrice[k]) / volume;
            }
        }
        if (delayed == null) return;
        var queue = new FuelQueue();
        foreach (var (b, bid, missing) in delayed)
        {
            var s = bid.Seller;
            var held = queue.Claim(b.Id, s.Id, missing, Need(b), Available(s));
            if (held > 0) shipping!.HoldFuel(bid.Route.OriginPort ?? s.Id, bid.Route.Gateway ?? b.Id,
                CargoType(k), held * UnitPrice[k] * bid.Price, s.Id, b.Id);
        }
    }
}
