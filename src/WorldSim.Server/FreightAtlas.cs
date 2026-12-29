using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;
using WorldSim.Core;

namespace WorldSim.Server;

internal sealed record FreightView(DateOnly Month, string? Country, FreightTotals[] Totals, FreightLane[] Lanes,
    FreightPort[] Ports, ImmutableArray<PassageReport> Passages, StockCover[] Reserves, InputStocks? Inputs,
    BorderTrade Direct, Dictionary<string, FreightTotals[]> Through, Dictionary<string, PipelineView> Pipelines)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Dictionary<string, StockMovement>? Movements { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public RegionalFoodTrade? FoodLand { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Dictionary<string, double>? FoodDays { get; init; }
}
internal sealed record BorderTrade(int Count, double ValueUsd, BorderDelivery[] Deliveries,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] BorderValues? Local);
internal sealed record BorderValues(double Imports, double Exports, double Transit);
internal sealed record BorderDelivery(string Seller, string Buyer, double ValueUsd,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Via = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] OverlandJourney? Journey = null);
internal sealed record FreightPort(string Id, string Country, string Name, double Longitude, double Latitude,
    double Load, double WaitingUsd, double WaitDays, int CongestedMonths,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool Closed,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] double ExtraCapacity,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] double? ExpansionPaid);
internal sealed record StockCover(string Country, double? Industry, double? Food, double? Oil, double? Gas,
    double? Coal, double? Products);
internal sealed record FreightTotals(string Traffic, int Count, double Sent, double Arrived, double Afloat,
    double Held, double Waiting, int Diverted)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Dictionary<string, FreightTotals>? Directions { get; init; }
}
internal sealed record FreightLane(string From, string To, string Seller, string Buyer, string Traffic,
    ImmutableArray<string> Via, double Sent, double Arrived, double Afloat,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] double Progress,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] double Held,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] double Waiting,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] double WaitDays,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] double SailingDays,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool Diverted)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public FreightTurn? Turn { get; init; }
}
internal sealed record FreightTurn(double Longitude, double Latitude, int Passed, double Progress);

// The open manifest is simulation state. Publish a bounded set of directional
// lanes, with exact totals before sampling. Share one index across daily frames,
// selections and observers looking at the same completed month.
internal sealed class FreightAtlas
{
    private static readonly ConditionalWeakTable<MaritimeMonth, Lazy<FreightAtlas>> Reports = new();
    private readonly Dictionary<string, FreightPort> _ports = [];
    private readonly FreightPort[] _exceptions;
    private readonly Dictionary<string, string> _owners = [];
    private readonly Dictionary<string, FreightStores> _stores = [];
    private readonly Dictionary<string, List<FreightLane>> _local = [];
    private readonly ConcurrentDictionary<string, FreightView> _selections = new();
    private readonly BorderDelivery[] _border;
    private readonly PipelineAtlas _pipelines;
    private readonly RegionalFoodAtlas? _foodLand;
    private readonly MaritimeMonth _month;
    private readonly StockCover[] _reserves;
    private readonly FreightView _global;

    // A saved game can contain many separate arrays for the same path.
    // Compare the passages directly without joining their names per cargo.
    private readonly record struct Key(string From, string To, string Seller, string Buyer, string Traffic, ImmutableArray<string> Via)
    {
        public bool Equals(Key other) => From == other.From && To == other.To && Seller == other.Seller &&
            Buyer == other.Buyer && Traffic == other.Traffic && Via.AsSpan().SequenceEqual(other.Via.AsSpan());
        public override int GetHashCode() => HashCode.Combine(From, To, Seller, Buyer, Traffic, Via.Length);
    }
    private sealed class Flow
    {
        public double Sent, Arrived, Afloat, Held, Waiting, WaitDays, Progress, SailingDays;
        public bool Diverted;
        public CargoTurn? Turn;
        public double FromTurn;
    }

    private FreightAtlas(Scenario scenario, WorldState world, MaritimeMonth month)
    {
        _month = month;
        var days = DateTime.DaysInMonth(month.Month.Year, month.Month.Month);
        foreach (var country in scenario.Countries)
            foreach (var region in country.Regions) _owners[region.Id] = country.Id;
        foreach (var region in world.Security?.Administration ?? []) _owners[region.RegionId] = region.AccountingAuthority;
        var works = new Dictionary<string, RegionalTransport>();
        var power = world.Power?.Month == month.Month ? world.Power : null;
        foreach (var c in world.Countries)
            _stores[c.Id] = new(c.Development?.Stocks, power?.Countries.GetValueOrDefault(c.Id)?.Fuels);
        foreach (var region in world.Regions)
        {
            if (region.Transport is { PortImprovement: > 0 } or { Project.Kind: "cargoPort" })
                works[region.Id] = region.Transport;
            if (region.Accounts is { Food: { } food } accounts && accounts.Month == month.Month &&
                _owners.TryGetValue(region.Id, out var owner) && _stores.TryGetValue(owner, out var stores))
                stores.Include(region.Id, food, days);
        }
        _reserves = [.. world.Countries.Select(c => _stores[c.Id].Cover(c.Id, days))];
        var reports = month.Ports.ToDictionary(p => p.TerminalId);
        foreach (var terminal in scenario.CivilTransport?.Terminals ?? [])
        {
            if (!reports.TryGetValue(terminal.Id, out var p)) continue;
            var transport = works.GetValueOrDefault(terminal.RegionId);
            double? paid = transport?.Project is { Kind: "cargoPort", CompletedOn: null, CostMillionsUsd: > 0 } project
                ? Math.Clamp(project.SpentMillionsUsd / project.CostMillionsUsd, 0, 1) : null;
            _ports[terminal.Id] = new(terminal.Id, p.CountryId, terminal.Name, terminal.Longitude, terminal.Latitude,
                p.Capacity > 0 ? p.Handled / p.Capacity : 0, p.Waiting * 10, p.WaitDays, p.CongestedMonths,
                p.Capacity <= 0, (transport?.PortImprovement ?? 0) / 100, paid);
        }
        // A blocked terminal may disappear from the busiest lanes entirely.
        // Include it independently of today's cargo and route sampling.
        _exceptions = [.. _ports.Values
            .Where(p => p.Closed || p.WaitingUsd > 0 || p.CongestedMonths > 0 || p.ExpansionPaid != null || p.ExtraCapacity > 0)
            .OrderByDescending(p => p.WaitingUsd).ThenByDescending(p => p.Closed)
            .ThenByDescending(p => p.ExpansionPaid != null).ThenByDescending(p => p.CongestedMonths)];
        var groups = new Dictionary<Key, Flow>(month.Shipments.Length);
        Flow? Route(string from, string to, string? seller, string? buyer, string traffic, ImmutableArray<string> via)
        {
            if (!_ports.TryGetValue(from, out var a) || !_ports.TryGetValue(to, out var b)) return null;
            var key = new Key(from, to, seller ?? a.Country, buyer ?? b.Country, traffic, via);
            if (!groups.TryGetValue(key, out var row)) groups.Add(key, row = new());
            return row;
        }
        foreach (var s in month.Shipments)
        {
            var flow = Route(s.From, s.To, s.Seller, s.Buyer, s.Traffic, s.Via);
            if (flow == null) continue;
            flow.Sent += s.ValueUsd;
            flow.Arrived += s.ArrivedUsd ?? s.ValueUsd;
            flow.Held += s.HeldUsd;
            flow.Diverted |= s.Rerouted || s.DivertedUsd > 0;
        }
        foreach (var b in month.Afloat ?? [])
        {
            if (b.Order.Traffic == "food" && _stores.TryGetValue(b.Order.Buyer, out var stores))
                stores.OnWater(b);
            var flow = Route(b.From, b.To, b.Order.Seller, b.Order.Buyer, b.Order.Traffic, b.Via);
            if (flow == null) continue;
            // A marker can follow a diversion only when all outstanding
            // consignments on this lane share the same turning point.
            if (flow.Afloat == 0) flow.Turn = b.Turn;
            else if (flow.Turn != b.Turn) flow.Turn = null;
            if (flow.Turn != null) flow.FromTurn += b.ValueUsd * b.SailingProgress();
            flow.Afloat += b.ValueUsd;
            flow.SailingDays += b.Sailed * b.ValueUsd;
            flow.Progress += b.ValueUsd * Math.Clamp(b.Sailed / Math.Max(.01, b.Days), 0, 1);
            flow.Diverted |= b.Rerouted;
            if (b.WaitDays <= 0) continue;
            flow.Waiting += b.ValueUsd;
            flow.WaitDays = Math.Max(flow.WaitDays, b.WaitDays);
        }
        var lanes = new List<FreightLane>(groups.Count);
        foreach (var (k, g) in groups)
        {
            if (g.Sent + g.Arrived + g.Afloat + g.Held <= 0) continue;
            var lane = new FreightLane(k.From, k.To, k.Seller, k.Buyer, k.Traffic, k.Via,
                g.Sent, g.Arrived, g.Afloat, g.Afloat > 0 ? g.Progress / g.Afloat : 0,
                g.Held, g.Waiting, g.WaitDays, g.Afloat > 0 ? g.SailingDays / g.Afloat : 0, g.Diverted)
            {
                Turn = g.Turn is { } at && g.Afloat > 0
                    ? new(at.Longitude, at.Latitude, at.Passed, g.FromTurn / g.Afloat)
                    : null
            };
            lanes.Add(lane);
            void Include(string country)
            {
                if (!_local.TryGetValue(country, out var list)) _local.Add(country, list = []);
                list.Add(lane);
            }
            Include(k.Seller);
            if (k.Buyer != k.Seller) Include(k.Buyer);
            var a = _ports[k.From].Country;
            var b = _ports[k.To].Country;
            if (a != k.Seller && a != k.Buyer) Include(a);
            if (b != k.Seller && b != k.Buyer && b != a) Include(b);
        }
        _border = DirectTrade(scenario, world, lanes);
        _pipelines = new(world.Power, month.Month);
        if (world.FoodMarket is { } staples)
            _foodLand = new(scenario.CivilTransport, staples, _owners);
        _global = Select(null, lanes);
    }

    // Contracts are settled at the loading price before tariff concessions.
    // A transit booking already excludes sea freight. For neighbours
    // subtract the port leg once and include any inland waterways.
    private BorderDelivery[] DirectTrade(Scenario scenario, WorldState world, List<FreightLane> lanes)
    {
        if (_month.Afloat == null) return [];
        var adjacent = new HashSet<(string, string)>();
        foreach (var (a, b) in Exposure.LandCrossings(scenario))
        {
            if (!_owners.TryGetValue(a, out var from) || !_owners.TryGetValue(b, out var to) || from == to) continue;
            adjacent.Add((from, to));
            adjacent.Add((to, from));
        }
        var values = new Dictionary<(string Seller, string Buyer, string? Via), double>();
        var paths = new Dictionary<(string Seller, string Buyer, string? Via), OverlandJourney>();
        foreach (var buyer in world.Countries)
        {
            if (buyer.EconomyReport is not { } economy || economy.Month != _month.Month) continue;
            foreach (var order in economy.Suppliers)
            {
                var transit = order.InlandTransit;
                if (transit == null && !adjacent.Contains((order.Supplier, buyer.Id))) continue;
                var key = (order.Supplier, buyer.Id, transit?.Via);
                if (transit?.Journey != null) paths.TryAdd(key, transit.Journey);
                values[key] = values.GetValueOrDefault(key) +
                    (transit?.ValueUsd ?? (order.DeliveredUsd + order.ExportDiscountUsd));
            }
        }
        foreach (var lane in lanes)
        {
            var key = (lane.Seller, lane.Buyer, (string?)null);
            if (lane.Traffic == "industry" && lane.Sent > 0 && values.TryGetValue(key, out var value))
                values[key] = value - lane.Sent;
        }
        return [.. values.Where(p => p.Value > 1e-8).OrderByDescending(p => p.Value)
            .Select(p => new BorderDelivery(p.Key.Seller, p.Key.Buyer, p.Value, p.Key.Via,
                p.Key.Via == null ? null : paths.GetValueOrDefault(p.Key)))];
    }

    private FreightView Select(string? country, List<FreightLane> lanes)
    {
        static FreightTotals Aggregate(string traffic, IEnumerable<FreightLane> group)
        {
            var count = 0;
            var diverted = 0;
            double sent = 0, arrived = 0, afloat = 0, held = 0, waiting = 0;
            foreach (var lane in group)
            {
                count++;
                sent += lane.Sent;
                arrived += lane.Arrived;
                afloat += lane.Afloat;
                held += lane.Held;
                waiting += lane.Waiting;
                if (lane.Diverted) diverted++;
            }
            return new(traffic, count, sent, arrived, afloat, held, waiting, diverted);
        }
        string Direction(FreightLane l) => l.Buyer == country
            ? l.Seller == country ? "domestic" : "imports"
            : l.Seller == country ? "exports" : "transit";

        // A proxy port serving an inland customer is a transit stop. Count
        // the transaction at the two trading partners and never as an import
        // of the port operator. Keep one visible example for each direction.
        FreightTotals Summary(string kind, IReadOnlyList<FreightLane> cargo, List<FreightLane> examples)
        {
            var amounts = Aggregate(kind, cargo);
            if (country == null) return amounts;
            var directions = new Dictionary<string, FreightTotals>();
            foreach (var direction in cargo.GroupBy(Direction))
            {
                examples.Add(direction.First());
                directions.Add(direction.Key, Aggregate(kind, direction));
            }
            return amounts with { Directions = directions };
        }

        var totals = new List<FreightTotals>();
        var through = new Dictionary<string, List<FreightTotals>>();
        var visible = new List<FreightLane>();
        var limit = country == null ? 36 : 64;
        foreach (var group in lanes.GroupBy(l => l.Traffic))
        {
            var busy = group.OrderByDescending(l => Math.Max(Math.Max(l.Sent, l.Arrived), l.Afloat) + l.Held).ToArray();
            // The passage filter needs full totals and a representative lane
            // even where a strait only serves small regional shipments.
            var examples = new List<FreightLane>();
            totals.Add(country == null ? Aggregate(group.Key, group) : Summary(group.Key, busy, examples));
            var byPassage = new Dictionary<string, List<FreightLane>>();
            foreach (var lane in busy)
                foreach (var id in lane.Via)
                {
                    if (!byPassage.TryGetValue(id, out var traffic)) byPassage[id] = traffic = [];
                    if (traffic.Count == 0 || !ReferenceEquals(traffic[^1], lane)) traffic.Add(lane);
                }
            foreach (var (id, traffic) in byPassage)
            {
                if (country == null) examples.Add(traffic[0]);
                if (!through.TryGetValue(id, out var list)) through[id] = list = [];
                list.Add(Summary(group.Key, traffic, examples));
            }
            // Keep a share for bottlenecks and detours, even on smaller routes.
            var problems = group.Where(l => l.Waiting > 0 || l.Held > 0 || l.Diverted)
                .OrderByDescending(l => l.Waiting + l.Held + .1 * l.Afloat).Take(limit / 3);
            visible.AddRange(examples.Concat(problems).Concat(busy).Distinct().Take(limit));
        }
        var seen = new HashSet<string>();
        var ports = new List<FreightPort>();
        foreach (var lane in visible)
        {
            if (seen.Add(lane.From)) ports.Add(_ports[lane.From]);
            if (seen.Add(lane.To)) ports.Add(_ports[lane.To]);
        }
        var added = 0;
        foreach (var port in _exceptions)
        {
            if (country != null && country != port.Country || !seen.Add(port.Id)) continue;
            ports.Add(port);
            if (++added == 24 && country == null) break;
        }
        var border = country == null ? _border : _border
            .Where(b => b.Seller == country || b.Buyer == country || b.Via == country).ToArray();
        var local = country == null ? null : new BorderValues(
            border.Where(b => b.Buyer == country).Sum(b => b.ValueUsd),
            border.Where(b => b.Seller == country).Sum(b => b.ValueUsd),
            border.Where(b => b.Via == country).Sum(b => b.ValueUsd));
        var stocks = country == null ? null : _stores.GetValueOrDefault(country);
        return new(_month.Month, country, [.. totals], [.. visible], [.. ports], _month.Passages,
            _reserves, stocks?.Inputs,
            new(border.Length, border.Sum(b => b.ValueUsd), [.. border.Take(limit)], local),
            through.ToDictionary(e => e.Key, e => e.Value.ToArray()), _pipelines.Select(country, limit))
        {
            Movements = stocks?.Movements(),
            FoodLand = _foodLand?.Select(country, limit, _stores),
            FoodDays = stocks?.FoodDays
        };
    }

    internal static FreightView? View(Scenario scenario, WorldState world, string? territory)
    {
        if (world.CivilTransport?.Maritime is not { } month) return null;
        var index = Reports.GetValue(month, m => new(() => new(scenario, world, m))).Value;
        if (territory == null) return index._global;
        var country = index._owners.GetValueOrDefault(territory, territory);
        // Cache only real countries. A free-form territory parameter must
        // never create an unbounded number of retained local views.
        if (!index._stores.ContainsKey(country)) return index.Select(country, []);
        return index._selections.GetOrAdd(country, static (id, atlas) =>
            atlas.Select(id, atlas._local.GetValueOrDefault(id) ?? []), index);
    }
}
