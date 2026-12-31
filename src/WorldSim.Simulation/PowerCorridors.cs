using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class PowerMarket
{
    // Discover adjacent operators once for this division of the map. A short
    // submarine link needs two commercial ports facing the same sea sector.
    private readonly record struct Crossing(string A, string B, bool Maritime);
    private readonly record struct Tender(Crossing Pair, int Carrier, double Capacity, double Return);
    private readonly Crossing[] _crossings = [];
    private readonly HashSet<(int, string, string)> _openingLines = [];
    private readonly Dictionary<(int, string, string), double> _legacyTargets = [];

    private static (int, string, string) Endpoints(int carrier, string a, string b) =>
        string.CompareOrdinal(a, b) < 0 ? (carrier, a, b) : (carrier, b, a);

    private Crossing[] Crossings(Scenario scenario, Dictionary<string, string> owners)
    {
        var pairs = new Dictionary<(string, string), Crossing>();
        foreach (var (a, neighbors) in _borders)
            foreach (var b in neighbors)
                if (string.CompareOrdinal(a, b) < 0)
                    pairs[(a, b)] = new(a, b, false);
        var coast = new NavalGeography(scenario.Security?.FormationNetwork);
        var ports = (scenario.CivilTransport?.Terminals ?? [])
            .Where(t => SuitablePort(t) && owners.ContainsKey(t.RegionId))
            .SelectMany(t => coast.Exits(t.RegionId).Select(e => (e.Id, Owner: owners[t.RegionId],
                Position: new FreightCourse.Point(t.Longitude, t.Latitude)))).ToLookup(t => t.Id);
        foreach (var group in ports)
            foreach (var a in group)
                foreach (var b in group)
                {
                    if (string.CompareOrdinal(a.Owner, b.Owner) >= 0 || pairs.ContainsKey((a.Owner, b.Owner))) continue;
                    if (FreightCourse.Distance(a.Position, b.Position) <= 1200)
                        pairs.Add((a.Owner, b.Owner), new(a.Owner, b.Owner, true));
                }
        return [.. pairs.Values];
    }

    // Only the buyer's missing load or established indirect purchases can
    // justify a line. An exporter cannot pledge demand at home or a third
    // country's deliveries. Fuel reserves must sustain ten years of output.
    internal static double CorridorOrder(int carrier, string seller, PowerAccount source, PowerAccount buyer)
    {
        var committed = 0d;
        foreach (var flow in buyer.Purchases)
            if (flow.Carrier == carrier && flow.Supplier == seller && flow.ContractMonths > 0)
                committed += flow.Volume;
        if (carrier == 4)
        {
            if (source.History.Length < 12 || buyer.History.Length < 12) return 0;
            static double Balance(PowerAccount b)
            {
                var net = 0d;
                foreach (var p in b.History.AsSpan(^12..)) net += p.Generation - p.Demand;
                return net / 12;
            }
            var need = Math.Min(Math.Max(0, -Balance(buyer)), buyer.Unserved + committed);
            var offer = Math.Min(Math.Max(0, Balance(source)), source.Spill + committed);
            return .8 * Math.Min(need, offer);
        }
        var a = source.Fuels[carrier];
        var b = buyer.Fuels[carrier];
        var capacity = Math.Min(a.Capacity, a.Deposit / 120);
        var spare = capacity - 1.1 * a.Demand - Math.Max(0, a.Exports - committed);
        var deficit = Math.Min(b.Demand - b.Production, b.Demand - b.Used + committed);
        return .8 * Math.Max(0, Math.Min(spare, deficit));
    }

    private Link?[] DevelopCorridors(Dictionary<string, Book> books, Link?[] network, DateOnly month,
        Func<string, string, bool> permitted)
    {
        // Registered lines are part of the save, including paid work on
        // earlier versions. Each line is mirrored in both national accounts.
        List<Link>? additional = null;
        var review = month.Month == _scenario.Start.Month && month >= _scenario.Start.AddYears(1);
        var occupied = review ? new HashSet<string>(StringComparer.Ordinal) : null;
        var existing = review ? new HashSet<(int, string, string)>(_openingLines) : null;
        void Include(Book a, Book b, EnergyLine line)
        {
            var key = Endpoints(line.Carrier, a.Id, b.Id);
            var baseline = line.Capacity > 0 ? line.Capacity - line.Added : line.PendingCapacity;
            if (baseline <= 0)
            {
                // Older saves recorded the unfinished line and remaining
                // months but kept its design capacity in the catalogue.
                baseline = _legacyTargets.GetValueOrDefault(key);
                if (baseline <= 0) return;
                line = line with { PendingCapacity = baseline };
            }
            if (line.Capacity == 0 && line.ConstructionMonths == 0)
                line = line with { Capacity = baseline, PendingCapacity = 0 };
            var link = ScheduleLine(a, b, line, baseline, line.Capacity == 0, permitted);
            additional ??= [];
            var index = network.Length + additional.Count;
            additional.Add(link);
            existing?.Add(key);
            if (line.Capacity <= 0)
            {
                occupied?.Add(a.Id);
                occupied?.Add(b.Id);
                return;
            }
            var mode = line.Carrier == 4 ? "grid" : "pipeline";
            (a.DirectRoutes ??= []).Add((line.Carrier, new(b.Id, [], [index], mode)));
            (b.DirectRoutes ??= []).Add((line.Carrier, new(a.Id, [], [index], mode)));
        }

        foreach (var a in books.Values)
            foreach (var line in a.Old?.Lines ?? [])
                if (line.A == a.Id && !_openingLines.Contains(Endpoints(line.Carrier, a.Id, line.B)) &&
                    books.TryGetValue(line.B, out var b))
                    Include(a, b, line with { Used = 0 });

        if (review)
        {
            var tenders = new List<Tender>();
            foreach (var pair in _crossings)
            {
                if (occupied!.Contains(pair.A) || occupied.Contains(pair.B) ||
                    !books.TryGetValue(pair.A, out var a) || !books.TryGetValue(pair.B, out var b) ||
                    a.Old is not { History.Length: >= 12 } first || b.Old is not { History.Length: >= 12 } second ||
                    Math.Min(a.Finance, b.Finance) < .55 || !permitted(pair.A, pair.B)) continue;
                foreach (var k in (ReadOnlySpan<int>)[0, 1, 4])
                {
                    if (existing!.Contains((k, pair.A, pair.B))) continue;
                    var size = Math.Max(CorridorOrder(k, a.Id, first, second), CorridorOrder(k, b.Id, second, first));
                    var unit = LineCost(k, true);
                    size = Math.Min(size, .004 * Math.Min(a.Gdp, b.Gdp) / unit);
                    if (size < (k == 4 ? .02 : .15) * (pair.Maritime ? 3 : 1)) continue;
                    var value = size * UnitPrice[k] / (unit * (pair.Maritime ? 2 : 1));
                    tenders.Add(new(pair, k, size, value));
                }
            }
            // One unfinished corridor per operator. Rank all bids before
            // awarding any of them to avoid map iteration order deciding.
            foreach (var offer in tenders.OrderByDescending(t => t.Return)
                .ThenBy(t => t.Pair.A, StringComparer.Ordinal).ThenBy(t => t.Pair.B, StringComparer.Ordinal))
            {
                var (a, b, _) = offer.Pair;
                if (occupied!.Contains(a) || occupied.Contains(b)) continue;
                Include(books[a], books[b], new(offer.Carrier, a, b, 0, 0, ConstructionMonths: Lead(offer.Carrier))
                {
                    PendingCapacity = offer.Capacity
                });
            }
        }
        if (additional != null)
        {
            var first = network.Length;
            Array.Resize(ref network, first + additional.Count);
            for (var i = 0; i < additional.Count; i++) network[first + i] = additional[i];
        }
        return network;
    }
}
