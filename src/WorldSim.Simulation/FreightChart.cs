using System.Collections.Concurrent;
using static WorldSim.Simulation.FreightCourse;

namespace WorldSim.Simulation;

// Resolve the coastline *between* booked passages. A canal can end a leg
// but is never a shortcut on another leg. The atlas uses a finer chart.
internal static class FreightChart
{
    private const int Width = 360, Height = 140, South = -62, Count = Width * Height;
    private static readonly bool[] Water = ReadChart();
    private static readonly double[] Cosine = [.. Enumerable.Range(0, Height)
        .Select(y => Math.Cos((y + South + .5) * Math.PI / 180))];
    private static readonly ConcurrentDictionary<(Point, Point), Leg> Routes = new();
    private static readonly Queue<(Point, Point)> Oldest = new();
    private static readonly Search Navigator = new();

    internal sealed record Leg(double Km, Point[] Turns)
    {
        internal Point Position(Point from, Point to, double ratio)
        {
            var left = Km * ratio;
            var reverse = Reverse(from, to);
            for (var i = 0; i < Turns.Length; i++)
            {
                var next = Turns[reverse ? Turns.Length - i - 1 : i];
                var leg = Distance(from, next);
                if (left < leg) return Between(from, next, left / leg);
                left -= leg;
                from = next;
            }
            var last = Distance(from, to);
            return last > 0 ? Between(from, to, Math.Min(1, left / last)) : to;
        }
    }

    private static bool Reverse(Point a, Point b) => a.Longitude > b.Longitude ||
        a.Longitude == b.Longitude && a.Latitude > b.Latitude;

    // Only immutable geography is cached. Both directions use the same
    // turns. A bounded cache is shared by worlds, the search space is
    // reused on misses. Freight demand, delay and fees are never cached.
    internal static Leg Sail(Point a, Point b)
    {
        if (Reverse(a, b)) (a, b) = (b, a);
        var key = (a, b);
        if (Routes.TryGetValue(key, out var saved)) return saved;
        lock (Navigator)
        {
            if (Routes.TryGetValue(key, out saved)) return saved;
            if (Oldest.Count >= 32768) Routes.TryRemove(Oldest.Dequeue(), out _);
            var leg = Navigator.Chart(a, b);
            Oldest.Enqueue(key);
            return Routes[key] = leg;
        }
    }

    private static int Cell(int x, int y) => y * Width + (x + Width) % Width;
    private static int Delta(int a, int b) => (b % Width - a % Width + 540) % Width - 180;
    private static Point Center(int cell) => new(cell % Width - 179.5, cell / Width + South + .5);

    private static bool[] ReadChart()
    {
        using var chart = typeof(FreightChart).Assembly.GetManifestResourceStream("sea-coasts.txt")!;
        using var reader = new StreamReader(chart);
        var water = new bool[Count];
        for (var y = Height - 1; y >= 0; y--)
        {
            var line = reader.ReadLine()!;
            for (var x = 0; x < Width; x++) water[y * Width + x] = line[x] == '.';
        }
        return water;
    }

    private static int Approach(Point p)
    {
        var x = (int)Math.Floor(p.Longitude + 180);
        var y = Math.Clamp((int)Math.Floor(p.Latitude) - South, 0, Height - 1);
        var cell = Cell(x, y);
        if (Water[cell] || IsCanal(p)) return cell;
        var nearest = cell;
        var best = double.PositiveInfinity;
        for (var dy = -3; dy <= 3; dy++)
        {
            if (y + dy is < 0 or >= Height) continue;
            for (var dx = -3; dx <= 3; dx++)
            {
                var other = Cell(x + dx, y + dy);
                if (!Water[other]) continue;
                var point = Center(other);
                if (OppositeBank(p, point)) continue;
                var km = Distance(p, point);
                if (km < best) (nearest, best) = (other, km);
            }
        }
        return nearest;
    }

    private sealed class Search
    {
        private readonly int[] _seen = new int[Count], _parent = new int[Count];
        private readonly double[] _cost = new double[Count];
        private readonly PriorityQueue<int, double> _queue = new();
        private readonly List<int> _path = [];
        private int _generation;

        internal Leg Chart(Point from, Point to)
        {
            var start = Approach(from);
            var end = Approach(to);
            if (Clear(start, end) || !Find(start, end)) return new(Distance(from, to), []);
            _path.Clear();
            for (var p = end; p != start; p = _parent[p]) _path.Add(p);
            _path.Add(start);
            // Collapse stair steps between successive visible turns.
            List<Point> turns = [];
            var km = 0d;
            for (var i = _path.Count - 1; i > 0;)
            {
                var next = i - 1;
                while (next > 0 && Clear(_path[i], _path[next - 1])) next--;
                if (next == 0) break;
                var turn = Center(_path[next]);
                turns.Add(turn);
                km += Distance(from, turn);
                from = turn;
                i = next;
            }
            return new(km + Distance(from, to), [.. turns]);
        }

        private static bool Clear(int a, int b)
        {
            var x = a % Width;
            var y = a / Width;
            var dx = Delta(a, b);
            var dy = b / Width - y;
            var n = Math.Max(Math.Abs(dx), Math.Abs(dy));
            for (var step = 1; step < n; step++)
            {
                var t = (double)step / n;
                if (!Water[Cell(x + (int)Math.Round(dx * t), y + (int)Math.Round(dy * t))]) return false;
            }
            return true;
        }

        private bool Find(int start, int end)
        {
            _queue.Clear();
            _generation++;
            _seen[start] = _generation;
            _cost[start] = 0;
            _queue.Enqueue(start, 0);
            var last = end / Width;
            while (_queue.TryDequeue(out var a, out _))
            {
                if (a == end) return true;
                if (_seen[a] == -_generation) continue;
                _seen[a] = -_generation;
                var x = a % Width;
                var y = a / Width;
                var east = Cosine[y];
                var diagonal = Math.Sqrt(1 + east * east);
                for (var v = -1; v <= 1; v++)
                {
                    if (y + v is < 0 or >= Height) continue;
                    for (var u = -1; u <= 1; u++)
                    {
                        var b = Cell(x + u, y + v);
                        if (_seen[b] == -_generation || !Water[b] && b != end) continue;
                        var cost = _cost[a] + (v == 0 ? east : u == 0 ? 1 : diagonal);
                        if (_seen[b] == _generation && cost >= _cost[b]) continue;
                        _seen[b] = _generation;
                        _parent[b] = a;
                        _cost[b] = cost;
                        var dx = Delta(b, end) * Cosine[(y + v + last) / 2];
                        var dy = last - y - v;
                        _queue.Enqueue(b, cost + 1.15 * Math.Sqrt(dx * dx + dy * dy));
                    }
                }
            }
            return false;
        }
    }
}
