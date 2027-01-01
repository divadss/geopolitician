using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal static partial class MaterialMarket
{
    private readonly record struct Bid(int Supplier, int Buyer, double Amount, Path Path, bool Contract);

    private static void Trade(WorldState world, Dictionary<string, int> ids, Routes routes, int k, MineralAccount[] month,
        double[] offer, double[] order, MineralDirective?[] rules, ImmutableArray<MineralDelivery>[]? prior = null)
    {
        var count = month.Length;
        var sellers = Enumerable.Range(0, count).Where(s => offer[s] > 0).ToArray();
        // Scores depend on the supplier's remaining offer, which is constant
        // throughout a round. Compute each fractional power once per seller.
        var strength = new double[count];
        foreach (var s in sellers) strength[s] = Math.Pow(offer[s], .38);
        var initial = (double[])order.Clone();
        var tender = new double[count];
        var bids = new List<Bid>(count * 2);
        var accounts = new Dictionary<int, MineralDelivery>?[count];
        var sold = new double[count];
        var until = world.Date.AddMonths(30);
        Path Connection(int s, int b)
        {
            if (rules[s]?.Embargo == world.Countries[b].Id) return default;
            return routes.Between(s, b);
        }
        void Request(int s, int b, double amount, Path path, bool contract)
        {
            if (amount <= 0) return;
            bids.Add(new(s, b, amount, path, contract));
        }
        void Settle()
        {
            foreach (var bid in bids) tender[bid.Supplier] += bid.Amount;
            foreach (var bid in bids)
            {
                var (s, b, amount, path, contract) = bid;
                var shipped = Math.Min(order[b], amount * Math.Min(1, offer[s] / tender[s]));
                if (shipped <= 0) continue;
                order[b] = Math.Max(0, order[b] - shipped);
                sold[s] += shipped;
                var book = accounts[b] ??= [];
                var deal = book.GetValueOrDefault(s) ?? new(world.Countries[s].Id, 0, world.Date, 0, 0, path.Route);
                book[s] = deal with
                {
                    Delivered = deal.Delivered + shipped,
                    Spot = deal.Spot + (contract ? 0 : shipped),
                    Diverted = deal.Diverted + (path.Indirect ? shipped * (path.Route == "indirect" ? 1 : .05) : 0)
                };
            }
            for (int s = 0; s < count; s++)
                if (tender[s] > 0)
                {
                    offer[s] = Math.Max(0, offer[s] - sold[s]);
                    month[s] = month[s] with { Exported = month[s].Exported + sold[s] };
                    tender[s] = sold[s] = 0;
                }
            bids.Clear();
        }
        for (var b = 0; b < count; b++)
        {
            var old = prior == null ? Previous(world.Countries[b], k)?.Deliveries ?? default : prior[b];
            if (!old.IsDefaultOrEmpty)
                foreach (var d in old)
                    if (d.Contract > 0 && d.Until > world.Date && ids.TryGetValue(d.Supplier, out var source) && source != b)
                    {
                        var path = Connection(source, b);
                        (accounts[b] ??= [])[source] = new(d.Supplier, d.Contract, d.Until, 0, 0, path.Route ?? "closed");
                    }
            if (order[b] <= 0) continue;
            var book = accounts[b] ??= [];
            var ceiling = .72 * initial[b];
            var remaining = ceiling - book.Values.Sum(d => d.Contract);
            for (int slot = book.Count; slot < 2 && remaining > 0; slot++)
            {
                var best = -1;
                double bestScore = 0;
                Path selected = default;
                foreach (var s in sellers)
                {
                    if (s == b || book.ContainsKey(s)) continue;
                    var path = Connection(s, b);
                    var score = path.Access * path.Preference * strength[s];
                    if (score <= bestScore) continue;
                    (best, selected, bestScore) = (s, path, score);
                }
                if (best < 0) break;
                var tonnes = Math.Min(offer[best], remaining * (slot == 0 ? .62 : 1));
                book.Add(best, new(world.Countries[best].Id, tonnes, until, 0, 0, selected.Route));
                remaining -= tonnes;
            }
            // An older bundle of contracts can exceed this month's remaining
            // order. Scale the active contracts together before suppliers ration
            // their stock, keeping the signed volumes for future months.
            var start = bids.Count;
            double requested = 0;
            foreach (var (s, d) in book)
            {
                if (offer[s] <= 0) continue;
                var path = Connection(s, b);
                if (path.Access <= 0) continue;
                requested += d.Contract;
                Request(s, b, d.Contract * path.Access, path, true);
            }
            if (requested > order[b])
            {
                var fraction = order[b] / requested;
                for (var i = start; i < bids.Count; i++)
                    bids[i] = bids[i] with { Amount = bids[i].Amount * fraction };
            }
        }
        Settle();
        // Clear residual bids pro rata on each supplier, with allied emergency demand first.
        for (int pass = 0; pass < 6; pass++)
        {
            foreach (var s in sellers) strength[s] = Math.Pow(offer[s], .24);
            for (int b = 0; b < count; b++)
            {
                if (order[b] <= 1e-8 * initial[b]) continue;
                int best = -1;
                double bestScore = 0, lot = 0;
                Path selected = default;
                foreach (var s in sellers)
                {
                    if (s == b || offer[s] <= 1e-10 * initial[b]) continue;
                    var path = Connection(s, b);
                    if (path.Access <= 0 || pass == 0 && !path.Ally) continue;
                    var received = accounts[b]?.GetValueOrDefault(s)?.Delivered ?? 0;
                    var space = Math.Min(order[b], initial[b] * path.Access - received);
                    if (space <= 1e-9 * initial[b]) continue;
                    var score = Math.Min(offer[s], space) * path.Preference * (received > 0 && pass < 3 ? .54 : 1) * strength[s];
                    if (score <= bestScore) continue;
                    (best, selected, bestScore, lot) = (s, path, score, space);
                }
                if (best >= 0) Request(best, b, lot, selected, false);
            }
            if (pass > 0 && bids.Count == 0) break;
            Settle();
        }
        for (var b = 0; b < count; b++)
            if (accounts[b] is { Count: > 0 } deliveries)
                month[b] = month[b] with { Imported = deliveries.Values.Sum(d => d.Delivered), Deliveries = [.. deliveries.Values] };
    }
}
