using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using WorldSim.Core;
using WorldSim.Data;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    private static byte[] Fingerprint<T>(T state)
    {
        using var hash = SHA256.Create();
        using var sink = new CryptoStream(Stream.Null, hash, CryptoStreamMode.Write);
        JsonSerializer.Serialize(sink, state, ScenarioLoader.JsonOptions);
        sink.FlushFinalBlock();
        return hash.Hash!;
    }

    [Fact]
    public void ReplayingMonthlySettlementPreservesAccountsAndEventOrder()
    {
        var engine = new WorldEngine(Scenario);
        var opening = February.Value;
        while (opening.Date.AddDays(1).Day != 1) opening = engine.Advance(opening, true);
        // A fresh build with the new trade measures must agree with the
        // engine that reused the opening transport and market indexes.
        Assert.NotEmpty(opening.Security!.Measures!.Value);
        var fresh = new WorldEngine(Scenario.At(opening));
        var expected = Fingerprint(fresh.Advance(opening, true));
        Assert.Equal(expected, Fingerprint(engine.Advance(opening, true)));
        Assert.Equal(expected, Fingerprint(engine.Advance(opening, true)));
    }

    [Fact]
    public void DailySnapshotsRoundTripAndRecoverFromAnIndependentBasis()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Join(directory.FullName, "runs.db");
            var engine = new WorldEngine(Scenario);
            var first = new RunState(Guid.NewGuid(), Guid.NewGuid(), Scenario.Id, true, February.Value,
                1, true, 0, Scenario.SaveGeneration);
            var second = first with { World = engine.Advance(first.World, true), ClockRemainder = 123 };
            var clock = second with { Speed = 2 };
            var third = clock with { World = engine.Advance(second.World, true) };
            using (var store = new SqliteRunStore(path, format: SnapshotFormat.LargeTables))
            {
                store.Commit(first, [first], []);
                store.Commit(second, [], []);
            }

            using var reopened = new SqliteRunStore(path);
            using var db = new SqliteConnection("Data Source=" + path + ";Pooling=False");
            db.Open();
            using var command = db.CreateCommand();
            var loaded = reopened.Load(Scenario.Id, Scenario.SaveGeneration).State!;
            Assert.Equal(Fingerprint(second), Fingerprint(loaded));
            command.CommandText = "SELECT max(rowid) FROM run_blocks;";
            var lastRow = command.ExecuteScalar();
            reopened.Commit(loaded with { Speed = clock.Speed }, [], []);
            Assert.Equal(lastRow, command.ExecuteScalar());
            Assert.Equal(Fingerprint(clock), Fingerprint(reopened.Load(Scenario.Id, Scenario.SaveGeneration).State!));
            reopened.Commit(third, [], []);
            Assert.Equal(Fingerprint(third), Fingerprint(reopened.Load(Scenario.Id, Scenario.SaveGeneration).State!));
            // Unchanged rows still reference the old gzip pages after the upgrade.
            command.CommandText = """
                SELECT count(DISTINCT b.value ->> '$.codec') FROM runs r, json_each(CAST(r.payload AS TEXT), '$.blocks') b
                WHERE b.value ->> '$.codec' IN ('msgpack-v1','msgpack-zstd-v1');
                """;
            Assert.Equal(2L, command.ExecuteScalar());
            command.CommandText = """
                SELECT length(r.payload) * 2 < SUM(length(b.payload))
                FROM runs r JOIN run_blocks b ON r.scenario=b.scenario;
                """;
            Assert.Equal(1L, command.ExecuteScalar());
            command.CommandText = """
                UPDATE run_blocks SET payload = X'00' WHERE hash IN (
                    SELECT b.value ->> '$.hash' FROM runs r, json_each(CAST(r.payload AS TEXT), '$.blocks') b
                    WHERE b.value ->> '$.kind'='regions' AND b.value ->> '$.codec'='msgpack-v1' LIMIT 1);
                """;
            Assert.Equal(1, command.ExecuteNonQuery());
            var recovered = reopened.Load(Scenario.Id, Scenario.SaveGeneration).State!;
            Assert.Equal(Fingerprint(clock), Fingerprint(recovered));
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            directory.Delete(recursive: true);
        }
    }
}
