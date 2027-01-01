using System.Collections.Immutable;
using WorldSim.Core;
using static WorldSim.Simulation.MerchandiseData;

namespace WorldSim.Simulation;

public sealed partial class WorldEngine
{
    // Replacement cost at dispatch. The invoice already includes contracted
    // prices, quality, discounts and credit risk. The local good is the base
    // unit. Weight both sources by quantities, not by the price paid for them.
    internal static double LandedPrice(double local, double shipped, double invoice, double freight, double duty) =>
        shipped > 0 ? (local + invoice + freight + duty) / (local + shipped) : 1;

    // Stock can also fall when a hub forwards foreign supplies or goods
    // spoil. Only a net withdrawal for domestic use can cover a shortfall.
    internal static double FactoryInputs(double used, double landed, double opening, double closing,
        double reexports, double waste, double replacements = 0) =>
        Math.Min(used, landed + Math.Max(0, opening - closing - reexports - waste + replacements));

    private static void SettleInvoice(WorldState world, MarketBook[] books, Quote q, Quote? reverse, int[] settlement)
    {
        var b = books[q.Buyer];
        var a = books[q.Seller];
        var buyer = world.Currencies[settlement[q.Buyer]];
        var seller = world.Currencies[settlement[q.Seller]];
        var currency = q.PaymentRisk > .12 && b.FxRisk < a.FxRisk ? buyer : seller;
        var old = q.Prior;
        var offset = Math.Min(q.Amount, reverse?.Amount ?? 0);
        var unsecured = q.Amount - offset;
        var credit = Math.Clamp(.42 + .24 * (a.Country.EconomyReport?.External.Credibility ?? .5) -
            .42 * b.FxRisk + (q.Forward > 0 ? .12 : 0), 0, .88);
        var deferred = credit * unsecured;
        var insured = deferred * Math.Clamp(.14 + .66 * (b.Country.EconomyReport?.External.Credibility ?? .5) -
            .25 * a.FxRisk, 0, .9);
        var previous = old?.Arrears ?? 0;
        var failed = previous * (.06 + .44 * b.FxRisk);
        var arrears = Math.Max(0, (old?.Deferred ?? 0) - (old?.Insured ?? 0)) * b.FxRisk * .58 +
            (previous - failed) * (.22 + .58 * b.FxRisk);
        a.CreditLoss += failed;
        b.Invoices.Add(new(a.Country.Id, q.Origin ?? a.Country.Id, q.Mode, q.Via, q.Days, currency.Id,
            currency.UnitsPerDollar, q.PaymentRisk, q.Amount, q.Freight, q.Duty, Math.Min(q.Amount, q.Forward),
            q.Until, q.Price, deferred, insured, arrears, failed, offset, q.Retaliation, [.. q.Values])
        { Additional = q.Additional });
    }

    private MerchandiseAccount CloseBook(WorldState world, int[][]? moved, int i, MarketBook b,
        OrderStages stages, double sales, double purchases)
    {
        var products = ImmutableArray.CreateBuilder<ProductMarket>(Count);
        double harm = 0, pressure = 0, need = 0, duties = 0, materials = 0, unshipped = 0;
        var imported = new double[Count];
        var exported = new double[Count];
        var prices = new double[Count];
        var districts = Distribute(world, moved?[i] ?? _countryRegions[i].RegionIndexes, b);
        var leakage = districts.Sum(d => d.Lost) / Math.Max(.001, districts.Sum(d => d.Delivered + d.Distributed));
        for (int k = 0; k < Count; k++)
        {
            var p = b.Items[k];
            var old = b.Prior(k);
            var service = k >= Goods;
            var landed = p.Received + p.InTransit;
            var arriving = Math.Max(0, p.Shipped - p.Received);
            var production = p.Local + p.Exported - p.Reexport;
            var available = Math.Max(0, p.Opening + landed + p.Local - p.Reexport);
            var loss = service ? 0 : available * Math.Clamp(.001 + .025 * leakage + (k == 1 ? .004 : 0), 0, .04);
            var used = service ? available : Math.Min(available - loss, p.Wanted);
            var capacity = Math.Max(p.Wanted, p.Local) * (1 + p.Target / 30) * b.Hub;
            var overflow = Math.Max(0, available - loss - used - capacity);
            loss += overflow;
            var stock = Math.Max(0, available - loss - used);
            var foreign = Math.Min(stock, stock * (p.Foreign + landed) / Math.Max(.000001, available));
            var origin = p.OriginVolume > p.Foreign ? p.Origin : p.PriorOrigin;
            var shortage = Math.Max(0, p.Wanted - used);
            var days = Math.Min(999, 30 * stock / Math.Max(.000001, p.Wanted));
            var unmet = shortage / Math.Max(.001, p.Wanted);
            var deliveredPrice = LandedPrice(p.Local, p.Shipped, p.Bought, p.Freight, p.Duty);
            var substitution = p.Substitution / Math.Max(.001, p.Bought);
            var scarcity = service ? 0 : .12 * Math.Clamp((p.Target - days) / 60, -1, 1);
            var price = .65 * (old?.Price ?? 1) + .35 * Math.Clamp(deliveredPrice *
                (1 + scarcity + .57 * unmet - .12 * substitution), .55, 2.8);
            if (Use(k) == 1)
            {
                var fit = 1 - .18 * substitution;
                // Local production above the domestic requirement can
                // replace a missing part once. Stock still on the shelf
                // remains in the next month's opening inventory.
                var replacements = Math.Max(0, p.Local - b.DomesticInputs);
                b.LandedInputs += FactoryInputs(used, landed, p.Opening, stock, p.Reexport, loss, replacements) * fit;
                // Old inventories can meet ordinary demand. They cannot clear
                // this month's purchase for the conversion workshop.
                b.NewInputs += Math.Min(p.Received, used) * fit;
            }
            pressure += (price - 1) * p.Wanted;
            harm += shortage;
            need += p.Wanted;
            duties += p.Duty;
            unshipped += p.Unshipped;
            if (k is 5 or 6) materials += p.Sold;
            imported[k] = p.Bought;
            exported[k] = p.Sold;
            prices[k] = price;
            products.Add(new(Products[k], p.Price, price, p.Quality, p.Capacity, p.Opening, production, p.Wanted,
                used, stock, loss, foreign, origin, p.Shipped, arriving, landed, p.Exported, p.Bought, p.Sold,
                p.Reexport, p.Squares / Math.Max(1e-20, p.Bought * p.Bought), p.Supplier,
                p.Largest / Math.Max(1e-12, p.Bought), days, p.Target, p.Freight, p.Duty, substitution, shortage));
        }
        var history = b.Old?.History ?? [];
        if (history.Length >= 24) history = history.RemoveAt(0);
        history = history.Add(new(world.Date.AddMonths(-1), [.. imported], [.. exported], [.. prices]));
        var idle = Math.Max(0, b.Capacity - sales);
        var employment = idle / Math.Max(.001, b.Capacity);
        pressure /= Math.Max(.001, need);
        var withheld = Math.Max(0, stages.ApprovedUsd - b.TotalDemand);
        var gap = Math.Max(0, b.TotalDemand - stages.MatchedUsd);
        var transport = Math.Min(unshipped, gap);
        var blocked = Math.Min(gap - transport, b.Refused);
        var congestion = Math.Clamp(b.Congestion + .55 * transport / Math.Max(.001, b.TotalDemand), 0, .95);
        var hub = Math.Clamp(.96 * b.Hub + .04 + .14 * Math.Min(.1, (b.TransitFees + b.Turnover * .08) /
            Math.Max(.001, purchases + sales)) - .008 * congestion, .8, 1.4);
        var discontent = 6 * harm / Math.Max(.001, need) + 2 * pressure + .6 * employment;
        var previous = b.Country.EconomyReport?.External;
        var commodities = Math.Max(0, (previous?.ExportsUsd ?? 0) - (previous?.Other?.Sales ?? 0));
        var exposure = .74 * (b.Old?.Exposure ?? ExportMarkets.Exposure(b.Country.Id)) +
            .26 * (materials * .55 + commodities * ExportMarkets.Exposure(b.Country.Id)) / Math.Max(.001, sales + commodities);
        return new(products.MoveToImmutable(), [.. b.Invoices], districts, history, duties, b.Support, b.TransitFees,
            congestion, hub, b.Invoices.Sum(v => v.Arrears), b.CreditLoss, b.Invoices.Sum(v => v.Netted), b.Turnover,
            pressure, employment, Math.Max(0, stages.RequestedUsd - stages.ApprovedUsd), withheld + blocked, transport,
            Math.Max(0, gap - transport - blocked), b.SalesSquares / Math.Max(1e-20, sales * sales), exposure,
            Math.Clamp(.2 - discontent, -4, .45));
    }

    // Reserve domestic deliveries against the same month's accessible surplus.
    // Producers and customers on the constrained side share the same fill rate.
    internal static void RegionalTransfers(ReadOnlySpan<double> balance, ReadOnlySpan<double> access,
        Span<double> received, Span<double> sent)
    {
        double need = 0, supply = 0;
        for (var i = 0; i < balance.Length; i++)
        {
            var volume = balance[i] * access[i];
            received[i] = Math.Max(0, -volume);
            sent[i] = Math.Max(0, volume);
            need += received[i];
            supply += sent[i];
        }
        if (need > supply)
        {
            var share = supply / need;
            for (var i = 0; i < balance.Length; i++) received[i] *= share;
        }
        else if (supply > need)
        {
            var share = need / supply;
            for (var i = 0; i < balance.Length; i++) sent[i] *= share;
        }
    }

    // The squared chord on a unit sphere orders suppliers like great-circle
    // distance. Compute the trigonometry once, including at the date line.
    private readonly MarketLocation[] _marketLocations;
    internal readonly record struct MarketLocation(double X, double Y, double Z)
    {
        internal static MarketLocation At(double longitude, double latitude)
        {
            var (sinLat, cosLat) = Math.SinCos(latitude * (Math.PI / 180));
            var (sinLon, cosLon) = Math.SinCos(longitude * (Math.PI / 180));
            return new(cosLat * cosLon, cosLat * sinLon, sinLat);
        }

        internal double SquaredDistance(MarketLocation other)
        {
            var x = X - other.X;
            var y = Y - other.Y;
            var z = Z - other.Z;
            return x * x + y * y + z * z;
        }
    }

    // Only the attribution of the main supplier depends on distance. The
    // volumes above are already fixed, including for the last destination.
    private void RegionalOrigins(int[] ids, double[] deliveries, double[] dispatched, string?[] origins)
    {
        if (ids.Length < 2) return;
        Span<int> buyers = ids.Length <= 256 ? stackalloc int[ids.Length] : new int[ids.Length];
        Span<double> free = ids.Length <= 256 ? stackalloc double[ids.Length] : new double[ids.Length];
        dispatched.CopyTo(free);
        var count = 0;
        for (var i = 0; i < ids.Length; i++)
            if (deliveries[i] > 0) buyers[count++] = i;
        buyers = buyers[..count];
        buyers.Sort((i, j) =>
        {
            var size = deliveries[j].CompareTo(deliveries[i]);
            return size != 0 ? size : string.CompareOrdinal(_regions[ids[i]].Id, _regions[ids[j]].Id);
        });
        foreach (var i in buyers)
        {
            var to = _marketLocations[ids[i]];
            var need = deliveries[i];
            var largest = 0d;
            while (need > 0)
            {
                var source = -1;
                var nearest = double.PositiveInfinity;
                for (var j = 0; j < free.Length; j++)
                {
                    if (free[j] <= 0) continue;
                    var distance = to.SquaredDistance(_marketLocations[ids[j]]);
                    if (distance > nearest || distance == nearest && source >= 0 &&
                        string.CompareOrdinal(_regions[ids[j]].Id, _regions[ids[source]].Id) >= 0) continue;
                    nearest = distance;
                    source = j;
                }
                if (source < 0) break;
                var sent = Math.Min(need, free[source]);
                free[source] -= sent;
                need -= sent;
                if (sent <= largest) continue;
                largest = sent;
                origins[i] = _regions[ids[source]].Id;
            }
        }
    }

    private ImmutableArray<LocalMarket> Distribute(WorldState world, int[] ids, MarketBook book)
    {
        if (ids.Length == 0) return [];
        var previous = book.Old?.Regions.ToDictionary(x => x.Region);
        var production = new double[ids.Length];
        var output = 0d;
        var people = Math.Max(1d, book.Population);
        foreach (var (i, j) in ids.Index())
        {
            var region = world.Regions[j];
            var sector = RegionalProfile.Specialization(region.Id);
            production[i] = Math.Max(0, region.NominalOutput) * (.4 + _regions[j].IndustrialShare) *
                (sector is "Industry" or "Manufacturing" ? 1.4 : sector is "Agriculture" ? .68 : 1);
            output += production[i];
        }
        var volume = book.Items.Take(Goods).Sum(p => p.Local + p.Received + p.InTransit);
        var result = ImmutableArray.CreateBuilder<LocalMarket>(ids.Length);
        var deliveries = new double[ids.Length];
        var dispatched = new double[ids.Length];
        var access = new double[ids.Length];
        var origins = new string?[ids.Length];
        for (int i = 0; i < ids.Length; i++)
        {
            int j = ids[i];
            var state = world.Regions[j];
            var terrain = _scenario.History?.Terrain.GetValueOrDefault(state.Id)?.SurfaceCapacity ?? 1;
            var rural = 1 - (_regions[j].OpeningUrban ?? .5);
            var road = state.Transport is { } t ? .002 * (t.MotorwayAccess + t.RailAccess) : .15;
            access[i] = Math.Clamp((.76 + .13 * terrain + road - .21 * rural) * book.Civil *
                (1 - .8 * (state.District?.Damage ?? 0)) * (_regionCountries[j] == _countryIndex[book.Country.Id] ? 1 : .82), .05, 1);
            var share = book.Residents[i] / people;
            production[i] = output > 0 ? volume * (production[i] / output - share) : 0;
        }
        RegionalTransfers(production, access, deliveries, dispatched);
        RegionalOrigins(ids, deliveries, dispatched, origins);
        for (int i = 0; i < ids.Length; i++)
        {
            var id = world.Regions[ids[i]].Id;
            var warehouse = .87 * (previous?.GetValueOrDefault(id)?.Warehouse ?? 0) +
                .13 * (deliveries[i] + dispatched[i]) * access[i];
            var shortfall = Math.Max(0, -production[i] - deliveries[i]);
            var local = volume * book.Residents[i] / people;
            var margin = .04 + .11 * (1 - access[i]) + .035 * (book.Old?.CustomerConcentration ?? 0);
            var informal = Math.Min(shortfall, .12 * local * (1 - access[i]));
            var price = (1 + (book.Old?.PricePressure ?? 0)) * (1 + margin + .32 *
                Math.Min(1, (shortfall - informal) / Math.Max(.001, local)));
            result.Add(new(id, origins[i], deliveries[i], dispatched[i], warehouse, access[i], margin, informal, price,
                deliveries[i] * (.003 + .025 * (1 - access[i]))));
        }
        return result.MoveToImmutable();
    }
}
