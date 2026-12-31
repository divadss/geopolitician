using System.Text.Json;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class PowerMarket
{
    private sealed record GridPurchase(bool ToB, double Share, int Months);
    private sealed record Corridor(int Carrier, string A, string B, double Annual, int Year, bool DirectOnly = false,
        GridPurchase? Purchase = null);
    private sealed record Terminal(string Country, bool Export, double Annual, int Year);
    private sealed record Exchange(string A, string B, int Month, double Volume);
    private sealed record RegionalPower(Dictionary<string, double[]> Mix, Dictionary<string, double>? Demand, string[]? Sites,
        Dictionary<string, double>[]? MonthlyDemand = null)
    {
        internal bool Valid()
        {
            if (Mix.Count == 0 || Mix.Values.Any(row => row.Length != 8 || row.Any(v => !double.IsFinite(v) || v < 0)))
                return false;
            if (Enumerable.Range(0, 8).Any(i => Math.Abs(Mix.Values.Sum(row => row[i]) - 1) > 1e-8))
                return false;
            if (Sites != null && (Sites.Length != 8 || Sites.Any(id => !Mix.ContainsKey(id))))
                return false;
            bool Shares(Dictionary<string, double> row) => row.Count == Mix.Count && row.Keys.All(Mix.ContainsKey) &&
                row.Values.All(v => double.IsFinite(v) && v >= 0) && Math.Abs(row.Values.Sum() - 1) < 1e-8;
            return (Demand == null || Shares(Demand)) &&
                (MonthlyDemand == null || MonthlyDemand.Length == 12 && MonthlyDemand.All(Shares));
        }
    }

    private sealed record EnergyAtlas(Corridor[] Lines, Terminal[] Terminals, Exchange[] Exchanges,
        Dictionary<string, double> NetImports, Dictionary<string, double> Refineries,
        Dictionary<int, HashSet<string>> Partners, HashSet<string> Islands, Dictionary<string, RegionalPower> Regional)
    {
        public static EnergyAtlas Load()
        {
            using var file = typeof(PowerMarket).Assembly.GetManifestResourceStream("energy-network-2000.json");
            var data = JsonSerializer.Deserialize<EnergyAtlas>(file!, JsonSerializerOptions.Web)!;
            if (data.Lines.Any(l => l.A == l.B || !double.IsFinite(l.Annual) || l.Annual <= 0 ||
                    l.Carrier is not (0 or 1 or 4) || l.DirectOnly && l.Carrier != 4 ||
                    l.Purchase is { } p && (l.Carrier != 4 || p.Months <= 0 ||
                        !double.IsFinite(p.Share) || p.Share <= 0 || p.Share > 1)) ||
                data.Exchanges.Any(e => e.Month is < 1 or > 12 || e.Volume < 0) || data.Regional.Values.Any(p => !p.Valid()))
                throw new InvalidDataException("Invalid energy network.");
            return data;
        }
    }

    private sealed record Route(string Supplier, string[] Via, int[] Legs, string Mode, string? Gateway = null, string? OriginPort = null);
    private Dictionary<string, List<EnergyContract>> OpeningPurchases(DateOnly month)
    {
        var contracts = new Dictionary<string, List<EnergyContract>>(StringComparer.Ordinal);
        foreach (var line in Atlas.Lines)
        {
            if (line.Purchase is not { } deal || line.Year > month.Year) continue;
            var (buyer, seller) = deal.ToB ? (line.B, line.A) : (line.A, line.B);
            if (!_scenario.EnergyOrigins.ContainsKey(buyer) || !_scenario.EnergyOrigins.ContainsKey(seller)) continue;
            if (!contracts.TryGetValue(buyer, out var orders)) contracts[buyer] = orders = [];
            orders.Add(new(4, seller, "grid", deal.Months, line.Annual * deal.Share / 12, .78));
        }
        return contracts;
    }

    private sealed class Link(EnergyLine line)
    {
        public EnergyLine Line = line;
        public double Remaining => Math.Max(0, Line.Capacity - Line.Used);
    }

    // Cache the shortest path per commissioning year and first leg,
    // keeping distinct direct and indirect alternatives for congested trunk lines.
    private void BuildPaths()
    {
        foreach (var k in new[] { 0, 1, 4 })
        {
            var graph = Atlas.Lines.Index().Where(x => x.Item.Carrier == k)
                .SelectMany(x => new[] { (x.Item.A, x.Item.B, x.Index), (x.Item.B, x.Item.A, x.Index) })
                .ToLookup(x => x.Item1);
            foreach (var buyer in _borders.Keys)
            {
                var paths = new List<Route>();
                var reached = new HashSet<(string, int, int)>();
                var queue = new Queue<(string At, string[] Nodes, int[] Legs)>();
                void Visit(string at, string[] nodes, int[] legs)
                {
                    if (legs.Length >= (k == 4 ? 3 : 6)) return;
                    foreach (var (_, next, index) in graph[at])
                    {
                        if (next == buyer || nodes.Contains(next)) continue;
                        // A local intertie can serve either endpoint, but its
                        // separate grid cannot carry power on to a third one.
                        var direct = Atlas.Lines[index].DirectOnly;
                        if (direct && legs.Length != 0) continue;
                        // The isolated Kirkenes supply cannot wheel Nordic power
                        // through Russia (or Russian output across the Nordic grid).
                        if (k == 4 && ((at, next) is ("NOR", "RUS") or ("RUS", "NOR")) &&
                            (legs.Length != 0 || buyer != "NOR")) continue;
                        if (k == 4 && legs.Length > 0 && at is "AND" or "LIE" or "LUX" or "MCO" or "SMR" or "VAT") continue;
                        var path = legs.Append(index).ToArray();
                        var year = path.Max(i => Atlas.Lines[i].Year);
                        if (!reached.Add((next, year, path[0]))) continue;
                        paths.Add(new(next, [.. nodes.Reverse()], path, k == 4 ? "grid" : "pipeline"));
                        if (!direct && (k != 4 || at != "NOR" || next != "RUS"))
                            queue.Enqueue((next, [.. nodes, next], path));
                    }
                }
                queue.Enqueue((buyer, [], []));
                while (queue.TryDequeue(out var state)) Visit(state.At, state.Nodes, state.Legs);
                _paths.Add((k, buyer), [.. paths]);
            }
        }
    }

    private static int Lead(int carrier) => carrier == 4 ? 24 : 36;
    private static double LineCost(int carrier, bool newBuild) =>
        (carrier == 4 ? 1.8 : .6) * (newBuild ? 2 : 1);

    private static Link ScheduleLine(Book a, Book b, EnergyLine line, double baseline, bool newBuild,
        Func<string, string, bool>? permitted)
    {
        var work = line.ConstructionMonths;
        var congestion = line.CongestedMonths;
        var expand = !newBuild && work == 0 && congestion >= 6 &&
            Math.Min(a.Finance, b.Finance) > .55 && line.Added < 2 * baseline;
        if ((work > 0 || expand) && permitted?.Invoke(a.Id, b.Id) != false)
        {
            if (expand)
            {
                work = Lead(line.Carrier);
                congestion = 0;
            }
            var cost = baseline * LineCost(line.Carrier, newBuild);
            if (Math.Min(a.Gdp, b.Gdp) * .006 >= cost && Math.Min(a.Finance, b.Finance) > .35)
            {
                cost *= Math.Min(1, work);
                a.Investment += cost;
                b.Investment += cost;
                a.Construction.Lines.Add((a.Id, b.Id, line.Carrier, cost, newBuild ? 0 : .2 * baseline));
            }
        }
        return new(line with { ConstructionMonths = work, CongestedMonths = congestion });
    }

    private Link?[] OpenNetwork(Dictionary<string, Book> books, DateOnly month, Func<string, string, bool>? permitted)
    {
        var network = new Link?[Atlas.Lines.Length];
        foreach (var (index, l) in Atlas.Lines.Index())
        {
            if (!books.TryGetValue(l.A, out var a) || !books.TryGetValue(l.B, out var b)) continue;
            var lead = Lead(l.Carrier);
            var untilOpening = (l.Year - month.Year) * 12 - month.Month + 1;
            if (untilOpening > lead) continue;
            var old = a.Old?.Lines?.FirstOrDefault(x => x.Carrier == l.Carrier && x.A == l.A && x.B == l.B);
            var baseline = l.Annual / 12;
            var extra = old?.Added ?? 0;
            var newBuild = untilOpening > 0 || old is { Capacity: 0 };
            var work = old?.ConstructionMonths ?? Math.Max(0, untilOpening);
            var congestion = old?.CongestedMonths ?? 0;
            // The final construction month is still offline.
            if (newBuild && work == 0 && untilOpening <= 0) newBuild = false;
            var line = new EnergyLine(l.Carrier, l.A, l.B, newBuild ? 0 : baseline + extra, 0, extra, work, congestion);
            network[index] = ScheduleLine(a, b, line, baseline, newBuild, permitted);
        }
        return network;
    }

    private static void SaveNetwork(Dictionary<string, Book> books, Link?[] network)
    {
        foreach (var link in network)
        {
            if (link == null) continue;
            var l = link.Line;
            var report = l with
            {
                CongestedMonths = l.Capacity > 0 && l.Used >= .85 * l.Capacity ? l.CongestedMonths + 1 : Math.Max(0, l.CongestedMonths - 1)
            };
            books[l.A].Lines.Add(report);
            books[l.B].Lines.Add(report);
        }
    }
}
