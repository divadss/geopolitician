using WorldSim.Core;

namespace WorldSim.Simulation;

// A small deterministic UCT tree over three weekly reserve decisions. Rollouts
// use the observer's estimates and never advance the live world or its RNG.
internal static class ReserveSearch
{
    private static readonly double[] Levels = [.25, .32, .4];
    private const int Weeks = 3;
    private const int Trials = 36;
    private static readonly int Nodes = Enumerable.Range(0, Weeks).Aggregate(1, (n, _) => 1 + Levels.Length * n);
    private static readonly uint[] Targets = Enumerable.Range(0, Trials * Weeks).Select(i =>
        RandomEventCalendar.Hash(FormattableString.Invariant($"reserve/{i / Weeks}/{i % Weeks}"))).ToArray();

    private struct Node
    {
        public int Visits;
        public double Reward;
    }

    private static int Select(ReadOnlySpan<Node> children, int visits)
    {
        // Each unvisited child gets one trial in the original level order.
        if (visits < children.Length) return visits;
        var log = Math.Log(visits);
        var choice = 0;
        var best = double.NegativeInfinity;
        for (var i = 0; i < children.Length; i++)
        {
            ref readonly var child = ref children[i];
            var score = child.Reward / child.Visits + .35 * Math.Sqrt(log / child.Visits);
            if (score > best) (choice, best) = (i, score);
        }
        return choice;
    }

    internal static double Choose(int seed, DateOnly date, string id, ReadOnlySpan<FrontOrder> orders, double availability)
    {
        if (orders.IsEmpty) throw new InvalidOperationException("Reserve planning requires at least one order.");
        var pressure = int.MinValue;
        long confidence = 0;
        foreach (var order in orders)
        {
            pressure = Math.Max(pressure, order.Pressure);
            confidence += order.Confidence;
        }
        var risk = pressure / 100d;
        var uncertainty = 1 - (double)confidence / orders.Length / 100d;
        var need = Math.Clamp(.46 + .15 * risk + .12 * availability + (orders.Length > 1 ? .07 : 0), 0, 1);
        var channel = RandomEventCalendar.Hash(id);
        // Breadth-first numbering fits all 40 nodes on the stack. No
        // mutable state survives the decision or is shared across plans.
        Span<Node> tree = stackalloc Node[Nodes];
        tree.Clear();
        for (int i = 0; i < Trials; i++)
        {
            var at = 0;
            double loss = 0, backlog = 0;
            for (int d = 0; d < Weeks; d++)
            {
                var first = at * Levels.Length + 1;
                var choice = Select(tree.Slice(first, Levels.Length), tree[at].Visits);
                at = first + choice;
                var surprise = RandomEventCalendar.Roll(seed, date, channel, Targets[i * Weeks + d]);
                var shortfall = Math.Max(0, need + backlog - (1 - Levels[choice]));
                var emergency = Math.Max(0, surprise * (.21 + .25 * uncertainty + .12 * risk) - Levels[choice]);
                backlog = .5 * shortfall + emergency;
                loss += (shortfall + 2.5 * emergency + .25 * Math.Abs(need - (1 - Levels[choice]))) / (1 + d);
            }
            while (true)
            {
                tree[at].Visits++;
                tree[at].Reward -= loss;
                if (at == 0) break;
                at = (at - 1) / Levels.Length;
            }
        }
        var winner = 0;
        for (int i = 1; i < Levels.Length; i++)
            if (tree[1 + i].Visits > tree[1 + winner].Visits) winner = i;
        return Levels[winner];
    }
}
