namespace WorldSim.Simulation;

internal readonly record struct CapacitatedLink(int From, int To, double Capacity);

internal static class CapacityAllocator
{
    public const double QuantityTolerance = 1e-10;

    public static double[] Allocate(CapacitatedLink[] routes, double[] offers, double[] needs, double[] received, double[] sent)
    {
        var flows = new double[routes.Length];
        var proposed = new double[routes.Length];
        var byOrigin = new double[offers.Length];
        var byDestination = new double[needs.Length];

        // Simultaneous rounds give routes the same priority regardless of declaration order.
        while (true)
        {
            Array.Clear(byOrigin);
            Array.Clear(byDestination);
            for (var index = 0; index < routes.Length; index++)
            {
                var route = routes[index];
                var amount = offers[route.From] > QuantityTolerance
                    ? Math.Min(needs[route.To], route.Capacity - flows[index]) : 0;
                proposed[index] = amount > QuantityTolerance ? amount : 0;
                byOrigin[route.From] += proposed[index];
            }

            for (var index = 0; index < routes.Length; index++)
            {
                if (proposed[index] == 0) continue;
                var route = routes[index];
                proposed[index] *= Math.Min(1, offers[route.From] / byOrigin[route.From]);
                byDestination[route.To] += proposed[index];
            }

            double dispatched = 0;
            for (var index = 0; index < routes.Length; index++)
            {
                if (proposed[index] == 0) continue;
                var route = routes[index];
                proposed[index] *= Math.Min(1, needs[route.To] / byDestination[route.To]);
            }

            for (var index = 0; index < routes.Length; index++)
            {
                var route = routes[index];
                var amount = Math.Min(proposed[index], Math.Min(offers[route.From], needs[route.To]));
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
