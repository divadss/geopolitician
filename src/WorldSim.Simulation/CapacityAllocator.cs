using System.Buffers;

namespace WorldSim.Simulation;

internal readonly record struct CapacitatedLink(int From, int To, double Capacity);

internal static class CapacityAllocator
{
    public const double QuantityTolerance = 1e-10;

    public static double[] Allocate(CapacitatedLink[] routes, double[] offers, double[] needs, double[] received, double[] sent)
    {
        if (routes.Length == 0) return [];
        var proposals = ArrayPool<(int Index, double Amount)>.Shared.Rent(routes.Length);
        try
        {
            return Allocate(routes, offers, needs, received, sent, proposals);
        }
        finally
        {
            ArrayPool<(int Index, double Amount)>.Shared.Return(proposals);
        }
    }

    private static double[] Allocate(CapacitatedLink[] routes, double[] offers, double[] needs, double[] received,
        double[] sent, (int Index, double Amount)[] proposals)
    {
        var flows = new double[routes.Length];
        var byOrigin = new double[offers.Length];
        var byDestination = new double[needs.Length];
        var remaining = routes.Length;
        var firstRound = true;

        // Supply, demand and unused capacity only decrease within this call. Compact the
        // proposals in route order to preserve simultaneous sharing and floating-point sums.
        while (true)
        {
            Array.Clear(byOrigin);
            Array.Clear(byDestination);
            var count = 0;
            for (var i = 0; i < remaining; i++)
            {
                var index = firstRound ? i : proposals[i].Index;
                var route = routes[index];
                if (!(offers[route.From] > QuantityTolerance)) continue;
                var amount = Math.Min(needs[route.To], route.Capacity - flows[index]);
                if (!(amount > QuantityTolerance)) continue;
                proposals[count++] = (index, amount);
                byOrigin[route.From] += amount;
            }
            if (count == 0) return flows;
            remaining = count;
            firstRound = false;

            var active = proposals.AsSpan(0, count);
            foreach (ref var proposal in active)
            {
                var route = routes[proposal.Index];
                proposal.Amount *= Math.Min(1, offers[route.From] / byOrigin[route.From]);
                byDestination[route.To] += proposal.Amount;
            }

            double dispatched = 0;
            foreach (ref var proposal in active)
            {
                if (proposal.Amount == 0) continue;
                var route = routes[proposal.Index];
                proposal.Amount *= Math.Min(1, needs[route.To] / byDestination[route.To]);
            }

            foreach (var (index, proposed) in active)
            {
                var route = routes[index];
                var amount = Math.Min(proposed, Math.Min(offers[route.From], needs[route.To]));
                flows[index] += amount;
                received[route.To] += amount;
                sent[route.From] += amount;
                offers[route.From] -= amount;
                needs[route.To] -= amount;
                dispatched += amount;
            }

            if (dispatched <= QuantityTolerance)
            {
                return flows;
            }
        }
    }
}
