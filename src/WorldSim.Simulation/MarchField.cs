using WorldSim.Core;

namespace WorldSim.Simulation;

// Reverse shortest paths shared by columns of identical mobility. D* Lite
// with h = 0 lets the starting column change without invalidating the field.
// Only endpoints of changed links and their affected predecessors are repaired.
internal sealed class MarchField
{
    private readonly string goal;
    private readonly Func<string, IEnumerable<string>> adjacent;
    private readonly Func<string, string, double> cost;
    private readonly Dictionary<string, double> g = new(), rhs = new();
    private readonly PriorityQueue<string, (double Key, string Region)> queue =
        new(Comparer<(double Key, string Region)>.Create((a, b) =>
            a.Key != b.Key ? a.Key.CompareTo(b.Key) : string.CompareOrdinal(a.Region, b.Region)));

    internal MarchField(string destination, Func<string, IEnumerable<string>> neighbours,
        Func<string, string, double> weight)
    {
        (goal, adjacent, cost) = (destination, neighbours, weight);
        Update(goal);
    }

    private double G(string r) => g.GetValueOrDefault(r, double.PositiveInfinity);
    private double Rhs(string r) => rhs.GetValueOrDefault(r, double.PositiveInfinity);

    private void Update(string r)
    {
        var next = r == goal ? 0 : double.PositiveInfinity;
        if (r != goal)
            foreach (var n in adjacent(r))
                if (double.IsFinite(G(n))) next = Math.Min(next, G(n) + cost(r, n));
        rhs[r] = next;
        if (G(r) != next) queue.Enqueue(r, (Math.Min(G(r), next), r));
    }

    internal void Changed(string region)
    {
        Update(region);
        foreach (var n in adjacent(region)) Update(n);
    }

    internal string[]? Path(string from)
    {
        while (queue.TryPeek(out var r, out var key) &&
            (key.Key < Math.Min(G(from), Rhs(from)) || G(from) != Rhs(from)))
        {
            queue.Dequeue();
            if (G(r) == Rhs(r) || key.Key != Math.Min(G(r), Rhs(r))) continue;
            if (G(r) > Rhs(r)) g[r] = Rhs(r);
            else
            {
                g[r] = double.PositiveInfinity;
                Update(r);
            }
            foreach (var n in adjacent(r)) Update(n);
        }
        if (!double.IsFinite(G(from))) return null;
        var path = new List<string> { from };
        while (from != goal)
        {
            string? step = null;
            var best = double.PositiveInfinity;
            foreach (var n in adjacent(from))
            {
                if (G(n) >= G(from)) continue;
                var score = cost(from, n) + G(n);
                if (score < best || score == best && string.CompareOrdinal(n, step) < 0)
                    (step, best) = (n, score);
            }
            if (step == null) return null;
            path.Add(step);
            from = step;
        }
        return [.. path];
    }
}
