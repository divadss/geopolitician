#:project ../src/WorldSim.Data/WorldSim.Data.csproj
#:property PublishAot=false

// dotnet run -c Release --file scripts/benchmark-day.cs -- 45 60
// Use -4 for the quarter-year clock. Only the idle part of its day is skipped.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using Microsoft.Data.Sqlite;
using WorldSim.Application;
using WorldSim.Core;
using WorldSim.Data;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
var days = args.Length > 0 ? int.Parse(args[0], CultureInfo.InvariantCulture) : 45;
var speed = args.Length > 1 ? int.Parse(args[1], CultureInfo.InvariantCulture) : 60;
if (speed is not (60 or SimulationClock.Quarter) || days < 1) throw new ArgumentException("Expected positive days and speed 60 or -4.");
var prepare = !args.Contains("baseline");
var scenario = ScenarioLoader.Load("data/scenarios/00-world.json");
var root = Directory.CreateTempSubdirectory("day-runner-");
try
{
    // Exercise the JIT, the first monthly close and the store codecs on an independent run.
    if (!args.Contains("cold"))
    {
        using var warm = new SqliteRunStore(Path.Join(root.FullName, "warm.db"));
        var rehearsal = new WorldRunner(scenario, warm, TimeProvider.System);
        rehearsal.Execute(new(Guid.NewGuid(), "step", null));
        rehearsal.Execute(new(Guid.NewGuid(), "month", null));
    }
    var file = Path.Join(root.FullName, "runs.db");
    var clock = new BenchClock();
    var period = speed == 60 ? 1000d : 60000d * 5760 / 365;
    string expected;
    using (var store = new SqliteRunStore(file))
    {
        var runner = new WorldRunner(scenario, store, clock, prepareDays: prepare);
        runner.Execute(new(Guid.NewGuid(), "speed", speed));
        runner.Execute(new(Guid.NewGuid(), "play", null));
        using var process = Process.GetCurrentProcess();
        var cpu = process.TotalProcessorTime;
        var allocated = GC.GetTotalAllocatedBytes(true);
        var lags = new List<double>();
        int delivered = 0;
        // Preserve the full lead window before month-end and at least two seconds otherwise.
        // A slow commit may deliver a final multi-day batch across the requested end date.
        var boundaries = new double[days + SimulationClock.MaximumBatch];
        for (int i = 1; i < boundaries.Length; i++)
            boundaries[i] = boundaries[i - 1] + Math.Min(period, scenario.Start.AddDays(i).Day == 1 ? 12000 : 2000);
        Console.WriteLine("day,date,late_ms,batch");
        clock.Watch.Start();
        double wake = 0, skippedLag = 0;
        while (delivered < days)
        {
            if (speed == SimulationClock.Quarter)
                clock.Skip = (delivered + 1) * period - boundaries[delivered + 1] - skippedLag;
            var remaining = wake - clock.Watch.Elapsed.TotalMilliseconds;
            if (remaining > 0) Thread.Sleep(TimeSpan.FromMilliseconds(remaining));
            runner.Tick();
            var now = clock.Watch.Elapsed.TotalMilliseconds;
            var world = runner.Current.World;
            int current = world.Date.DayNumber - scenario.Start.DayNumber;
            var batch = current - delivered;
            while (delivered < current)
            {
                delivered++;
                var lag = now - boundaries[delivered] - skippedLag;
                // At the normal rate a late close uses a fraction of the long
                // idle stretch, never the active lead window of tomorrow.
                if (speed == SimulationClock.Quarter) skippedLag += Math.Max(0, lag);
                lags.Add(lag);
                Console.WriteLine($"{delivered},{scenario.Start.AddDays(delivered):yyyy-MM-dd},{lag:F2},{batch}");
            }
            wake = prepare ? now + runner.NextPoll.TotalMilliseconds : Math.Max(wake + 100, Math.Floor(now / 100) * 100);
        }
        var cost = process.TotalProcessorTime - cpu;
        long bytes = GC.GetTotalAllocatedBytes(true) - allocated;
        lags.Sort();
        double median = (lags[(lags.Count - 1) / 2] + lags[lags.Count / 2]) / 2;
        Console.Error.WriteLine($"prepare={prepare} days={delivered} speed={speed} p50={median:F2} p95={lags[(int)Math.Ceiling(.95 * lags.Count) - 1]:F2} max={lags[^1]:F2} cpu={cost.TotalSeconds:F2}s allocated={bytes} peak={process.PeakWorkingSet64}");
        expected = Digest(runner.Current.World);
        Console.Error.WriteLine($"world={expected}");
    }
    using var reopened = new SqliteRunStore(file);
    if (reopened.Load(scenario.Id, scenario.SaveGeneration).State is not { } restored ||
        Digest(restored.World) != expected) throw new InvalidDataException("Reloaded world differs from the published state.");
}
finally
{
    SqliteConnection.ClearAllPools();
    root.Delete(recursive: true);
}

static string Digest(WorldState world)
{
    using var sha = SHA256.Create();
    using var stream = new CryptoStream(Stream.Null, sha, CryptoStreamMode.Write);
    // Immutable dictionaries can enumerate keys in different orders across processes.
    // Canonicalize properties only. All numeric tokens and array order must match.
    using (var doc = JsonSerializer.SerializeToDocument(world, ScenarioLoader.JsonOptions))
    using (var json = new Utf8JsonWriter(stream)) Write(json, doc.RootElement);
    stream.FlushFinalBlock();
    return Convert.ToHexString(sha.Hash!);
}

static void Write(Utf8JsonWriter writer, JsonElement value)
{
    switch (value.ValueKind)
    {
        case JsonValueKind.Object:
            writer.WriteStartObject();
            foreach (var p in value.EnumerateObject().OrderBy(p => p.Name, StringComparer.Ordinal))
            {
                writer.WritePropertyName(p.Name);
                Write(writer, p.Value);
            }
            writer.WriteEndObject();
            break;
        case JsonValueKind.Array:
            writer.WriteStartArray();
            foreach (var v in value.EnumerateArray()) Write(writer, v);
            writer.WriteEndArray();
            break;
        default: value.WriteTo(writer); break;
    }
}

sealed class BenchClock : TimeProvider
{
    internal readonly Stopwatch Watch = new();
    internal double Skip;
    public override long TimestampFrequency => TimeSpan.TicksPerSecond;
    public override long GetTimestamp() => Watch.Elapsed.Ticks + (long)(Skip * TimeSpan.TicksPerMillisecond);
}
