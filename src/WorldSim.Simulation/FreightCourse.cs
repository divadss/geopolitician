using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

// The map and the simulation use the same passage coordinates. A direct
// geodesic between the ports alone can cut a continent off a tanker route.
internal static class FreightCourse
{
    internal readonly record struct Point(double Longitude, double Latitude);
    private const double Radians = Math.PI / 180;
    private static readonly Dictionary<string, Point> Waypoints = ReadPassages();

    private static Dictionary<string, Point> ReadPassages()
    {
        using var chart = typeof(FreightCourse).Assembly.GetManifestResourceStream("sea-passages.json")!;
        var data = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, double[]>>(chart)!;
        return data.ToDictionary(p => p.Key, p => new Point(p.Value[0], p.Value[1]));
    }

    internal static bool IsCanal(Point point) => point == Waypoints["Panama"] || point == Waypoints["Suez"] || point == Waypoints["Kiel"];

    // A dock in the same grid square as the canal is connected to its
    // own side. Only the passage itself can be approached from both.
    internal static bool OppositeBank(Point dock, Point sea)
    {
        static bool Across(Point p, Point a, Point b) => Math.Floor(a.Longitude) == Math.Floor(p.Longitude) &&
            Math.Floor(a.Latitude) == Math.Floor(p.Latitude) && (a.Latitude < p.Latitude) != (b.Latitude < p.Latitude);
        return Across(Waypoints["Panama"], dock, sea) || Across(Waypoints["Suez"], dock, sea) || Across(Waypoints["Kiel"], dock, sea);
    }

    internal static double Distance(Point a, Point b)
    {
        var sinLat = Math.Sin((a.Latitude - b.Latitude) * Radians / 2);
        var sinLon = Math.Sin((a.Longitude - b.Longitude) * Radians / 2);
        var half = sinLat * sinLat + sinLon * sinLon * Math.Cos(a.Latitude * Radians) * Math.Cos(b.Latitude * Radians);
        return 12742 * Math.Asin(Math.Sqrt(Math.Clamp(half, 0, 1)));
    }

    // There is no compulsory latitude for the Pacific crossing. Keep a
    // guide only on routes which might cross Eurasia instead.
    private static bool OpenOcean(ImmutableArray<string> via, int i, Point from, Point end) =>
        via[i] == "Pacific" &&
        Math.Abs(from.Longitude - (i + 1 == via.Length ? end : Waypoints[via[i + 1]]).Longitude) > 220;

    // The points between two named passages do not change with the
    // cargo or the departure port. Keep those distances on the route.
    internal sealed class Track(ImmutableArray<string> via)
    {
        private readonly Point[] _points = [.. via.Select(name => Waypoints[name])];
        private readonly double[] _legs = [.. via.Zip(via.Skip(1),
            (a, b) => FreightChart.Sail(Waypoints[a], Waypoints[b]).Km)];

        internal double Length(Point from, Point end)
        {
            var distance = 0d;
            var adjacent = false;
            for (var i = 0; i < _points.Length; i++)
            {
                if (OpenOcean(via, i, from, end))
                {
                    adjacent = false;
                    continue;
                }
                distance += adjacent ? _legs[i - 1] : FreightChart.Sail(from, _points[i]).Km;
                from = _points[i];
                adjacent = true;
            }
            return distance + FreightChart.Sail(from, end).Km;
        }
    }

    internal static double Days(Point from, Point end, double minimum, Track? track, string traffic)
    {
        var distance = track?.Length(from, end) ?? FreightChart.Sail(from, end).Km;
        var knots = traffic switch { "industry" => 19, "lng" => 18, "food" => 17, "coal" => 14, _ => 15 };
        return Math.Max(minimum, 2 + distance / (knots * 1.852 * 24));
    }

    // Only needed if a booked passage shuts. Locate the ship on the
    // navigated arc, keeping a day each for loading and discharge.
    internal static (Point Position, int Passed) Locate(Point start, Point end, CargoBatch batch)
    {
        var via = batch.Via;
        var first = batch.Turn?.Passed ?? 0;
        var count = via.Length - first;
        Span<Point> points = count <= 16 ? stackalloc Point[count + 2] : new Point[count + 2];
        points[0] = batch.Turn is { } turn ? new(turn.Longitude, turn.Latitude) : start;
        points[^1] = end;
        for (var i = 0; i < count; i++)
        {
            var gate = first + i;
            if (OpenOcean(via, gate, points[i], end))
            {
                var to = gate + 1 == via.Length ? end : Waypoints[via[gate + 1]];
                points[i + 1] = FreightChart.Sail(points[i], to).Position(points[i], to, .5);
            }
            else points[i + 1] = Waypoints[via[gate]];
        }
        var distance = 0d;
        for (var i = 1; i < points.Length; i++) distance += FreightChart.Sail(points[i - 1], points[i]).Km;
        var left = distance * batch.SailingProgress();
        for (var i = 0; i + 1 < points.Length; i++)
        {
            var leg = FreightChart.Sail(points[i], points[i + 1]);
            if (left < leg.Km)
            {
                if (first + i < batch.Passed) return (points[batch.Passed - first], batch.Passed);
                return (leg.Position(points[i], points[i + 1], left / leg.Km), first + i);
            }
            left -= leg.Km;
        }
        return (end, via.Length);
    }

    // Great-circle interpolation also takes the short way across the date line.
    internal static Point Between(Point a, Point b, double fraction)
    {
        var angle = Distance(a, b) / 6371;
        if (angle < 1e-10) return a;
        var wa = Math.Sin((1 - fraction) * angle);
        var wb = Math.Sin(fraction * angle);
        var ax = wa * Math.Cos(a.Latitude * Radians);
        var bx = wb * Math.Cos(b.Latitude * Radians);
        var x = ax * Math.Cos(a.Longitude * Radians) + bx * Math.Cos(b.Longitude * Radians);
        var y = ax * Math.Sin(a.Longitude * Radians) + bx * Math.Sin(b.Longitude * Radians);
        var z = wa * Math.Sin(a.Latitude * Radians) + wb * Math.Sin(b.Latitude * Radians);
        return new(Math.Atan2(y, x) / Radians, Math.Atan2(z, Math.Sqrt(x * x + y * y)) / Radians);
    }
}
