namespace WorldSim.Simulation;

// Successive shortest augmenting paths. Reverse arcs let an earlier assignment
// move to a second depot when another front has only one possible source.
internal sealed class MinCostFlow(int count)
{
    internal sealed class Arc(int to, int cost, double capacity)
    {
        public int To => to;
        public int Cost => cost;
        public double Remaining { get; set; } = capacity;
        public Arc Reverse { get; set; } = null!;
        public double Sent => Reverse.Remaining;
    }

    private readonly List<Arc>[] graph = Enumerable.Range(0, count).Select(_ => new List<Arc>()).ToArray();

    internal Arc Add(int from, int to, double capacity, int cost = 0)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(cost);
        var edge = new Arc(to, cost, capacity);
        var back = new Arc(from, -cost, 0) { Reverse = edge };
        edge.Reverse = back;
        graph[from].Add(edge);
        graph[to].Add(back);
        return edge;
    }

    internal double Solve(int source, int sink, double limit = double.PositiveInfinity)
    {
        if (source == sink) return 0;
        var price = new long[count];
        var distance = new long[count];
        var previous = new Arc[count];
        var total = 0d;
        var queue = new PriorityQueue<int, (long Cost, int Id)>();
        while (limit - total > 1e-7)
        {
            Array.Fill(distance, long.MaxValue);
            distance[source] = 0;
            queue.Enqueue(source, (0, source));
            while (queue.TryDequeue(out var here, out var key))
            {
                if (key.Cost != distance[here]) continue;
                foreach (var edge in graph[here])
                {
                    if (edge.Remaining <= 1e-7) continue;
                    var next = edge.To;
                    var cost = key.Cost + edge.Cost + price[here] - price[next];
                    if (cost >= distance[next]) continue;
                    previous[next] = edge;
                    distance[next] = cost;
                    queue.Enqueue(next, (cost, next));
                }
            }
            if (distance[sink] == long.MaxValue) break;
            for (int i = 0; i < count; i++)
                if (distance[i] != long.MaxValue) price[i] += distance[i];
            var amount = limit - total;
            for (int v = sink; v != source; v = previous[v].Reverse.To)
                amount = Math.Min(amount, previous[v].Remaining);
            for (int v = sink; v != source; v = previous[v].Reverse.To)
            {
                previous[v].Remaining -= amount;
                previous[v].Reverse.Remaining += amount;
            }
            total += amount;
        }
        return total;
    }
}
