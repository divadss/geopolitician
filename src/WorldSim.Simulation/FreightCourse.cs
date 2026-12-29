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
            (a, b) => Distance(Waypoints[a], Waypoints[b]))];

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
                distance += adjacent ? _legs[i - 1] : Distance(from, _points[i]);
                from = _points[i];
                adjacent = true;
            }
            return distance + Distance(from, end);
        }
    }

    internal static double Days(Point from, Point end, double minimum, Track? track, string traffic)
    {
        var distance = track?.Length(from, end) ?? Distance(from, end);
        var knots = traffic switch { "industry" => 19, "lng" => 18, "food" => 17, "coal" => 14, _ => 15 };
        return Math.Max(minimum, 2 + distance / (knots * 1.852 * 24));
    }

    // Only needed if a booked passage shuts. Locate the ship on the
    // navigated arc, keeping a day each for loading and discharge.
    internal static (Point Position, int Passed) Locate(Point start, Point end, CargoBatch batch)
    {
        var via = batch.Via;
        Span<Point> points = via.Length <= 16 ? stackalloc Point[via.Length + 2] : new Point[via.Length + 2];
        points[0] = start;
        points[^1] = end;
        for (var i = 0; i < via.Length; i++)
        {
            points[i + 1] = OpenOcean(via, i, points[i], end)
                ? Between(points[i], i + 1 == via.Length ? end : Waypoints[via[i + 1]], .5)
                : Waypoints[via[i]];
        }
        var distance = 0d;
        for (var i = 1; i < points.Length; i++) distance += Distance(points[i - 1], points[i]);
        var left = distance * Math.Clamp((batch.Sailed - 1) / Math.Max(1, batch.Days - 2), 0, 1);
        for (var i = 0; i + 1 < points.Length; i++)
        {
            var leg = Distance(points[i], points[i + 1]);
            if (left < leg)
            {
                if (i < batch.Passed) return (points[batch.Passed], batch.Passed);
                return (Between(points[i], points[i + 1], left / leg), i);
            }
            left -= leg;
        }
        return (end, via.Length);
    }

    // Great-circle interpolation also takes the short way across the date line.
    private static Point Between(Point a, Point b, double fraction)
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
