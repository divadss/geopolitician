using System.Collections.Immutable;
using WorldSim.Core;
using static WorldSim.Simulation.MerchandiseData;

namespace WorldSim.Simulation;

// Boundary conditions for repeatable CLI experiments. Production engines have no overrides.
internal sealed record TradeStress(string? Isolated = null, string? CutTransit = null,
    string? TariffFrom = null, string? TariffTo = null, string? FxCrisis = null,
    string? Buyer = null, string? Supplier = null, IReadOnlyDictionary<string, double>? Passages = null,
    bool ReverseOffers = false);

public sealed partial class WorldEngine
{
    internal TradeStress? TradeTrial { get; set; }
    private double TrialDuty(string from, string to) =>
        TradeTrial is { } t && t.TariffFrom == from && t.TariffTo == to ? .35 : 0;

    private sealed class Lane
    {
        internal readonly double Km, Share;
        internal double Language;
        internal readonly double[]? Mix;
        internal readonly SeaPassages.Basin Origin, Destination;
        internal Lane(string from, string to, RegionDefinition a, RegionDefinition b)
        {
            const double r = Math.PI / 180;
            Km = 6371 * Math.Acos(Math.Clamp(Math.Sin(a.Latitude * r) * Math.Sin(b.Latitude * r)
                + Math.Cos(a.Latitude * r) * Math.Cos(b.Latitude * r) * Math.Cos((a.Longitude - b.Longitude) * r), -1, 1));
            Origin = SeaPassages.Area(a.Longitude, a.Latitude);
            Destination = SeaPassages.Area(b.Longitude, b.Latitude);
            if (Route(from, to) is not { } row) return;
            var size = row.Take(Goods).Sum();
            Share = size / Math.Max(1, Profile(to).Size);
            if (size > 0) Mix = [.. row.Take(Goods).Select(x => x / size)];
        }
    }

    // A failed shipment can return in every round. Use the peak refusal
    // for this product and only what no other route filled. All values are
    // invoice amounts in millions of USD, independent of physical inventory.
    internal struct FreightShortfall
    {
        private double denied, peak;

        internal void Deny(double value)
        {
            denied += value;
            peak = Math.Max(peak, denied);
        }

        internal void NextRound() => denied = 0;

        internal readonly double Outstanding(double ordered, double bought) =>
            Math.Min(peak, Math.Max(0, ordered - bought));
    }

    // Until the first settlement under the new borders the published accounts
    // still describe the original territory. A second split must draw only from
    // the retained balances, even when both regions leave on the same day.
    internal static (ImmutableArray<MerchandiseStock> Retained, ImmutableArray<MerchandiseStock> Released)
        PartitionMerchandise(CountryState parent, double populationShare, double outputShare)
    {
        var allocated = parent.InheritedMerchandise;
        var last = parent.EconomyReport?.Merchandise;
        if (allocated.IsDefaultOrEmpty && last == null) return default;
        var home = ImmutableArray.CreateBuilder<MerchandiseStock>(Count);
        var away = ImmutableArray.CreateBuilder<MerchandiseStock>(Count);
        for (var k = 0; k < Count; k++)
        {
            var stock = allocated.IsDefaultOrEmpty ? MerchandiseStock.From(last!.Products[k]) : allocated[k];
            // Household goods follow consumers. Intermediate and capital goods
            // follow production in the absence of individual depot locations.
            var share = Math.Clamp(Use(k) == 2 ? populationShare : outputShare, 0, 1);
            var part = new MerchandiseStock(stock.Stock * share, stock.ForeignStock * share,
                stock.Origin, stock.Transit * share);
            away.Add(part);
            var remaining = stock.Stock - part.Stock;
            home.Add(new(remaining, Math.Min(remaining, stock.ForeignStock - part.ForeignStock),
                stock.Origin, stock.Transit - part.Transit));
        }
        return (home.MoveToImmutable(), away.MoveToImmutable());
    }

    private sealed class ProductBook
    {
        internal double Need, Offer, Local, Target, Quality, Capacity, Wanted, Opening, Foreign, Price;
        internal TradeSum Purchases, Sales;
        internal double Bought => Purchases.Total;
        internal double Sold => Sales.Total;
        internal double Shipped, Received, Exported, Freight, Duty, Reexport, Largest, Squares;
        internal double InTransit;
        internal string? Supplier, Origin, PriorOrigin;
        internal double OriginVolume, Substitution, Subsidy;
        internal Reservation Bids, Asks;
        internal FreightShortfall FreightClaims;
        internal void NextRound()
        {
            Bids = Asks = default;
            FreightClaims.NextRound();
        }
        internal double Unshipped => FreightClaims.Outstanding(Need, Bought);
    }

    private sealed class MarketBook(CountryState country)
    {
        internal readonly CountryState Country = country;
        internal readonly ProductBook[] Items = [.. Products.Select(_ => new ProductBook())];
        internal readonly MerchandiseAccount? Old = country.EconomyReport?.Merchandise;
        internal readonly Dictionary<string, TradeInvoice> Last =
            country.EconomyReport?.Merchandise?.Invoices.ToDictionary(v => v.Seller) ?? [];
        internal readonly List<TradeInvoice> Invoices = [];
        internal readonly double[] Purchases = new double[4];
        internal CommerceDirective? Policy;
        internal int Focus = -1;
        internal string? Gateway;
        internal double Past, Wealth, Skills, Digital, FxRisk, Congestion, Gate = 1, Hub, Civil, ShipSpace, Border;
        internal double Turnover, SalesSquares, TransitFees, DomesticInputs, LandedInputs, NewInputs, CreditLoss, Support, Refused;
        internal double TotalDemand, Quoted, GoodsShare, Capacity, SupportBudget;
        internal long[] Residents = [];
        internal long Population;
        internal Reservation Cost, Cargo, Sea;
        internal TradeSum Payments, Proceeds;
        internal ProductMarket? Prior(int k) => Old?.Products[k];
    }

    public static CommerceDirective? ActiveCommerce(CountryState c, WorldState world) =>
        c.CommercePolicy is { } p && p.Term == c.GovernmentTerm &&
        world.PlayerStates?.Find(c.Id) is { InOffice: true, HasExecutive: true } holder &&
        holder.Office?.Leader.Mandate == p.Mandate ? p : null;

    private (WorldState World, StateReceipt Receipt) CommerceInstruction(WorldState world, PlayerState player,
        CountryState c, CabinetPlan plan, PlayerOrder order)
    {
        var cmd = order.Cabinet!;
        var office = player.Office!;
        if (_scenario.Id != "world-2000" || c.Institutions is not { HasState: true, UsesMoney: true } ||
            office.Leader.Capital < 1 || cmd.Key == null || !Products.Contains(cmd.Key) ||
            cmd.Mode is not ("open" or "balanced" or "protect" or "secure") ||
            cmd.Area is not ("normal" or "control" or "industry" or "subsidy" or "emergency" or "quota" or "export") ||
            cmd.Priority is < 1 or > 10 || cmd.Days is < 0 or > 365 || cmd.Amount is < 0 or > 100 ||
            cmd.Threshold is < 5 or > 100 || cmd.Partner != null && (cmd.Partner == c.Id || !_countryIndex.ContainsKey(cmd.Partner)) ||
            cmd.Area == "control" && cmd.Key is not ("Chips" or "Electronics" or "Instruments" or "Licences") ||
            Array.IndexOf(Products, cmd.Key) >= Goods && (cmd.Days > 0 || cmd.Area == "emergency"))
            throw BadInstruction();
        var next = new CommerceDirective(cmd.Mode, cmd.Key, cmd.Priority, cmd.Days, cmd.Threshold, cmd.Partner,
            cmd.Area, cmd.Amount, order.Mandate, c.GovernmentTerm);
        if (next == c.CommercePolicy) throw BadInstruction();
        world = world with
        {
            Countries = world.Countries.SetItem(_countryIndex[c.Id], c with { CommercePolicy = next }),
            Events = [],
            Revision = world.Revision + 1
        };
        office = office with { Leader = office.Leader with { Capital = office.Leader.Capital - 1 } };
        plan = Logged(plan, new(world.Date, cmd.Mode == "open" ? "openMarkets" : cmd.Mode, "commerce", "completed", Subject: cmd.Key));
        return (StorePlan(world, player with { Office = office }, plan),
            new(order.Id, player.Id, order.Action, world.Date, "completed", cmd.Key, order.Mandate));
    }

    private MarketBook[] BuildMarkets(WorldState world, double[] demand, double[] supply, double[] output,
        double[] machinery, double[] parts, double[] replacements, double[] serviceShares, double[] quotedShare, int[][]? moved,
        IReadOnlyDictionary<string, long> presence)
    {
        var books = world.Countries.Select(c => new MarketBook(c)).ToArray();
        var sea = world.CivilTransport?.Maritime;
        var ports = sea?.Ports.GroupBy(p => p.CountryId).ToDictionary(g => g.Key,
            g => g.Sum(p => p.WaitDays * p.Capacity) / Math.Max(.001, g.Sum(p => p.Capacity)));
        var date = world.Date.AddMonths(-1);
        var years = (date.DayNumber - _scenario.Start.DayNumber) / 365.25;
        var digital = Math.Clamp(.20 + years * .031, .18, 1);
        var memory = .28 + .72 * Math.Exp(-years / 18);
        var season = Math.Cos(2 * Math.PI * date.Month / 12);
        var hostile = WarCoalition.HostilePairs(world.Security);
        var globalNeed = new double[Count];
        var globalSupply = new double[Count];
        foreach (var (i, b) in books.Index())
        {
            var c = b.Country;
            var r = c.EconomyReport;
            var data = Profile(c.Id);
            var ids = moved?[i] ?? _countryRegions[i].RegionIndexes;
            b.Past = b.Last.Values.Sum(x => x.Amount);
            b.Refused = b.Last.Values.Where(x => TradeTrial?.Isolated == c.Id || TradeTrial?.Isolated == x.Seller ||
                hostile.Contains(BilateralDiplomacy.Key(c.Id, x.Seller))).Sum(x => x.Amount);
            b.Policy = ActiveCommerce(c, world);
            b.Focus = Array.IndexOf(Products, b.Policy?.Product);
            b.SupportBudget = Math.Max(0, c.Budget?.Cash ?? 0) / world.Currencies[_countryCurrencies[i]].UnitsPerDollar;
            b.Skills = Math.Clamp(r?.Labour.SkilledShare ?? ids.Select(j => world.Regions[j].EducationCoverage).DefaultIfEmpty().Average(), 0, 1);
            var tech = ids.Select(j => world.Regions[j].Technology).DefaultIfEmpty().Average();
            var navigation = 0d;
            b.Residents = new long[ids.Length];
            foreach (var (position, j) in ids.Index())
            {
                var place = _regions[j];
                var residents = Math.Max(0, place.Population + presence.GetValueOrDefault(place.Id));
                b.Residents[position] = residents;
                b.Population += residents;
                if (world.Regions[j].Transport?.Activity?.Waterway is { CapacityTonnes: > 0 } port)
                    navigation = Math.Max(navigation, port.ChannelAvailability);
            }
            b.Wealth = Math.Clamp(output[i] * 1000 / Math.Max(1, b.Population), .015, 2);
            b.Digital = digital * Math.Clamp(.2 + .42 * tech + .5 * b.Skills - .2 * (c.Access?.Isolation ?? 0), .1, 1);
            b.FxRisk = Math.Clamp((r?.Links?.Fx.Shortage ?? 0) + .4 * (r?.Funding?.Stress ?? 0) +
                Math.Abs(r?.Links?.Fx.RealChange ?? 0), 0, 1);
            if (TradeTrial?.FxCrisis == c.Id) { b.FxRisk = 1; demand[i] *= .35; }
            b.Hub = b.Old?.Hub ?? 1;
            b.Congestion = Math.Clamp((ports?.GetValueOrDefault(c.Id) ?? 0) / 20 + .36 * (b.Old?.Congestion ?? 0), 0, .85);
            b.Civil = Math.Clamp(1 - (r?.Links?.Defence.ShippingPremium ?? 0) - .55 * (r?.Links?.Defence.Conversion ?? 0)
                - .25 * b.Congestion - .55 * ids.Select(j => world.Regions[j].District?.Damage ?? 0).DefaultIfEmpty().Average(), .08, 1);
            if (_inland?.Gateway(world, c.Id) is { } gate)
            {
                b.Gateway = _inland.GatewayOwner(c.Id, gate.Port);
                b.Gate = gate.Availability;
            }
            if (TradeTrial?.CutTransit == c.Id) b.Gate = 0;
            // Tariff and freight buffers cannot expand port or border capacity.
            var throughput = supply[i] + demand[i] * quotedShare[i];
            b.ShipSpace = throughput * b.Civil * b.Hub * .88;
            b.Border = throughput * b.Civil * (1 + .16 * navigation);
            var fx = r?.External.Rates;
            if (fx != null) demand[i] *= Math.Clamp(Math.Pow(fx.Statistical / fx.Commercial, .35), .65, 1);
            supply[i] *= 1 - .3 * Math.Min(1, (b.Old?.CreditLoss ?? 0) / Math.Max(.001, supply[i]));
            b.TotalDemand = demand[i];
            b.DomesticInputs = output[i] * .011;
            b.Capacity = supply[i];
            var total = Math.Max(.001, machinery[i] + (parts[i] - replacements[i]) / .32 + replacements[i]);
            var extra = machinery[i] / total;
            var substitute = replacements[i] / total;
            var ordinary = Math.Max(0, 1 - extra - substitute);
            var service = serviceShares[i];
            var need = new double[4];
            var offer = new double[4];
            for (var k = 0; k < Count; k++)
            {
                var old = b.Prior(k);
                var item = b.Items[k];
                var focus = k == b.Focus;
                var skill = k is 1 or 9 or 10 or 13 or 15 or 19;
                item.Quality = Math.Clamp(.64 + .14 * tech + (skill ? .32 : .15) * b.Skills + .08 * b.Wealth, .5, 1.5);
                var elasticity = (k == 1 ? .13 : Use(k) == 2 ? .82 : .48) / (1 + b.Wealth * .4);
                var price = Math.Pow(Math.Clamp(old?.Price ?? 1, .6, 2.4), -elasticity);
                var stock = c.InheritedMerchandise.IsDefaultOrEmpty
                    ? MerchandiseStock.From(old) : c.InheritedMerchandise[k];
                item.Opening = stock.Stock;
                item.Foreign = stock.ForeignStock;
                item.PriorOrigin = stock.Origin;
                item.InTransit = stock.Transit;
                item.Target = k >= Goods ? 0 : focus ? b.Policy!.Days : k is 1 or 10 ? 60 : 27;
                var shortage = old == null ? 0 : old.Unmet / Math.Max(.001, old.Demand);
                var surplus = old == null || k >= Goods ? 0 : Math.Clamp((old.Days - item.Target) / 90, 0, 1);
                var aided = focus && b.SupportBudget >= output[i] * .00035 && b.Policy!.Instrument is "industry" or "subsidy";
                if (aided && b.Policy!.Instrument == "industry") b.Support += output[i] * .00035;
                item.Capacity = Math.Clamp((old?.Capacity ?? 1) * .97 + .03 + .055 * shortage - .026 * surplus +
                    (aided ? .016 : 0) + (b.Policy?.Mode == "secure" ? .004 : 0), .62, 1.8);
                var seasonality = 1 + season * (Use(k) == 2 ? .08 : k is 5 or 8 ? -.04 : .01);
                var services = k switch
                {
                    15 => .4 + b.Digital * 2,
                    16 => .6 + b.Wealth * .4,
                    17 => 1.6 * b.Hub,
                    18 => .56 + b.Congestion,
                    19 => .2 + b.Digital * b.Skills * 2,
                    _ => 1
                };
                var importPreference = 1 + 6 * memory * data.Imports.ElementAtOrDefault(k);
                var exportPreference = 1 + 9 * memory * data.Exports.ElementAtOrDefault(k);
                if (k >= Goods) importPreference = exportPreference = services;
                if (focus) importPreference *= (.65 + .16 * b.Policy!.Priority) *
                    (1 + Math.Clamp((item.Target - (old?.Days ?? item.Target)) / 120, -.2, .5));
                if (TradeTrial?.Buyer == c.Id && k is 7 or 11) importPreference *= 2.4;
                if (TradeTrial?.Supplier == c.Id && k is 7 or 11) exportPreference *= 2;
                var priority = k is 1 or 7 or 10 ? .75 : Use(k) == 2 ? -.65 : 0;
                item.Need = price * importPreference * seasonality * (1 + priority * b.FxRisk) *
                    (1 + .35 * shortage - .32 * surplus) / Math.Sqrt(item.Capacity);
                item.Offer = exportPreference * Math.Sqrt(item.Capacity) * (1 + .18 * (old?.Price - 1 ?? 0)) * item.Quality;
                need[Use(k)] += item.Need;
                offer[Use(k)] += item.Offer;
            }
            var purchases = demand[i] * quotedShare[i];
            double[] group = [.26 * ordinary + extra, .32 * ordinary + substitute, .24 * ordinary, ServiceShare * ordinary];
            var goods = (1 - service) / (1 - ServiceShare);
            double[] supplyMix = [.26 * goods, .32 * goods, .24 * goods, service];
            for (int k = 0; k < Count; k++)
            {
                var p = b.Items[k];
                var g = Use(k);
                p.Need *= purchases * group[g] / need[g];
                p.Offer *= supply[i] * supplyMix[g] / offer[g];
                var target = p.Need * p.Target / 30;
                if (date == _scenario.Start && b.Prior(k) == null && c.InheritedMerchandise.IsDefaultOrEmpty)
                    p.Opening = target * .72;
                var local = g == 1 ? b.DomesticInputs : output[i] * .009;
                var replenishment = Math.Clamp(target - p.Opening - p.InTransit, 0, .35 * p.Need);
                p.Local = (local * p.Capacity + .55 * replenishment) * b.Civil;
                p.Wanted = local + p.Need;
                if (k == b.Focus && b.Policy is { } rule)
                {
                    if (rule.Instrument == "quota") p.Need *= rule.Percent * .01;
                    if (rule.Instrument == "export") p.Offer *= rule.Percent * .01;
                    if (rule.Instrument == "emergency" && p.Opening < .45 * target) p.Offer = 0;
                }
                b.Quoted += p.Need;
                if (k < Goods) b.GoodsShare += p.Need;
                globalNeed[k] += p.Need;
                globalSupply[k] += p.Offer;
            }
            if (b.Quoted > 0) b.GoodsShare /= b.Quoted;
        }
        var balance = globalSupply.Sum() / Math.Max(.001, globalNeed.Sum());
        for (var k = 0; k < Count; k++)
        {
            var prior = books.FirstOrDefault(b => b.Old != null)?.Prior(k)?.WorldPrice ?? 1;
            var pressure = Math.Clamp(globalNeed[k] * balance / Math.Max(.001, globalSupply[k]), .45, 2.5);
            var price = .83 * prior + .17 * Math.Sqrt(pressure);
            foreach (var b in books) b.Items[k].Price = price;
        }
        return books;
    }
}
