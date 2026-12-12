using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class PowerMarket
{
    private void Trade(int k, Dictionary<string, Book> books, double[] flows, MaritimeTrade? shipping,
        WorldState world, Dictionary<string, DisputeState> disputes, DateOnly month, double price)
    {
        var sellers = books.Values.Where(s => s.Available(k) > 1e-10).Select(s => s.Id).ToHashSet();
        if (sellers.Count == 0) return;
        var active = (world.Security?.Sanctions ?? []).Where(a => a.ImplementedOn <= month && a.EndedOn is null)
            .Select(a => a.Id).ToHashSet();
        var bans = (_scenario.Security?.Sanctions ?? []).Where(s => s.Instrument == SanctionInstrument.Energy && active.Contains(s.Id))
            .GroupBy(s => (s.Issuer, s.Target)).ToDictionary(g => g.Key, g => g.Max(s => s.RestrictedShare));
        // Reserve established contracts first, then clear residual spot orders. Rotate priority monthly.
        var orders = books.Values.Where(b => b.Need[k] + b.Target[k] > b.Balance(k))
            .OrderBy(b => k == 4 && b.Origin.Generation.Sum() < .4 * b.Origin.Demand ? 0 : 1)
            .ThenBy(b => RandomEventCalendar.Sample(_scenario.EventSeed, month, "power-trade", b.Id)).ToArray();
        foreach (var b in orders)
            foreach (var deal in b.Old?.Purchases ?? [])
                if (deal.Carrier == k && deal.ContractMonths > 1 && sellers.Contains(deal.Supplier))
                    Buy(b, books[deal.Supplier], deal);
        foreach (var b in orders)
        {
            foreach (var id in _suppliers[b.Id])
            {
                if (Order(b) <= 1e-10 || sellers.Count == 0) break;
                if (!sellers.Contains(id) || b.Purchases.Any(f => f.Carrier == k && f.Supplier == id)) continue;
                Buy(b, books[id], null);
            }
            var volume = b.Purchases.Where(f => f.Carrier == k).Sum(f => f.Volume);
            if (volume > 0) b.Prices[k] = b.Purchases.Where(f => f.Carrier == k)
                .Sum(f => (f.Price + f.Fee) * f.Volume) / volume;
        }

        double Order(Book b) => b.Need[k] + b.Target[k] - b.Balance(k) - (k == 1 ? b.AtSea : 0);

        void Buy(Book b, Book s, PowerFlow? deal)
        {
            var need = Order(b);
            if (need <= 1e-10) return;
            var near = _borders[b.Id].Contains(s.Id);
            var linked = _links.TryGetValue((s.Id, b.Id), out var route);
            var pipe = k is 0 or 1;
            // The generic energy contracts also include seaborne trade. Only land
            // neighbours and explicit underwater connections support fixed links.
            var connection = BilateralDiplomacy.Key(b.Id, s.Id);
            var fixedLink = near || (k == 4 && connection is "FRA+GBR" or "DNK+NOR" or "DNK+SWE" or "ESP+MAR") ||
                (k == 1 && connection is "BEL+GBR" or "DEU+NOR" or "FRA+NOR" or "GBR+NOR" or "GBR+IRL");
            var via = (pipe || k == 4) && !fixedLink ? _borders[b.Id].FirstOrDefault(id =>
                _borders[s.Id].Contains(id) && books.ContainsKey(id) &&
                !bans.ContainsKey((id, s.Id)) && !bans.ContainsKey((id, b.Id)) &&
                disputes.GetValueOrDefault(BilateralDiplomacy.Key(id, s.Id)) is not { WarSince: not null, PeaceOn: null } &&
                disputes.GetValueOrDefault(BilateralDiplomacy.Key(id, b.Id)) is not { WarSince: not null, PeaceOn: null }) : null;
            var line = fixedLink || via is not null;
            if (k == 4 && !line) return;
            var lng = k == 1 && !line;
            if (lng && (shipping is null || b.Lng <= b.AtSea || s.Lng <= s.Sent)) return;
            var dispute = disputes.GetValueOrDefault(connection);
            var affinity = BilateralDiplomacy.Score(b.Id, s.Id, null, dispute, world.Security?.DiplomaticRelations).FromFirst;
            if (affinity <= -85 || dispute is { WarSince: not null, PeaceOn: null }) return;
            var access = 1 - Math.Max(bans.GetValueOrDefault((b.Id, s.Id)), bans.GetValueOrDefault((s.Id, b.Id)));
            if (linked) access = Math.Min(access, Math.Clamp(flows[route] / Math.Max(.001, _scenario.EnergyLinks[route].MonthlyUnits), 0, 1));
            if (access <= 0) return;
            var mode = k == 4 ? "grid" : lng ? "LNG" : pipe && line ? "pipeline" : near ? "rail" : "freight";
            var fee = mode switch { "grid" => via is null ? .025 : .05, "pipeline" => via is null ? .035 : .06, "LNG" => .16, "rail" => .04, _ => .09 };
            var diversify = (b.Old?.Concentration ?? 0) > .53 && _suppliers[b.Id].Length > 1;
            var reliance = Math.Max(0, 1 - b.Origin.Generation.Sum() / b.Origin.Demand);
            var share = k == 4 ? Math.Clamp(.15 + reliance, .26, 1) : diversify ? .55 : .86;
            var capacity = lng ? Math.Min(b.Lng - b.AtSea, s.Lng - s.Sent) :
                Math.Min(b.Need[k] * share, s.Output[k] * (line ? .85 : .55));
            var quantity = Math.Min(Math.Min(need, s.Available(k)), capacity * access);
            if (deal is not null) quantity = Math.Min(quantity, deal.Volume * 1.04);
            if (quantity <= 1e-10) return;
            var rate = deal is null ? price : .94 * deal.Price + .06 * price;
            if (lng)
            {
                quantity = shipping!.LiquefiedGas(s.Id, b.Id, quantity, UnitPrice[k] * rate);
                if (quantity <= 1e-10) return;
                b.AtSea += quantity;
                s.Sent += quantity;
            }
            else b.Imports[k] += quantity;
            s.Exports[k] += quantity;
            if (s.Available(k) <= 1e-10) sellers.Remove(s.Id);
            if (via is not null) books[via].Fees += quantity * UnitPrice[k] * .025;
            var term = deal is null ? (line && affinity >= 0 ? 24 : 0) : deal.ContractMonths - 1;
            b.Purchases.Add(new(s.Id, k, mode, quantity, capacity, rate, fee, via, term));
        }
    }
}
