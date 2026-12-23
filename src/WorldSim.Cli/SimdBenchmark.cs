using System.Diagnostics;
using System.Numerics;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Cli;

internal static class SimdBenchmark
{
    internal static int Run(Scenario scenario, int days)
    {
        if (!Vector.IsHardwareAccelerated)
        {
            Console.Error.WriteLine("Hardware SIMD unavailable. The engine would use its scalar fallback.");
            return 2;
        }
        Console.Error.WriteLine($"Vector<double> lanes: {Vector<double>.Count}, .NET {Environment.Version}");
        var scalar = new WorldEngine(scenario, useSimd: false);
        var simd = new WorldEngine(scenario, useSimd: true);
        var warmup = Math.Min(367, days);
        var sample = Advance(scalar, warmup, out _);
        var other = Advance(simd, warmup, out _);
        Verify(sample, other);
        Console.WriteLine("operation,sample,first,scalar_ms,simd_ms");
        MeasureKernels(scenario, sample);

        for (var pair = 0; pair < 6; pair++)
        {
            var reverse = pair % 2 != 0;
            var first = Advance(reverse ? simd : scalar, days, out var a);
            var second = Advance(reverse ? scalar : simd, days, out var b);
            Verify(first, second);
            Write("world", pair, a, b);
        }
        return 0;
    }

    private static WorldState Advance(WorldEngine engine, int days, out double ms)
    {
        var world = engine.Create();
        var start = Stopwatch.GetTimestamp();
        for (var i = 0; i < days; i++) world = engine.Advance(world, shockEnabled: true);
        ms = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        return world;
    }

    private static void Verify(WorldState first, WorldState second)
    {
        var hash = SimulationProfile.Fingerprint(first);
        if (hash != SimulationProfile.Fingerprint(second))
            throw new InvalidDataException($"SIMD results diverged on {first.Date:yyyy-MM-dd}.");
        Console.Error.WriteLine($"{first.Date:yyyy-MM-dd} matched SHA-256 {hash}");
    }

    // Reuse a settled world's route count, shipment volumes and actual regional party lists.
    // These are isolated workloads, not a reconstruction of every intermediate order or poll.
    private static void MeasureKernels(Scenario scenario, WorldState sample)
    {
        var n = sample.Countries.Length;
        var x = Enumerable.Range(1, n).Select(i => i / 3d).ToArray();
        var y = Enumerable.Range(1, n).Select(i => i / 7d).ToArray();
        var result = new double[n];
        if (scenario.Security?.FormationNetwork is { } network && n > 0)
        {
            var routes = new FormationRoutes(scenario, network);
            var sites = scenario.Countries.SelectMany(c => c.Regions).Take(n).Select(r => r.Id).ToArray();
            if (sites.Length > 0)
                Compare("distance", 128, _ => () => routes.DistancesTo(sites[0], sites, result));
        }
        Compare("trade", 2048, _ =>
        {
            Array.Clear(result);
            var weights = x.ToArray();
            return () => NumericBatch.ScaleOrders(weights, .99999, result);
        });
        Compare("product", 2048, _ => () => NumericBatch.Product(x, y, result));
        Compare("ordered-dot", 2048, _ => () => NumericBatch.OrderedDot(x, y));
        Compare("add", 2048, _ => () => NumericBatch.Add(result, y));
        Compare("subtract", 2048, _ => () => NumericBatch.Subtract(result, y));
        Compare("scale", 2048, _ => () => NumericBatch.Scale(result, 1.000001));
        Compare("divide", 2048, _ => () => NumericBatch.Divide(result, 1.000001));
        var regions = scenario.Countries.Sum(c => c.Regions.Length);
        var net = new double[regions];
        var imports = Enumerable.Range(0, regions).Select(i => i / 3d).ToArray();
        Compare("regional-add", 256, _ =>
        {
            Array.Clear(net);
            return () => NumericBatch.Add(net, imports);
        });
        Compare("movement", 2048, _ => () => NumericBatch.Rank(x, result));
        if (sample.FoodMarket is { Flows.Length: > 0 } market)
        {
            var inland = market.Flows.Select(f => f.Shipping is null ? f.Delivered : 0).ToArray();
            var sea = market.Flows.Select(f => f.Shipping is null ? 0 : f.Delivered).ToArray();
            Console.Error.WriteLine($"Food routes: {inland.Length}");
            var flows = new double[inland.Length];
            Compare("deliveries", 1024, useSimd =>
            {
                Array.Clear(flows);
                return () => FoodMarket.AddDeliveries(flows, inland, sea, useSimd);
            });
        }
        var support = sample.Countries.SelectMany(c => c.Politics?.Regions ?? []).Select(r => r.Support).ToArray();
        if (support.Length == 0) return;
        var eligible = support.Count(row => row.Length >= Vector<double>.Count);
        Console.Error.WriteLine($"Regional polls: {support.Length}, fitting at least one vector: {eligible}");
        var rows = support.Select(row => row.ToArray()).ToArray();
        Compare("polls", 128, useSimd =>
        {
            for (var i = 0; i < support.Length; i++) support[i].CopyTo(rows[i]);
            return () =>
            {
                foreach (var row in rows) PoliticalMonth.Normalize(row, useSimd);
            };
        });
    }

    private static void Compare(string name, int repeats, Func<bool, Action> prepare)
    {
        double Measure(bool useSimd)
        {
            using var mode = new NumericBatch.Scope(useSimd);
            var run = prepare(useSimd);
            var start = Stopwatch.GetTimestamp();
            for (var i = 0; i < repeats; i++) run();
            return Stopwatch.GetElapsedTime(start).TotalMilliseconds / repeats;
        }

        for (var pair = -12; pair < 12; pair++)
        {
            var first = Measure(pair % 2 != 0);
            var second = Measure(pair % 2 == 0);
            if (pair >= 0) Write(name, pair, first, second);
        }
    }

    private static void Write(string name, int pair, double first, double second)
    {
        var reverse = pair % 2 != 0;
        var order = reverse ? "simd" : "scalar";
        var (scalar, simd) = reverse ? (second, first) : (first, second);
        Console.WriteLine(FormattableString.Invariant($"{name},{pair + 1},{order},{scalar:F6},{simd:F6}"));
    }
}
