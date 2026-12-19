#:project ../src/WorldSim.Data/WorldSim.Data.csproj
#:property PublishAot=false

// Run from the repository root with dotnet run -c Release --file scripts/benchmark-runner.cs
using System;
using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using WorldSim.Application;
using WorldSim.Core;
using WorldSim.Data;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
var months = args.Length == 0 ? 3 : int.Parse(args.Single(), CultureInfo.InvariantCulture);
ArgumentOutOfRangeException.ThrowIfNegativeOrZero(months);
var scenario = ScenarioLoader.Load("data/scenarios/00-world.json");
var end = scenario.Start.AddMonths(months);
var root = Directory.CreateTempSubdirectory("worldsim-runner-");
try
{
    var file = Path.Join(root.FullName, "runs.db");
    byte[] expected;
    using (var store = new SqliteRunStore(file))
    {
        var runner = new WorldRunner(scenario, store, TimeProvider.System);
        double encode = 0, write = 0;
        using var listener = new MeterListener();
        listener.InstrumentPublished = (instrument, source) =>
        {
            if (instrument.Meter.Name == "WorldSim.Application" && instrument.Name == "worldsim.duration")
                source.EnableMeasurementEvents(instrument);
        };
        listener.SetMeasurementEventCallback<double>((_, duration, tags, _) =>
        {
            foreach (var tag in tags)
            {
                if (tag.Key != "operation") continue;
                if (tag.Value is "encode") encode += duration;
                if (tag.Value is "write") write += duration;
            }
        });
        listener.Start();

        Console.Error.WriteLine($"World 2000, {Environment.ProcessorCount} logical processors, one commit per day");
        Console.WriteLine("date,total_ms,encode_ms,write_ms,allocated_bytes");
        while (runner.Observe().State.World.Date < end)
        {
            var command = new WorldCommand(Guid.NewGuid(), "step", null);
            encode = write = 0;
            var before = GC.GetTotalAllocatedBytes(true);
            var start = Stopwatch.GetTimestamp();
            runner.Execute(command);
            var elapsed = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            var allocated = GC.GetTotalAllocatedBytes(true) - before;
            var date = runner.Observe().State.World.Date;
            Console.WriteLine($"{date:yyyy-MM-dd},{elapsed:F3},{encode:F3},{write:F3},{allocated}");
        }
        expected = Fingerprint(runner.Observe().State);
    }

    using var reopened = new SqliteRunStore(file);
    var restored = reopened.Load(scenario.Id, scenario.SaveGeneration).State;
    if (restored is null || !expected.SequenceEqual(Fingerprint(restored)))
        throw new InvalidDataException("Restored run differs from the last committed state.");
    Console.Error.WriteLine($"Verified restore for {restored.World.Date:yyyy-MM-dd}");
}
finally
{
    SqliteConnection.ClearAllPools();
    root.Delete(recursive: true);
}

static byte[] Fingerprint(RunState run)
{
    using var hash = SHA256.Create();
    using var sink = new CryptoStream(Stream.Null, hash, CryptoStreamMode.Write);
    JsonSerializer.Serialize(sink, run, ScenarioLoader.JsonOptions);
    sink.FlushFinalBlock();
    return hash.Hash!;
}
