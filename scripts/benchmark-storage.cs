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
    var files = new[] { Path.Join(root.FullName, "json.db"), Path.Join(root.FullName, "mixed.db") };
    using var json = new SqliteRunStore(files[0], packLargeTables: false);
    using var mixed = new SqliteRunStore(files[1], packLargeTables: true);
    var samples = new List<(string Step, double Json, double Mixed)>();
    var mixedFirst = args.Contains("--mixed-first");
    var flip = mixedFirst;

    void Save(string step)
    {
        double Measure(SqliteRunStore store)
        {
            var start = Stopwatch.GetTimestamp();
            store.Commit(run, [], []);
            return Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        }

        // Alternate the first writer, sharing the exact same immutable world.
        var first = Measure(flip ? mixed : json);
        var second = Measure(flip ? json : mixed);
        var (a, b) = flip ? (second, first) : (first, second);
        samples.Add((step, a, b));
        Console.WriteLine($"{run.World.Date:yyyy-MM-dd} {step,-8} {a,8:F2} {b,8:F2}");
        flip = !flip;
    }

    Console.WriteLine("Date       Step      JSON ms   Mixed ms");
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
        Console.WriteLine($"Median {group.Key,-10} {Median(group.Select(s => s.Json)),8:F2} {Median(group.Select(s => s.Mixed)),8:F2}");

    var expected = Fingerprint(run);
    var restores = new[] { (json, files[0]), (mixed, files[1]) };
    if (mixedFirst) Array.Reverse(restores);
    foreach (var (store, file) in restores)
    {
        var start = Stopwatch.GetTimestamp();
        var restored = store.Load(scenario.Id, scenario.SaveGeneration).State!;
        var ms = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        if (!expected.SequenceEqual(Fingerprint(restored))) throw new InvalidDataException("World changed after restoration");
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
