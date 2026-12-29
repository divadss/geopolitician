using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;
using WorldSim.Core;

namespace WorldSim.Server;

internal sealed record RegionalFoodDelivery(string From, string To, string Seller, string Buyer, double Units, double Capacity,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] double? DestinationDays);
internal sealed record RegionalFoodTrade(int Count, double Units, double Domestic, RegionalFoodDelivery[] Deliveries,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] double? Imports,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] double? Exports);

// Only paid, non-maritime food deliveries. Food contracts with an inland
// origin or destination may still have a booked sea leg. Older terminal
// connections can bind a pair of regions even without a Shipping field.
internal sealed class RegionalFoodAtlas
{
    private static readonly ConditionalWeakTable<CivilTransportDefinition, HashSet<(string, string)>> Bindings = new();
    private readonly Dictionary<string, string> _owners;
    private readonly List<FoodTradeFlow> _land = [];
    private readonly Lazy<Dictionary<string, List<FoodTradeFlow>>> _local;

    internal RegionalFoodAtlas(CivilTransportDefinition? network, FoodMarketState market, Dictionary<string, string> owners)
    {
        _owners = owners;
        var ports = network == null ? null : Bindings.GetValue(network, static definition =>
        {
            var terminals = definition.Terminals.ToDictionary(t => t.Id, t => t.RegionId);
            var pairs = new HashSet<(string, string)>();
            foreach (var link in definition.Connections)
                if (link.Traffic == "food" && terminals.TryGetValue(link.FromTerminalId, out var from)
                    && terminals.TryGetValue(link.ToTerminalId, out var to)) pairs.Add((from, to));
            return pairs;
        });
        foreach (var lane in market.Flows)
        {
            if (lane.Delivered <= 0 || lane.Shipping != null || lane.FromRegionId == lane.ToRegionId ||
                ports?.Contains((lane.FromRegionId, lane.ToRegionId)) == true ||
                !owners.ContainsKey(lane.FromRegionId) || !owners.ContainsKey(lane.ToRegionId)) continue;
            _land.Add(lane);
        }
        _land.Sort(static (a, b) =>
        {
            var rank = b.Delivered.CompareTo(a.Delivered);
            if (rank == 0) rank = string.CompareOrdinal(a.FromRegionId, b.FromRegionId);
            return rank != 0 ? rank : string.CompareOrdinal(a.ToRegionId, b.ToRegionId);
        });
        _local = new(Index);
    }

    // Navigation between countries reuses one volume-sorted index for the
    // settlement. The global overview does not need to allocate it.
    private Dictionary<string, List<FoodTradeFlow>> Index()
    {
        var index = new Dictionary<string, List<FoodTradeFlow>>();
        foreach (var lane in _land)
        {
            void Include(string country)
            {
                if (!index.TryGetValue(country, out var list)) index.Add(country, list = []);
                list.Add(lane);
            }
            var seller = _owners[lane.FromRegionId];
            var buyer = _owners[lane.ToRegionId];
            Include(seller);
            if (seller != buyer) Include(buyer);
        }
        return index;
    }

    internal RegionalFoodTrade Select(string? country, int limit, Dictionary<string, FreightStores>? stores = null)
    {
        double units = 0, imports = 0, exports = 0, domestic = 0;
        var count = 0;
        var deliveries = new List<RegionalFoodDelivery>();
        // Reserve one example per direction. A small international delivery
        // should remain selectable alongside large domestic transfers.
        var examples = new List<RegionalFoodDelivery>(3);
        var flows = country == null ? _land : _local.Value.GetValueOrDefault(country) ?? [];
        foreach (var lane in flows)
        {
            var seller = _owners[lane.FromRegionId];
            var buyer = _owners[lane.ToRegionId];
            var first = seller == buyer ? domestic == 0 : buyer == country ? imports == 0 : exports == 0;
            if (seller == buyer) domestic += lane.Delivered;
            else if (country == buyer) imports += lane.Delivered;
            else exports += lane.Delivered;
            units += lane.Delivered;
            count++;
            if (count > limit && !first) continue;
            // The inspected state already includes all local warehouses.
            // Exports and the world view need only the receiving endpoint.
            var stock = country != buyer ? stores?.GetValueOrDefault(buyer)?.FoodDays : null;
            var entry = new RegionalFoodDelivery(lane.FromRegionId, lane.ToRegionId, seller, buyer,
                lane.Delivered, lane.Capacity, stock != null && stock.TryGetValue(lane.ToRegionId, out var days) ? days : null);
            if (first) examples.Add(entry);
            else deliveries.Add(entry);
        }
        // Both lists are sorted by volume, including examples too small to
        // make the ordinary cut. Keep the totals over all actual deliveries.
        examples.AddRange(deliveries.Take(limit - examples.Count));
        return new(count, units, domestic, [.. examples.OrderByDescending(row => row.Units)],
            country == null ? null : imports, country == null ? null : exports);
    }
}
