namespace WorldSim.Simulation;

// Arcs are paired consecutively. Adjacency lists preserve the insertion order
// used to break equal shortest paths, including reverse residual edges.
internal sealed class MinCostFlow(int count)
{
    internal readonly struct Arc(MinCostFlow flow, int index)
    {
        public double Sent => flow.edges[index ^ 1].Remaining;
        public double Remaining => flow.edges[index].Remaining;
    }

    private struct Edge(int to, int cost, double capacity)
    {
        internal readonly int To = to, Cost = cost;
        internal double Remaining = capacity;
        internal int Next = -1;
    }

    private readonly int[] head = new int[count], tail = new int[count];
    private Edge[] edges = new Edge[Math.Max(8, count * 2)];
    private int used;

    internal Arc Add(int from, int to, double capacity, int cost = 0)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(cost);
        if (used == edges.Length) Array.Resize(ref edges, checked(used * 2));
        int index = used;
        Append(from, new(to, cost, capacity));
        Append(to, new(from, -cost, 0));
        return new(this, index);
    }

    private void Append(int from, Edge edge)
    {
        if (head[from] == 0) head[from] = used + 1;
        else edges[tail[from]].Next = used;
        tail[from] = used;
        edges[used++] = edge;
    }

    [ThreadStatic] private static Workspace? scratch;
    private sealed class Workspace(int size)
    {
        internal readonly long[] Price = new long[size], Distance = new long[size];
        internal readonly int[] Previous = new int[size];
        internal readonly PriorityQueue<int, (long Cost, int Id)> Queue = new();
    }

    internal double Solve(int source, int sink, double limit = double.PositiveInfinity)
    {
        if (source == sink) return 0;
        var work = scratch;
        if (work == null || work.Price.Length < count)
        {
            work = new Workspace(count);
            if (count <= 16384) scratch = work;
        }
        var price = work.Price;
        var distance = work.Distance;
        var previous = work.Previous;
        Array.Clear(price, 0, count);
        var total = 0d;
        var queue = work.Queue;
        queue.Clear();
        while (limit - total > 1e-7)
        {
            Array.Fill(distance, long.MaxValue, 0, count);
            distance[source] = 0;
            queue.Enqueue(source, (0, source));
            while (queue.TryDequeue(out var here, out var key))
            {
                if (key.Cost != distance[here]) continue;
                for (int i = head[here] - 1; i >= 0; i = edges[i].Next)
                {
                    ref var edge = ref edges[i];
                    if (edge.Remaining <= 1e-7) continue;
                    var next = edge.To;
                    var cost = key.Cost + edge.Cost + price[here] - price[next];
                    if (cost >= distance[next]) continue;
                    previous[next] = i;
                    distance[next] = cost;
                    queue.Enqueue(next, (cost, next));
                }
            }
            if (distance[sink] == long.MaxValue) break;
            for (int i = 0; i < count; i++)
                if (distance[i] != long.MaxValue) price[i] += distance[i];
            var amount = limit - total;
            for (int v = sink; v != source; v = edges[previous[v] ^ 1].To)
                amount = Math.Min(amount, edges[previous[v]].Remaining);
            for (int v = sink; v != source; v = edges[previous[v] ^ 1].To)
            {
                edges[previous[v]].Remaining -= amount;
                edges[previous[v] ^ 1].Remaining += amount;
            }
            total += amount;
        }
        return total;
    }
}
