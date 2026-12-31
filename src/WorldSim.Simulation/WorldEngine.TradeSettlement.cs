using System.Collections.Immutable;
using WorldSim.Core;
using static WorldSim.Simulation.MerchandiseData;

namespace WorldSim.Simulation;

public sealed partial class WorldEngine
{
    private void SettleInvoice(WorldState world, MarketBook[] books, Quote q, Quote? reverse)
    {
        var b = books[q.Buyer];
        var a = books[q.Seller];
        var buyer = world.Currencies[_countryCurrencies[q.Buyer]];
        var seller = world.Currencies[_countryCurrencies[q.Seller]];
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
            q.Until, q.Price, deferred, insured, arrears, failed, offset, q.Retaliation, [.. q.Values]));
    }

    private MerchandiseAccount CloseBook(WorldState world, int[][]? moved, int i, MarketBook b,
        OrderStages stages, double sales, double purchases)
    {
        var products = ImmutableArray.CreateBuilder<ProductMarket>(Count);
        double harm = 0, pressure = 0, need = 0, duties = 0, materials = 0;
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
            var landed = p.Received + (old?.Transit ?? 0);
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
            var shortage = Math.Max(0, p.Wanted - used);
            var days = Math.Min(999, 30 * stock / Math.Max(.000001, p.Wanted));
            var unmet = shortage / Math.Max(.001, p.Wanted);
            var dependence = p.Bought / Math.Max(.001, p.Bought + p.Local);
            var charges = (p.Freight + p.Duty) / Math.Max(.001, p.Bought);
            var substitution = p.Substitution / Math.Max(.001, p.Bought);
            var scarcity = service ? 0 : .12 * Math.Clamp((p.Target - days) / 60, -1, 1);
            var price = .65 * (old?.Price ?? 1) + .35 * Math.Clamp((1 + (p.Price * (1 + charges) - 1) * dependence) *
                (1 + scarcity + .57 * unmet - .12 * substitution), .55, 2.8);
            if (Use(k) == 1)
                b.LandedInputs += Math.Min(landed + Math.Max(0, p.Opening - stock), used) * (1 - .18 * substitution);
            pressure += (price - 1) * p.Wanted;
            harm += shortage;
            need += p.Wanted;
            duties += p.Duty;
            if (k is 5 or 6) materials += p.Sold;
            imported[k] = p.Bought;
            exported[k] = p.Sold;
            prices[k] = price;
            products.Add(new(Products[k], p.Price, price, p.Quality, p.Capacity, p.Opening, production, p.Wanted,
                used, stock, loss, foreign, p.Origin, p.Shipped, arriving, landed, p.Exported, p.Bought, p.Sold,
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
        var transport = Math.Min(b.Lost, gap);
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

    private ImmutableArray<LocalMarket> Distribute(WorldState world, int[] ids, MarketBook book)
    {
        if (ids.Length == 0) return [];
        var previous = book.Old?.Regions.ToDictionary(x => x.Region);
        var production = new double[ids.Length];
        double output = 0, people = 0;
        foreach (var (i, j) in ids.Index())
        {
            var region = world.Regions[j];
            var sector = RegionalProfile.Specialization(region.Id);
            production[i] = Math.Max(0, region.NominalOutput) * (.4 + _regions[j].IndustrialShare) *
                (sector is "Industry" or "Manufacturing" ? 1.4 : sector is "Agriculture" ? .68 : 1);
            output += production[i];
            people += _regions[j].Population;
        }
        var volume = book.Items.Take(Goods).Sum(p => p.Local + p.Received);
        var result = ImmutableArray.CreateBuilder<LocalMarket>(ids.Length);
        var offered = new Queue<(int Index, double Quantity)>();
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
            production[i] = volume * (production[i] / Math.Max(.001, output) - _regions[j].Population / Math.Max(1, people));
            if (production[i] > 0) offered.Enqueue((i, production[i] * access[i]));
        }
        for (int i = 0; i < ids.Length; i++)
        {
            var deficit = -production[i] * access[i];
            while (deficit > .000001 && offered.TryPeek(out var from))
            {
                var sent = Math.Min(deficit, from.Quantity);
                deliveries[i] += sent;
                dispatched[from.Index] += sent;
                origins[i] ??= world.Regions[ids[from.Index]].Id;
                deficit -= sent;
                offered.Dequeue();
                if (sent < from.Quantity) offered.Enqueue((from.Index, from.Quantity - sent));
            }
        }
        for (int i = 0; i < ids.Length; i++)
        {
            var id = world.Regions[ids[i]].Id;
            var warehouse = .87 * (previous?.GetValueOrDefault(id)?.Warehouse ?? 0) +
                .13 * (deliveries[i] + dispatched[i]) * access[i];
            var shortfall = Math.Max(0, -production[i] - deliveries[i]);
            var local = volume * _regions[ids[i]].Population / Math.Max(1, people);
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
