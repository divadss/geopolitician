using WorldSim.Core;

namespace WorldSim.Server;

internal sealed record PipelineView(int Count, double ValueUsd, double Volume, int Busy, PipelineDelivery[] Deliveries,
    PipelineVolumes? Local);
internal sealed record PipelineVolumes(double Imports, double Exports, double Transit);
internal sealed record PipelineDelivery(string Seller, string Buyer, string[] Via, double ValueUsd, double Volume,
    PipelineSegment? Peak, int[] BusySections);
internal sealed record PipelineSegment(string From, string To, double Used, double Capacity);

// A sale can use several shared interconnectors. Count the consignment once,
// including in a transit country's view. The whole line's utilization is a
// separate measurement, never inferred from one buyer's invoice or quota.
internal sealed class PipelineAtlas
{
    private readonly Dictionary<string, PipelineDelivery[]> _flows = [];

    internal PipelineAtlas(PowerSystem? power, DateOnly month)
    {
        if (power == null || power.Month != month) return;
        var lines = new Dictionary<(int Carrier, string A, string B), EnergyLine>();
        var deliveries = new Dictionary<(int Carrier, string Seller, string Buyer, string Path), PipelineDelivery>();
        foreach (var (owner, book) in power.Countries)
        {
            foreach (var line in book.Lines ?? [])
            {
                // Both endpoint accounts report the same physical asset.
                if (line.Carrier is not (0 or 1) || line.A != owner || line.Capacity <= 0) continue;
                lines[(line.Carrier, line.A, line.B)] = line;
                lines[(line.Carrier, line.B, line.A)] = line;
            }
        }
        foreach (var (buyer, book) in power.Countries)
        {
            foreach (var purchase in book.Purchases)
            {
                if (purchase is not { Mode: "pipeline", Carrier: 0 or 1, Volume: > 0 }) continue;
                var via = purchase.Via ?? (purchase.Transit is { } transfer ? [transfer] : []);
                var key = (purchase.Carrier, purchase.Supplier, buyer, string.Join('|', via));
                if (deliveries.TryGetValue(key, out var existing))
                {
                    deliveries[key] = existing with
                    {
                        ValueUsd = existing.ValueUsd + purchase.InvoiceUsd,
                        Volume = existing.Volume + purchase.Volume
                    };
                    continue;
                }
                PipelineSegment? busiest = null;
                List<int>? busy = null;
                var from = purchase.Supplier;
                for (var i = 0; i <= via.Length; i++)
                {
                    var to = i < via.Length ? via[i] : buyer;
                    if (lines.TryGetValue((purchase.Carrier, from, to), out var leg))
                    {
                        if (leg.Used >= .85 * leg.Capacity) (busy ??= []).Add(i);
                        if (busiest == null || leg.Used / leg.Capacity > busiest.Used / busiest.Capacity)
                            busiest = new(from, to, leg.Used, leg.Capacity);
                    }
                    from = to;
                }
                deliveries.Add(key, new(purchase.Supplier, buyer, via, purchase.InvoiceUsd, purchase.Volume, busiest, busy?.ToArray() ?? []));
            }
        }
        foreach (var group in deliveries.GroupBy(pair => pair.Key.Carrier))
            _flows[group.Key == 0 ? "oilLine" : "gasLine"] =
                [.. group.Select(entry => entry.Value).OrderByDescending(d => d.Volume)];
    }

    internal Dictionary<string, PipelineView> Select(string? country, int limit)
    {
        var selection = new Dictionary<string, PipelineView>();
        foreach (var (id, all) in _flows)
        {
            var flows = country == null ? all : all.Where(d =>
                d.Seller == country || d.Buyer == country || d.Via.Contains(country)).ToArray();
            static bool Busy(PipelineDelivery d) => d.BusySections.Length > 0;
            var shown = flows.Length <= limit ? flows :
                [.. flows.Where(Busy).Take(limit / 3).Concat(flows).Distinct().Take(limit).OrderByDescending(d => d.Volume)];
            var local = country == null ? null : new PipelineVolumes(
                flows.Where(d => d.Buyer == country).Sum(d => d.Volume),
                flows.Where(d => d.Seller == country).Sum(d => d.Volume),
                flows.Where(d => d.Seller != country && d.Buyer != country).Sum(d => d.Volume));
            selection.Add(id, new(flows.Length, flows.Sum(d => d.ValueUsd), flows.Sum(d => d.Volume), flows.Count(Busy), shown, local));
        }
        return selection;
    }
}
