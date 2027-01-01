using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class SeaPassages
{
    // One canal unit is 20,000 tonnes. Fuel orders are in TWh and
    // prices in millions of USD/TWh. Do not turn a price rise into cargo.
    private readonly record struct Hull(double Draft, double Beam, double Weight);
    internal static double LoadFactor(string? traffic, double price) => traffic switch
    {
        "oil" or "crude" => 500 / (11.63 * (price > 0 ? price : 17)),
        "products" => 500 / (11.9 * (price > 0 ? price : 24)),
        "lng" => 500 / (13.9 * (price > 0 ? price : 11)),
        "coal" => 500 / (6.7 * (price > 0 ? price : 6)),
        "food" => 1.4,
        "industry" => .65,
        _ => 1
    };

    private static Hull Vessel(string? traffic, Basin from, Basin to, Voyage? trip = null)
    {
        var weight = LoadFactor(traffic, trip?.UnitPrice ?? 0);

        return traffic switch
        {
            "oil" or "crude" when LargeTanker(from, to, trip) => new(19.5, 60, weight),
            "oil" or "crude" => new(14.5, 44, weight),
            "lng" => new(11.5, 43, weight),
            "coal" => new(13, 36, weight),
            "food" => new(9.2, 28, weight),
            "industry" when Regional(from, to, trip) => new(8.5, 25, weight),
            "industry" => new(11.8, 32, weight),
            _ => new(8, 22, weight)
        };
    }

    // Retain the original ports when rebooking. A short straight line
    // across an isthmus can hide a long voyage to the locks and back.
    private static bool Regional(Basin from, Basin to, Voyage? trip)
    {
        if (trip is not { } leg)
            return from is Basin.Baltic or Basin.NorthSea && to is Basin.Baltic or Basin.NorthSea;
        var origin = leg.Origin ?? leg.From;
        // Roughly ten sailing days at 14–15 knots. The straight-line
        // lower bound avoids chart lookups for distant ports.
        const double regionalKm = 6500;
        if (FreightCourse.Distance(origin, leg.To) > regionalKm) return false;
        var start = leg.Origin.HasValue ? Area(origin.Longitude, origin.Latitude) : from;
        var paths = Routes[(start, to)];
        return paths.Length > 0 && paths[0].Track.Length(origin, leg.To) <= regionalKm;
    }

    // Deep ocean tanker services need a navigable year-round itinerary.
    // Where every exit is shallow, the market uses conventional tankers.
    private static bool LargeTanker(Basin from, Basin to, Voyage? trip)
    {
        if (trip is not { } leg) return false;
        var origin = leg.Origin ?? leg.From;
        var start = leg.Origin.HasValue ? Area(origin.Longitude, origin.Latitude) : from;
        return DeepWater.Pairs.Contains((start, to)) &&
            Routes[(start, to)][0].Track.Length(origin, leg.To) >= 8500;
    }

    private static class DeepWater
    {
        internal static readonly HashSet<(Basin, Basin)> Pairs = [.. Routes.Where(pair =>
            pair.Value.Any(route => !route.Seasonal && route.Via.All(name =>
                !Channels.TryGetValue(name, out var c) || c.Draft >= 19.5 && c.Beam >= 60))).Select(pair => pair.Key)];
    }

    private static bool Fits(ChannelStatus c, Hull vessel) => c.Draft >= vessel.Draft && c.Beam >= vessel.Beam;
    private static bool Denied(ChannelStatus c, string? seller, string? buyer) =>
        c.TradeBans.Length > 0 && (seller != null && c.TradeBans.Contains(seller) || buyer != null && c.TradeBans.Contains(buyer));

    internal readonly record struct Access(double Fraction, double Delay, string? Via, double Toll);

    // Price discovery, mineral access and fleet planning read the same alternative
    // paths without charging cargo a second time. Only Book consumes space.
    internal static Access Quote(Basin from, Basin to, string seller, string buyer,
        IReadOnlyDictionary<string, PassageReport>? reports, IReadOnlyDictionary<string, NavalGate>? naval = null)
    {
        var paths = Routes[(from, to)];
        if (paths.Length == 0) return default;
        if (from == to || reports == null && naval == null) return new(1, 0, null, 0);
        var best = double.PositiveInfinity;
        Access selected = default;
        var vessel = Vessel("industry", from, to);
        foreach (var route in paths)
        {
            if (route.Days >= best) continue;
            var days = route.Days;
            var fraction = 1d;
            var toll = 0d;
            string? bottleneck = null;
            foreach (var name in route.Via)
            {
                if (naval != null)
                {
                    if (!naval.TryGetValue(name, out var gate)) continue;
                    if (gate.Loss >= 1 || gate.Denied.Contains(seller)) { fraction = 0; break; }
                    days += 6 * gate.Loss;
                    continue;
                }
                if (!reports!.TryGetValue(name, out var p)) continue;
                if (p.Available <= 0 || p.Channel is { } c && (!Fits(c, vessel) || Denied(c, seller, buyer)))
                {
                    fraction = 0;
                    break;
                }
                if (p.RestrictedShare > .01) bottleneck ??= name;
                fraction = Math.Min(fraction, 1 - p.RestrictedShare);
                days += p.WaitDays;
                toll += p.Channel?.Fee ?? Links[PassageIndex[name]].Fee;
            }
            if (fraction <= 0 || days + 10 * toll >= best) continue;
            best = days + 10 * toll;
            selected = new(fraction, Math.Max(0, days - paths[0].Days),
                bottleneck ?? (route == paths[0] ? null : route.Via.FirstOrDefault(n => !paths[0].Via.Contains(n))), toll / 10);
        }
        return selected;
    }

    internal static double Sailing(Scenario scenario, FormationRoutes routes, SecurityState? state, string? actor,
        string origin, string coast)
    {
        var distance = routes.SailingDistance(origin, coast);
        if (actor == null || state?.NavalGates is not { Count: > 0 } gates) return distance;
        var regions = ScenarioIndex.For(scenario).Regions;
        if (!regions.TryGetValue(origin, out var a) || !regions.TryGetValue(coast, out var b)) return distance;
        var path = Quote(Area(a.Longitude, a.Latitude), Area(b.Longitude, b.Latitude), actor, actor, null, gates);
        return path.Fraction == 0 ? double.PositiveInfinity : distance + 650 * path.Delay;
    }
}
