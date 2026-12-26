namespace WorldSim.Simulation;

// Reverse shortest paths shared by columns of identical mobility. D* Lite
// with h = 0 lets the starting column change without invalidating the field.
// Only endpoints of changed links and their affected predecessors are repaired.
internal sealed class MarchField
{
    private readonly int goal;
    private readonly Func<int, int[]> adjacent;
    private readonly Func<int, int, double> cost;
    // Region ids are dense globally but a single border search typically
    // touches only a few pages. Unseen entries have infinite cost.
    private const int Shift = 5, Page = 1 << Shift;
    private struct Vertex
    {
        internal double G, Rhs;
        internal bool Seen;
    }
    private Vertex[]?[] pages = new Vertex[4][];
    private Vertex[]? Read(int id) => id >> Shift < pages.Length ? pages[id >> Shift] : null;
    private ref Vertex Write(int id)
    {
        var index = id >> Shift;
        if (index >= pages.Length) Array.Resize(ref pages, Math.Max(index + 1, pages.Length * 2));
        if (pages[index] == null)
        {
            var block = new Vertex[Page];
            Array.Fill(block, new Vertex { G = double.PositiveInfinity, Rhs = double.PositiveInfinity });
            pages[index] = block;
        }
        pages[index]![id & (Page - 1)].Seen = true;
        return ref pages[index]![id & (Page - 1)];
    }
    private readonly List<int> path = [];
    private readonly PriorityQueue<int, (double Key, int Region)> queue = new();

    internal MarchField(int destination, Func<int, int[]> neighbours,
        Func<int, int, double> weight)
    {
        (goal, adjacent, cost) = (destination, neighbours, weight);
        Update(goal);
    }

    private double G(int r) => Read(r)?[r & (Page - 1)].G ?? double.PositiveInfinity;
    private double Rhs(int r) => Read(r)?[r & (Page - 1)].Rhs ?? double.PositiveInfinity;

    private void Update(int r)
    {
        var next = r == goal ? 0 : double.PositiveInfinity;
        if (r != goal)
            foreach (var n in adjacent(r))
                if (double.IsFinite(G(n))) next = Math.Min(next, G(n) + cost(r, n));
        Write(r).Rhs = next;
        if (G(r) != next) queue.Enqueue(r, (Math.Min(G(r), next), r));
    }

    // Ground links have two directions, possibly with different costs.
    // When one successor improves, only its incoming edge can lower each
    // neighbour's minimum. Increases and closures still need the full scan.
    private void Relax(int region, int successor, double distance)
    {
        if (region == goal) return;
        ref var vertex = ref Write(region);
        if (distance >= vertex.Rhs) return;
        var candidate = distance + cost(region, successor);
        if (candidate >= vertex.Rhs) return;
        vertex.Rhs = candidate;
        if (vertex.G != candidate) queue.Enqueue(region, (Math.Min(vertex.G, candidate), region));
    }

    internal bool Seen(int region) => Read(region)?[region & (Page - 1)].Seen == true;

    internal void Changed(int region)
    {
        if (!Seen(region)) return;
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
            if (G(r) > Rhs(r))
            {
                var distance = Write(r).G = Rhs(r);
                foreach (var n in adjacent(r)) Relax(n, r, distance);
            }
            else
            {
                Write(r).G = double.PositiveInfinity;
                Update(r);
                foreach (var n in adjacent(r)) Update(n);
            }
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
