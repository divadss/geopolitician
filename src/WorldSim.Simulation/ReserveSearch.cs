using WorldSim.Core;

namespace WorldSim.Simulation;

// A small deterministic UCT tree over three weekly reserve decisions. Rollouts
// use the observer's estimates and never advance the live world or its RNG.
internal static class ReserveSearch
{
    private static readonly double[] Levels = [.25, .32, .4];
    private sealed class Node
    {
        public int Visits;
        public double Reward;
        public Node?[] Children { get; } = new Node?[Levels.Length];
        public int Select()
        {
            var choice = 0;
            var best = double.NegativeInfinity;
            for (var i = 0; i < Children.Length; i++)
            {
                if (Children[i] is not { } child) return i;
                var score = child.Reward / child.Visits + .35 * Math.Sqrt(Math.Log(Visits) / child.Visits);
                if (score > best) (choice, best) = (i, score);
            }
            return choice;
        }
    }

    internal static double Choose(int seed, DateOnly date, string id, FrontOrder[] orders, double availability)
    {
        var risk = orders.Max(o => o.Pressure) / 100d;
        var uncertainty = 1 - orders.Average(o => o.Confidence) / 100d;
        var need = Math.Clamp(.46 + .15 * risk + .12 * availability + (orders.Length > 1 ? .07 : 0), 0, 1);
        var root = new Node();
        var path = new Node[4];
        path[0] = root;
        for (int i = 0; i < 36; i++)
        {
            double loss = 0, backlog = 0;
            for (int d = 0; d < 3; d++)
            {
                var parent = path[d];
                int choice = parent.Select();
                path[d + 1] = parent.Children[choice] ??= new();
                var surprise = RandomEventCalendar.Sample(seed, date, id, FormattableString.Invariant($"reserve/{i}/{d}"));
                var shortfall = Math.Max(0, need + backlog - (1 - Levels[choice]));
                var emergency = Math.Max(0, surprise * (.21 + .25 * uncertainty + .12 * risk) - Levels[choice]);
                backlog = .5 * shortfall + emergency;
                loss += (shortfall + 2.5 * emergency + .25 * Math.Abs(need - (1 - Levels[choice]))) / (1 + d);
            }
            foreach (var node in path)
            {
                node.Visits++;
                node.Reward -= loss;
            }
        }
        return Levels[Array.FindIndex(root.Children, n => n!.Visits == root.Children.Max(c => c!.Visits))];
    }
}
