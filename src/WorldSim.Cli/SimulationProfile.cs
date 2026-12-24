using System.Collections.Immutable;
using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using WorldSim.Core;
using WorldSim.Data;
using WorldSim.Simulation;

namespace WorldSim.Cli;

internal static class SimulationProfile
{
    public static void Run(WorldEngine engine, int days, WorldState? initial = null)
    {
        var state = initial ?? engine.Create();
        var phases = new Dictionary<string, double>();
        var lookups = new Dictionary<string, long>();
        using var process = Process.GetCurrentProcess();
        using var listener = new MeterListener();
        listener.InstrumentPublished = (instrument, source) =>
        {
            if (instrument.Meter.Name == "WorldSim.Simulation" &&
                (instrument.Name == "worldsim.month.phase" || initial != null &&
                    instrument.Name is "worldsim.military.phase" or "worldsim.military.detail" or "worldsim.route.lookups"))
                source.EnableMeasurementEvents(instrument);
        };
        listener.SetMeasurementEventCallback<double>((instrument, ms, tags, _) =>
        {
            foreach (var tag in tags)
                if (tag is { Key: "phase", Value: string name })
                {
                    var key = instrument.Name switch
                    {
                        "worldsim.month.phase" => "month." + name,
                        "worldsim.military.phase" => "military." + name,
                        _ => "detail." + name
                    };
                    lock (phases) phases[key] = phases.GetValueOrDefault(key) + ms;
                }
        });
        listener.SetMeasurementEventCallback<long>((_, count, tags, _) =>
        {
            if (tags[0].Value is string name) lock (lookups) lookups[name] = lookups.GetValueOrDefault(name) + count;
        });
        listener.Start();
        var checkpoints = Environment.GetEnvironmentVariable("WORLDSIM_PROFILE_CHECKPOINTS") == "1";
        Console.WriteLine("date,operation,ms,allocated_bytes");
        for (var i = 0; i < days; i++)
        {
            phases.Clear();
            lookups.Clear();
            var pauses = GC.GetTotalPauseDuration();
            var before = GC.GetTotalAllocatedBytes(precise: true);
            var start = Stopwatch.GetTimestamp();
            state = engine.Advance(state, shockEnabled: true);
            var elapsed = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            var allocated = GC.GetTotalAllocatedBytes(precise: true) - before;
            var operation = phases.Keys.Any(k => k.StartsWith("month.", StringComparison.Ordinal)) ? "month" : "day";
            Console.WriteLine(FormattableString.Invariant($"{state.Date:yyyy-MM-dd},{operation},{elapsed:F3},{allocated}"));
            if (initial != null)
            {
                foreach (var (name, count) in lookups)
                    Console.Error.WriteLine(FormattableString.Invariant($"route,{state.Date:yyyy-MM-dd},{name},{count}"));
                process.Refresh();
                var gc = GC.GetTotalPauseDuration() - pauses;
                Console.WriteLine(FormattableString.Invariant($"{state.Date:yyyy-MM-dd},gc,{gc.TotalMilliseconds:F3},"));
                Console.WriteLine(FormattableString.Invariant($"{state.Date:yyyy-MM-dd},peak-rss,,{process.PeakWorkingSet64}"));
            }
            foreach (var (phase, ms) in phases)
                Console.WriteLine(FormattableString.Invariant($"{state.Date:yyyy-MM-dd},{phase},{ms:F3},"));
            // Serialize outside the measured step. A later convergence should
            // not hide a different decision in an earlier campaign.
            if (checkpoints && i + 1 < days && (i + 1) is 125 or 180 or 270)
                Console.Error.WriteLine($"checkpoint,{i + 1},{Fingerprint(state)}");
        }

        Console.Error.WriteLine($"World SHA-256 {Fingerprint(state)}");
    }

    internal static string Fingerprint(WorldState state)
    {
        using var hash = SHA256.Create();
        using var sink = new CryptoStream(Stream.Null, hash, CryptoStreamMode.Write);
        JsonSerializer.Serialize(sink, state, FingerprintOptions);
        sink.FlushFinalBlock();
        return Convert.ToHexString(hash.Hash!);
    }

    // ImmutableDictionary enumeration follows the per-process string hash.
    // Sort those keys only for this cross-process verification fingerprint.
    private static readonly JsonSerializerOptions FingerprintOptions = new(ScenarioLoader.JsonOptions)
    {
        Converters =
        {
            new OrderedKeys<double>(), new OrderedKeys<long>(), new OrderedKeys<int>(), new OrderedKeys<BilateralScore>(),
            new OrderedKeys<RegionalEffect>(), new OrderedKeys<CoastalCell>(), new OrderedKeys<NuclearPosition>()
        }
    };

    private sealed class OrderedKeys<T> : JsonConverter<ImmutableDictionary<string, T>>
    {
        public override ImmutableDictionary<string, T> Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
            => throw new NotSupportedException();

        public override void Write(Utf8JsonWriter writer, ImmutableDictionary<string, T> value, JsonSerializerOptions options)
        {
            writer.WriteStartObject();
            foreach (var (key, item) in value.OrderBy(pair => pair.Key, StringComparer.Ordinal))
            {
                writer.WritePropertyName(key);
                JsonSerializer.Serialize(writer, item, options);
            }
            writer.WriteEndObject();
        }
    }
}
