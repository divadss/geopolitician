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
    public static void Run(WorldEngine engine, int days)
    {
        var state = engine.Create();
        var phases = new List<(string Name, double Ms)>();
        using var listener = new MeterListener();
        listener.InstrumentPublished = (instrument, source) =>
        {
            if (instrument.Meter.Name == "WorldSim.Simulation" && instrument.Name == "worldsim.month.phase")
                source.EnableMeasurementEvents(instrument);
        };
        listener.SetMeasurementEventCallback<double>((_, ms, tags, _) =>
        {
            foreach (var tag in tags)
                if (tag is { Key: "phase", Value: string name }) phases.Add((name, ms));
        });
        listener.Start();
        Console.WriteLine("date,operation,ms,allocated_bytes");
        for (var i = 0; i < days; i++)
        {
            phases.Clear();
            var before = GC.GetTotalAllocatedBytes(precise: true);
            var start = Stopwatch.GetTimestamp();
            state = engine.Advance(state, shockEnabled: true);
            var elapsed = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            var allocated = GC.GetTotalAllocatedBytes(precise: true) - before;
            var operation = phases.Count == 0 ? "day" : "month";
            Console.WriteLine(FormattableString.Invariant($"{state.Date:yyyy-MM-dd},{operation},{elapsed:F3},{allocated}"));
            foreach (var (phase, ms) in phases)
                Console.WriteLine(FormattableString.Invariant($"{state.Date:yyyy-MM-dd},month.{phase},{ms:F3},"));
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
            new OrderedKeys<long>(), new OrderedKeys<int>(), new OrderedKeys<BilateralScore>(),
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
