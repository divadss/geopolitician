#:project ../src/WorldSim.Data/WorldSim.Data.csproj
#:property PublishAot=false

// Run from the repository root with dotnet run -c Release --file scripts/benchmark-storage.cs
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using WorldSim.Core;
using WorldSim.Data;
using WorldSim.Simulation;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
var root = Directory.CreateTempSubdirectory("worldsim-storage-");
try
{
    var scenario = ScenarioLoader.Load("data/scenarios/00-world.json");
    var engine = new WorldEngine(scenario);
    var run = new RunState(Guid.NewGuid(), Guid.NewGuid(), scenario.Id, true, engine.Create(), 1, true, 0, scenario.SaveGeneration);
    var baseline = args.Contains("--json") ? "Json" : "LargeTables";
    var candidate = args.Contains("--gzip") ? SnapshotFormat.Packed : SnapshotFormat.Zstandard;
    var files = new[] { Path.Join(root.FullName, baseline + ".db"), Path.Join(root.FullName, candidate + ".db") };
    using var original = new SqliteRunStore(files[0], packLargeTables: baseline != "Json", format: SnapshotFormat.LargeTables);
    using var updated = new SqliteRunStore(files[1], format: candidate);
    var samples = new List<(string Step, double Original, double Updated)>();
    var candidateFirst = args.Contains("--mixed-first");
    var flip = candidateFirst;

    void Save(string step)
    {
        double Measure(SqliteRunStore store)
        {
            var start = Stopwatch.GetTimestamp();
            store.Commit(run, [], []);
            return Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        }

        // Alternate the first writer, sharing the exact same immutable world.
        var first = Measure(flip ? updated : original);
        var second = Measure(flip ? original : updated);
        var (a, b) = flip ? (second, first) : (first, second);
        samples.Add((step, a, b));
        Console.WriteLine($"{run.World.Date:yyyy-MM-dd} {step,-8} {a,8:F2} {b,8:F2}");
        flip = !flip;
    }

    Console.WriteLine($"Date       Step      {baseline} ms   {candidate} ms");
    Save("opening");
    for (var month = 1; month <= 6; month++)
    {
        while (run.World.Date < scenario.Start.AddMonths(month))
            run = run with { World = engine.Advance(run.World, true) };
        Save("monthly");
    }
    for (var day = 0; day < 5; day++)
    {
        run = run with { World = engine.Advance(run.World, true) };
        Save("daily");
    }
    for (var i = 0; i < 4; i++)
    {
        run = run with { Speed = i % 2 == 0 ? 2 : 1 };
        Save("clock");
    }

    foreach (var group in samples.GroupBy(row => row.Step))
        Console.WriteLine($"Median {group.Key,-10} {Median(group.Select(s => s.Original)),8:F2} {Median(group.Select(s => s.Updated)),8:F2}");

    var expected = Fingerprint(run);
    var restores = new[] { (original, files[0]), (updated, files[1]) };
    if (candidateFirst) Array.Reverse(restores);
    foreach (var (store, file) in restores)
    {
        var start = Stopwatch.GetTimestamp();
        var restored = store.Load(scenario.Id, scenario.SaveGeneration).State!;
        var ms = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        if (!expected.SequenceEqual(Fingerprint(restored)))
        {
            foreach (var field in typeof(WorldState).GetProperties())
            {
                var before = JsonSerializer.SerializeToUtf8Bytes(field.GetValue(run.World), ScenarioLoader.JsonOptions);
                var after = JsonSerializer.SerializeToUtf8Bytes(field.GetValue(restored.World), ScenarioLoader.JsonOptions);
                if (before.AsSpan().SequenceEqual(after)) continue;
                var offset = 0;
                while (offset < Math.Min(before.Length, after.Length) && before[offset] == after[offset]) offset++;
                Console.WriteLine($"Changed field {field.Name} at byte {offset}");
                foreach (var bytes in new[] { before, after })
                    Console.WriteLine(System.Text.Encoding.UTF8.GetString(bytes[Math.Max(0, offset - 75)..Math.Min(bytes.Length, offset + 75)]));
            }
            throw new InvalidDataException("World changed after restoration");
        }
        using var db = new SqliteConnection("Data Source=" + file + ";Pooling=False");
        db.Open();
        using var cmd = db.CreateCommand();
        cmd.CommandText = """
            SELECT length(r.payload) + sum(length(b.payload)) FROM runs r,
            json_each(CAST(r.payload AS TEXT), '$.blocks') p JOIN run_blocks b
            ON b.scenario=r.scenario AND b.hash=p.value ->> '$.hash';
            """;
        Console.WriteLine($"{Path.GetFileName(file)} current payload {cmd.ExecuteScalar()} bytes, verified restore {ms:F1} ms");
    }
}
finally
{
    SqliteConnection.ClearAllPools();
    root.Delete(recursive: true);
}

static double Median(IEnumerable<double> values)
{
    var sorted = values.Order().ToArray();
    return (sorted[(sorted.Length - 1) / 2] + sorted[sorted.Length / 2]) / 2;
}

static byte[] Fingerprint(RunState run)
{
    using var hash = SHA256.Create();
    using var stream = new CryptoStream(Stream.Null, hash, CryptoStreamMode.Write);
    JsonSerializer.Serialize(stream, run, ScenarioLoader.JsonOptions);
    stream.FlushFinalBlock();
    return hash.Hash!;
}
