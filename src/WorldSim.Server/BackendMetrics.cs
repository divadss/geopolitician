using System.Collections.Concurrent;
using System.Diagnostics;
using System.Diagnostics.Metrics;
using WorldSim.Application;

namespace WorldSim.Server;

internal static class BackendMetrics
{
    private static readonly ConcurrentDictionary<string, Window> Samples = new();
    private static readonly ConcurrentDictionary<string, Window> Allocations = new();
    public static void Allocated(string operation, long bytes) => Allocations.GetOrAdd(operation, static _ => new()).Add(bytes);
    public static long Connected;
    public static long FailedTicks;
    public static long Full;
    private static readonly ConcurrentDictionary<string, long> FullReasons = new();
    public static void RecordFull(string reason)
    {
        Interlocked.Increment(ref Full);
        FullReasons.AddOrUpdate(reason, 1, static (_, n) => n + 1);
    }
    public static long Patches;
    public static long Unchanged;

    // Fixed cardinality, no request URLs, identifiers or player data.
    private sealed class Window
    {
        private readonly double[] _values = new double[128];
        private long _count;

        public void Add(double value)
        {
            lock (_values) _values[_count++ % _values.Length] = value;
        }

        public object Read(string name)
        {
            lock (_values)
            {
                var values = _values[..(int)Math.Min(_count, _values.Length)];
                Array.Sort(values);
                double Percentile(double p) => values.Length == 0 ? 0 : Math.Round(values[(int)Math.Ceiling(p * values.Length) - 1], 2);
                return new { Name = name, Count = _count, Median = Percentile(.5), P95 = Percentile(.95) };
            }
        }
    }

    public static RuntimeTiming Time(string operation) => new(operation);

    public static IDisposable Start()
    {
        var listener = new MeterListener();
        listener.InstrumentPublished = (instrument, source) =>
        {
            if (instrument.Name is "worldsim.duration" or "worldsim.month.phase") source.EnableMeasurementEvents(instrument);
        };
        listener.SetMeasurementEventCallback<double>((instrument, value, tags, _) =>
        {
            if (tags.Length == 0 || tags[0].Value is not string key) return;
            if (instrument.Name == "worldsim.month.phase") key = "month." + key;
            Samples.GetOrAdd(key, _ => new Window()).Add(value);
        });
        listener.Start();
        return listener;
    }

    public static IResult Read(HttpResponse response, Worlds worlds)
    {
        response.Headers.CacheControl = "private,no-store";
        using var process = Process.GetCurrentProcess();
        return Results.Ok(new
        {
            UptimeSeconds = (long)(DateTime.UtcNow - process.StartTime.ToUniversalTime()).TotalSeconds,
            ResidentBytes = process.WorkingSet64,
            PeakResidentBytes = process.PeakWorkingSet64,
            GcPauseMs = GC.GetTotalPauseDuration().TotalMilliseconds,
            ManagedBytes = GC.GetTotalMemory(false),
            Collections = GC.CollectionCount(2),
            Connected = Interlocked.Read(ref Connected),
            Failures = Interlocked.Read(ref FailedTicks),
            Full = Interlocked.Read(ref Full),
            Reasons = FullReasons.ToDictionary(),
            Patches = Interlocked.Read(ref Patches),
            Unchanged = Interlocked.Read(ref Unchanged),
            AllocatedBytes = Allocations.OrderBy(k => k.Key).Select(k => k.Value.Read(k.Key)),
            Timings = Samples.OrderBy(k => k.Key).Select(k => k.Value.Read(k.Key)),
            Worlds = worlds.All.Select(runner =>
            {
                var (run, achieved) = runner.Observe();
                return new { run.ScenarioId, run.World.Date, run.Paused, run.Speed, DaysPerSecond = run.Paused ? 0 : achieved / 60 };
            })
        });
    }
}
