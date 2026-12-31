using System.Collections.Immutable;
using WorldSim.Core;
using static WorldSim.Simulation.MerchandiseData;

namespace WorldSim.Simulation;

public sealed partial class WorldEngine
{
    private sealed class Quote(int buyer, int seller, double limit, Lane lane)
    {
        internal readonly int Buyer = buyer, Seller = seller;
        internal readonly Lane Lane = lane;
        internal readonly double[] Values = new double[Count];
        internal double Limit = limit, Amount, Freight, Duty, FreightRate, ExtraDuty, PaymentRisk, Forward;
        internal double Industrial, Services, Retaliation, Price = 1, Control, Room;
        internal int Days;
        internal string? Via, Origin;
        internal string Mode = "land";
        internal IndustrialDuties Rates;
        internal TradeInvoice? Prior;
        internal DateOnly Until;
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
            var shortlisted = false;
            for (int i = 0; i < n; i++)
            {
                var k = i * n + j;
                if (weights[k] > 0 && weights[k] >= cutoff[i]) shortlisted = true;
                else if (weights[k] < bid && (j + i + month) % 53 != 0)
                    weights[k] = 0;
                kept += weights[k];
            }
            // Capacity is a ceiling, not a purchase order. Leave buyers' funded
            // bids intact. Reoffer stranded supply only if nobody shortlisted
            // it and the retained bids together cover less than a single equal
            // share of the offer. MatchOrders still caps every buyer and seller.
            if (shortlisted || kept <= 0 || kept * n >= supply[j]) continue;
            var scale = supply[j] / kept;
            for (int i = 0; i < n; i++) weights[i * n + j] *= scale;
        }
    }

    private void ClearMarkets(WorldState world, int[][]? moved, CustomsMonth? customs, CrossBorder[] accounts,
        Action<int, int, double> record, MarketBook[] books, double[] weights, double[] demand, double[] supply,
        TradeGeography geography, IReadOnlySet<string> wars, double[] requested, double fill, double[] sellers, double[] buyers)
    {
        int n = books.Length;
        var date = world.Date.AddMonths(-1);
        Shortlist(weights, demand, supply, 12 * (date.Year - _scenario.Start.Year) + date.Month);
        MatchOrders(weights, demand, supply, requested, fill);
        var sea = world.CivilTransport?.Maritime;
        var passages = sea?.Passages.ToDictionary(p => p.Id);
        var land = _inland == null ? null : new LandPassages.Month(_inland.Land, world, null, wars);
        var routes = new List<Quote>(n * 28);
        for (int i = 0; i < n; i++)
        {
            var b = books[i];
            var buyer = b.Country;
            for (int j = 0; j < n; j++)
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
                q.PaymentRisk = _countryCurrencies[i] == _countryCurrencies[j] ? 0 : .16 * b.FxRisk + .08 * a.FxRisk;
                var defaultRisk = (q.Prior?.Arrears ?? 0) / Math.Max(.001, q.Prior?.Amount ?? 0);
                q.Industrial = TradeAccess.Fraction(seller.Id, buyer.Id, date, TradeSector.Industry);
                q.Services = TradeAccess.Fraction(seller.Id, buyer.Id, date, TradeSector.Services);
                var adjacent = _inland?.Land.Adjacent(i, j) == true;
                var inland = _inland?.Overseas(seller.Id, buyer.Id) == true;
                var overland = !adjacent && q.Lane.Km < 3200 ? land?.Book(j, i, value) : null;
                if (overland is { } trip && trip.ValueUsd > .4 * value)
                {
                    q.Mode = "rail";
                    q.Via = trip.Via;
                    q.Room = trip.ValueUsd;
                    q.Days = (int)Math.Ceiling(trip.Journey!.Days);
                }
                else if (adjacent)
                {
                    q.Mode = a.River && b.River ? "river" : "land";
                    q.Days = 1 + (int)(q.Lane.Km / 540);
                    q.Room = value * 2;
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
                if (TradeTrial?.CutTransit == buyer.Id || TradeTrial?.CutTransit == seller.Id) q.Room = 0;
                if (q.Via != null && _countryIndex.TryGetValue(q.Via, out var via) &&
                    (wars.Contains(geography.Keys[i, via]) || wars.Contains(geography.Keys[j, via]))) q.Room = 0;
                if (inland) q.Industrial *= buyer.Development?.Rural?.TransitAvailability ?? 1;
                if (_scenario.Successions.Length > 0 && _inland?.CrossesNewBorder(buyer.Id, seller.Id) == true)
                    q.Industrial *= InlandTrade.Factor(buyer, seller);
                var empty = Math.Clamp(1 - (reverse?.Amount ?? 0) / value, 0, 1);
                q.Days += (int)(10 * (a.Congestion + b.Congestion)) + (q.Prior == null && b.Old != null ? 4 : 0);
                q.FreightRate = Math.Clamp(BaseFreight(q.Days) * (1 + .35 * empty + b.Congestion + a.Congestion) /
                    (a.Civil * b.Civil) * (q.Mode == "river" ? .79 : 1), .004, .35);
                q.Limit *= Math.Clamp(1 - .42 * defaultRisk - .45 * q.PaymentRisk, .3, 1);
                routes.Add(q);
            }
        }

        // Provisional contracts clear first. Spare orders then compete on the spot market.
        // Every additional dispatch consumes remaining buyer funds and seller capacity.
        var budget = (double[])demand.Clone();
        var remaining = (double[])supply.Clone();
        for (var pass = 0; pass < 3; pass++)
        {
            foreach (var q in routes)
            {
                var i = q.Buyer;
                var j = q.Seller;
                if (budget[i] <= 0 || remaining[j] <= 0) continue;
                var b = books[i];
                var a = books[j];
                var limit = Math.Min(budget[i], remaining[j]);
                if (b.Policy is { } rule) limit = Math.Min(limit, demand[i] * rule.SupplierLimit / 100 - q.Amount);
                var amount = Math.Min(limit, (pass == 0 ? 1 : pass == 1 ? .75 : 1.8) * q.Limit);
                if (amount <= 0) continue;
                // A repeat quote already contains fees from earlier passes.
                // Only this dispatch consumes new money and export capacity.
                var charges = q.Duty + q.Freight;
                var invoiced = FillQuote(q, b, a, amount, pass, world, customs);
                budget[i] -= invoiced + (q.Duty + q.Freight - charges);
                remaining[j] -= invoiced;
            }
        }
        foreach (var q in routes)
        {
            if (q.Amount <= 0) continue;
            var i = q.Buyer;
            var j = q.Seller;
            for (int k = 0; k < Count; k++)
            {
                var product = books[i].Items[k];
                var amount = q.Values[k];
                product.Squares += amount * amount;
                if (amount <= product.Largest) continue;
                product.Largest = amount;
                product.Supplier = books[j].Country.Id;
            }
            record(j, i, q.Amount);
            buyers[i] += q.Amount;
            sellers[j] += q.Amount;
            books[j].SalesSquares += q.Amount * q.Amount;
            if (q.Via != null && _countryIndex.TryGetValue(q.Via, out var hub) && hub != j && hub != i)
            {
                var fee = .26 * q.Freight;
                books[hub].TransitFees += fee;
                accounts[hub].TransitRevenue += fee;
                accounts[hub].TransitCargo += q.Amount;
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
            SettleInvoice(world, books, q, reverse);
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

    private double FillQuote(Quote q, MarketBook b, MarketBook a, double ceiling, int pass,
        WorldState world, CustomsMonth? customs)
    {
        Span<double> shares = stackalloc double[Count];
        var sum = 0d;
        var forward = q.Amount >= q.Forward ? 0 : Math.Min(1, (q.Forward - q.Amount) / ceiling);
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
            if (need <= 0 || offer <= 0) continue;
            if (k == a.Focus && a.Policy?.Instrument == "control" &&
                (a.Policy.Partner == null || a.Policy.Partner == buyer)) continue;
            if (k == 10 && a.Country.Exposure?.TechnologyGap > .75) continue;
            var preference = k < Goods ? 1 + 4 * (q.Lane.Mix?[k] ?? 0) * historic :
                k == 15 ? (1 + language + a.Digital) * (1 + .42 * (b.Wealth - a.Wealth)) :
                k == 19 ? 1 + a.Digital * a.Skills : 1;
            var committed = forward * (q.Prior?.Goods[k] ?? 0) / Math.Max(.001, q.Prior?.Amount ?? 0);
            shares[k] = Math.Sqrt(need * offer) * (preference + 8 * committed) * s.Quality;
            sum += shares[k];
        }
        if (sum <= 0) return 0;
        var spent = 0d;
        for (int k = 0; k < Count; k++)
        {
            if (shares[k] <= 0) continue;
            var p = b.Items[k];
            var s = a.Items[k];
            var service = k >= Goods;
            var quality = Math.Max(0, p.Quality - s.Quality);
            var reexport = !service && s.Origin != null && s.Origin != buyer && s.Foreign > 0 &&
                a.Hub >= .96 && s.Foreign > .18 * s.Opening;
            var rates = reexport && customs != null && _countryIndex.TryGetValue(s.Origin!, out var origin)
                ? customs.MerchandiseRates(q.Buyer, origin, b.Country.PublicAccounts?.Law.Taxes.ImportLevy ?? 0) : q.Rates;
            var baseDuty = k switch { 5 or 6 => rates.Metals, 9 or 10 => rates.Electronics, 11 or 12 => rates.Vehicles, _ => rates.Machinery };
            var tariff = service ? 0 : Math.Clamp(baseDuty + q.ExtraDuty +
                (k == a.Focus ? q.Control : 0) + (b.Policy?.Mode == "protect" ? .065 : b.Policy?.Mode == "open" ? -.04 : 0), 0, .85);
            var landed = tariff + (service ? 0 : q.FreightRate);
            var value = Math.Min(p.Need - p.Bought, Math.Min(s.Offer - s.Sold,
                ceiling * shares[k] / sum * switching * (service ? q.Services : q.Industrial) /
                (1 + landed + quality * (pass == 0 ? 1.2 : .2))));
            if (value <= 0) continue;
            if (!service)
            {
                var sea = q.Mode is "mixed" or "sea";
                var room = Math.Min(q.Room, Math.Min(a.Border, b.Border));
                if (sea) room = Math.Min(room, Math.Min(a.ShipSpace, b.ShipSpace));
                if (room < value) b.Lost += value - room;
                value = Math.Min(value, room);
                if (value <= 0) continue;
                q.Room -= value;
                a.Border -= value;
                b.Border -= value;
                if (sea) { a.ShipSpace -= value; b.ShipSpace -= value; }
            }
            var freight = service ? 0 : value * q.FreightRate;
            var subsidy = k == a.Focus && a.Policy?.Instrument == "subsidy"
                ? Math.Clamp((a.SupportBudget - a.Support) / value, 0, .04) : 0;
            var price = Math.Max(.4, ((1 - forward) * s.Price + forward * q.Price) *
                (.84 + .16 * s.Quality - subsidy + .08 * q.PaymentRisk));
            var units = value / price;
            var delayed = service ? 0 : units * Math.Min(.96, q.Days / 31d);
            var forwarded = reexport ? Math.Min(.26 * units, s.Foreign) : 0;
            if (forwarded > 0)
            {
                q.Origin ??= s.Origin;
                s.Foreign -= forwarded;
                s.Reexport += forwarded;
                a.Turnover += forwarded * price;
            }
            var received = units - delayed;
            if (received > p.OriginVolume)
            {
                p.Origin = forwarded > .5 * received ? s.Origin : seller;
                p.OriginVolume = received;
            }
            p.Received += received;
            p.Shipped += units;
            p.Bought += value;
            p.Freight += freight;
            p.Duty += value * tariff;
            p.Substitution += quality * value;
            s.Sold += value;
            s.Exported += units;
            q.Freight += freight;
            q.Duty += value * tariff;
            q.Values[k] += value;
            b.Purchases[Use(k)] += value;
            a.Support += subsidy * value;
            q.Amount += value;
            spent += value;
        }
        return spent;
    }
}
