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
        var scalar = new WorldEngine(scenario);
        var simd = new WorldEngine(scenario, useSimd: true);
        var warmup = Math.Min(367, days);
        var sample = Advance(scalar, warmup, out _);
        var other = Advance(simd, warmup, out _);
        Verify(sample, other);
        Console.WriteLine("operation,sample,first,scalar_ms,simd_ms");
        MeasureKernels(sample);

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
    private static void MeasureKernels(WorldState sample)
    {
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
