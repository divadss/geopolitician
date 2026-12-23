namespace WorldSim.Simulation;

// Reverse shortest paths shared by columns of identical mobility. D* Lite
// with h = 0 lets the starting column change without invalidating the field.
// Only endpoints of changed links and their affected predecessors are repaired.
internal sealed class MarchField
{
    private readonly int goal;
    private readonly Func<int, int[]> adjacent;
    private readonly Func<int, int, double> cost;
    private readonly Dictionary<int, double> g = new(), rhs = new();
    private readonly List<int> path = [];
    private readonly PriorityQueue<int, (double Key, int Region)> queue = new();

    internal MarchField(int destination, Func<int, int[]> neighbours,
        Func<int, int, double> weight)
    {
        (goal, adjacent, cost) = (destination, neighbours, weight);
        Update(goal);
    }

    private double G(int r) => g.GetValueOrDefault(r, double.PositiveInfinity);
    private double Rhs(int r) => rhs.GetValueOrDefault(r, double.PositiveInfinity);

    private void Update(int r)
    {
        var next = r == goal ? 0 : double.PositiveInfinity;
        if (r != goal)
            foreach (var n in adjacent(r))
                if (double.IsFinite(G(n))) next = Math.Min(next, G(n) + cost(r, n));
        rhs[r] = next;
        if (G(r) != next) queue.Enqueue(r, (Math.Min(G(r), next), r));
    }

    internal void Changed(int region)
    {
        if (!rhs.ContainsKey(region)) return;
        Update(region);
        foreach (var n in adjacent(region)) Update(n);
    }

    internal int[]? Path(int from)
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
        path.Clear();
        path.Add(from);
        while (from != goal)
        {
            int? step = null;
            var best = double.PositiveInfinity;
            foreach (var n in adjacent(from))
            {
                if (G(n) >= G(from)) continue;
                var score = cost(from, n) + G(n);
                if (score < best || score == best && n < step)
                    (step, best) = (n, score);
            }
            if (step == null) return null;
            path.Add(step.Value);
            from = step.Value;
        }
        return [.. path];
    }
}
