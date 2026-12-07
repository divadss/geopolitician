using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using WorldSim.Application;
using WorldSim.Core;

namespace WorldSim.Data;

public sealed class SqliteRunStore : IRunStore, IDisposable
{
    private readonly string _connectionString;
    private readonly FileStream _lease;

    public SqliteRunStore(string path)
    {
        path = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        _connectionString = new SqliteConnectionStringBuilder { DataSource = path, DefaultTimeout = 5 }.ToString();
        _lease = new FileStream(path + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        try
        {
            using var connection = Open();
            using var version = Create(connection, "PRAGMA user_version;");
            var schema = (long)version.ExecuteScalar()!;
            if (schema is not (0 or 1 or 2))
            {
                throw new InvalidDataException($"Unsupported database version {schema}.");
            }

            using var wal = Create(connection, "PRAGMA journal_mode=WAL;");
            wal.ExecuteNonQuery();
            if (schema == 2) return;

            using var transaction = connection.BeginTransaction();
            using var migration = Create(connection, schema == 0 ? """
                CREATE TABLE IF NOT EXISTS runs (
                    scenario TEXT PRIMARY KEY, payload BLOB NOT NULL, digest BLOB NOT NULL
                );
                CREATE TABLE IF NOT EXISTS checkpoints (
                    branch TEXT NOT NULL, day INTEGER NOT NULL, payload BLOB NOT NULL, digest BLOB NOT NULL,
                    PRIMARY KEY (branch, day)
                );
                CREATE TABLE IF NOT EXISTS events (
                    branch TEXT NOT NULL, id TEXT NOT NULL, day INTEGER NOT NULL, payload BLOB NOT NULL,
                    PRIMARY KEY (branch, id)
                );
                CREATE INDEX IF NOT EXISTS events_by_day ON events (branch, day DESC, id DESC);
                CREATE TABLE IF NOT EXISTS commands (
                    branch TEXT NOT NULL, id TEXT NOT NULL, request BLOB NOT NULL, result BLOB NOT NULL,
                    PRIMARY KEY (branch, id)
                );
                """ : "DELETE FROM checkpoints;", transaction);
            migration.ExecuteNonQuery();
            using var upgraded = Create(connection, "PRAGMA user_version=2;", transaction);
            upgraded.ExecuteNonQuery();
            transaction.Commit();
        }
        catch
        {
            _lease.Dispose();
            throw;
        }
    }

    public LoadedRun Load(string scenarioId, int saveGeneration)
    {
        using var connection = Open();
        using var query = Create(connection, "SELECT payload, digest FROM runs WHERE scenario = $scenario;");
        query.Parameters.AddWithValue("$scenario", scenarioId);
        if (ReadPayload(query) is not { } payload) return default;

        // The envelope can be read even when the previous generation used a different world schema.
        using var document = JsonDocument.Parse(payload);
        var root = document.RootElement;
        var storedGeneration = root.TryGetProperty("saveGeneration", out var value) ? value.GetInt32() : 0;
        if (storedGeneration > saveGeneration)
        {
            throw new InvalidDataException("The saved world belongs to a newer scenario generation.");
        }
        return storedGeneration < saveGeneration
            ? new(null, root.GetProperty("branchId").GetGuid())
            : new(Deserialize<RunState>(payload), null);
    }

    public RunState? Checkpoint(Guid branchId, DateOnly checkpointDate)
    {
        using var connection = Open();
        using var query = BranchQuery(connection,
            "SELECT payload, digest FROM checkpoints WHERE branch = $branch AND day = $day;", branchId);
        query.Parameters.AddWithValue("$day", checkpointDate.DayNumber);
        return ReadPayload(query) is { } payload ? Deserialize<RunState>(payload) : null;
    }

    public IReadOnlyList<DateOnly> CheckpointDates(Guid branchId)
    {
        using var connection = Open();
        using var query = BranchQuery(connection, "SELECT day FROM checkpoints WHERE branch = $branch ORDER BY day DESC;", branchId);
        using var reader = query.ExecuteReader();
        var dates = new List<DateOnly>();
        while (reader.Read())
        {
            dates.Add(DateOnly.FromDayNumber(reader.GetInt32(0)));
        }
        return dates;
    }

    public IReadOnlyList<WorldEvent> ReadEvents(Guid branchId, DateOnly through, int limit)
    {
        using var connection = Open();
        using var query = BranchQuery(connection, """
            SELECT payload FROM events WHERE branch = $branch AND day <= $day
            ORDER BY day DESC, id DESC LIMIT $limit;
            """, branchId);
        query.Parameters.AddWithValue("$day", through.DayNumber);
        query.Parameters.AddWithValue("$limit", limit);
        using var reader = query.ExecuteReader();
        var events = new List<WorldEvent>();
        while (reader.Read())
        {
            events.Add(Deserialize<WorldEvent>(reader.GetFieldValue<byte[]>(0)));
        }
        return events;
    }

    public WorldEvent? ReadEvent(Guid branchId, string eventId)
    {
        using var connection = Open();
        using var query = BranchQuery(connection, "SELECT payload FROM events WHERE branch = $branch AND id = $id;", branchId);
        query.Parameters.AddWithValue("$id", eventId);
        return query.ExecuteScalar() is byte[] payload ? Deserialize<WorldEvent>(payload) : null;
    }

    public (WorldCommand Command, CommandResult Result)? ReadCommand(Guid branchId, Guid commandId)
    {
        using var connection = Open();
        using var query = BranchQuery(connection,
            "SELECT request, result FROM commands WHERE branch = $branch AND id = $id;", branchId);
        query.Parameters.AddWithValue("$id", commandId.ToString());
        using var reader = query.ExecuteReader();
        return reader.Read()
            ? (Deserialize<WorldCommand>(reader.GetFieldValue<byte[]>(0)),
                Deserialize<CommandResult>(reader.GetFieldValue<byte[]>(1)))
            : null;
    }

    public void Commit(RunState stateToCommit, IReadOnlyList<RunState> checkpoints, IReadOnlyList<WorldEvent> events,
        WorldCommand? command = null, Guid? discardedBranch = null)
    {
        using var connection = Open();
        using var transaction = connection.BeginTransaction();
        if (discardedBranch is { } branch)
        {
            using var discard = BranchQuery(connection, """
                DELETE FROM checkpoints WHERE branch = $branch;
                DELETE FROM events WHERE branch = $branch;
                DELETE FROM commands WHERE branch = $branch;
                """, branch, transaction);
            discard.ExecuteNonQuery();
        }

        using var run = Create(connection, """
            INSERT INTO runs VALUES ($scenario, $payload, $digest)
            ON CONFLICT(scenario) DO UPDATE SET payload=excluded.payload, digest=excluded.digest;
            """, transaction);
        run.Parameters.AddWithValue("$scenario", stateToCommit.ScenarioId);
        var current = SerializeState(stateToCommit);
        var currentDigest = SHA256.HashData(current);
        run.Parameters.AddWithValue("$payload", current);
        run.Parameters.AddWithValue("$digest", currentDigest);
        run.ExecuteNonQuery();

        using var checkpoint = BranchQuery(connection, """
            INSERT INTO checkpoints VALUES ($branch, $day, $payload, $digest)
            ON CONFLICT(branch, day) DO UPDATE SET payload=excluded.payload, digest=excluded.digest;
            """, stateToCommit.BranchId, transaction);
        var checkpointDay = checkpoint.Parameters.Add("$day", SqliteType.Integer);
        var checkpointPayload = checkpoint.Parameters.Add("$payload", SqliteType.Blob);
        var checkpointDigest = checkpoint.Parameters.Add("$digest", SqliteType.Blob);
        foreach (var state in checkpoints)
        {
            var payload = ReferenceEquals(state, stateToCommit) ? current : SerializeState(state);
            checkpointDay.Value = state.World.Date.DayNumber;
            checkpointPayload.Value = payload;
            checkpointDigest.Value = ReferenceEquals(payload, current) ? currentDigest : SHA256.HashData(payload);
            checkpoint.ExecuteNonQuery();
        }

        using var news = BranchQuery(connection, "INSERT INTO events VALUES ($branch, $id, $day, $payload);",
            stateToCommit.BranchId, transaction);
        var newsId = news.Parameters.Add("$id", SqliteType.Text);
        var newsDay = news.Parameters.Add("$day", SqliteType.Integer);
        var newsPayload = news.Parameters.Add("$payload", SqliteType.Blob);
        foreach (var item in events)
        {
            newsId.Value = item.Id;
            newsDay.Value = item.Date.DayNumber;
            newsPayload.Value = Serialize(item);
            news.ExecuteNonQuery();
        }

        if (command is not null)
        {
            using var insert = BranchQuery(connection, "INSERT INTO commands VALUES ($branch, $id, $request, $result);",
                stateToCommit.BranchId, transaction);
            insert.Parameters.AddWithValue("$id", command.Id.ToString());
            insert.Parameters.AddWithValue("$request", Serialize(command));
            insert.Parameters.AddWithValue("$result", Serialize(new CommandResult(command.Id, stateToCommit.World.Revision, stateToCommit.World.Date)));
            insert.ExecuteNonQuery();
        }
        transaction.Commit();
    }

    private SqliteConnection Open()
    {
        var connection = new SqliteConnection(_connectionString);
        try
        {
            connection.Open();
            return connection;
        }
        catch
        {
            connection.Dispose();
            throw;
        }
    }

    private static byte[]? ReadPayload(SqliteCommand query)
    {
        using var reader = query.ExecuteReader();
        if (!reader.Read())
        {
            return null;
        }
        var payload = reader.GetFieldValue<byte[]>(0);
        if (!SHA256.HashData(payload).AsSpan().SequenceEqual(reader.GetFieldValue<byte[]>(1)))
        {
            throw new InvalidDataException("A stored world snapshot failed its integrity check.");
        }
        if (payload.Length < 2 || payload[0] != 0x1f || payload[1] != 0x8b) return payload;

        using var compressed = new MemoryStream(payload);
        using var gzip = new GZipStream(compressed, CompressionMode.Decompress);
        using var json = new MemoryStream();
        gzip.CopyTo(json);
        return json.ToArray();
    }

    private static byte[] SerializeState(RunState state)
    {
        if (state.World.Regions.Length < 500) return Serialize(state);

        using var buffer = new MemoryStream();
        using (var gzip = new GZipStream(buffer, CompressionLevel.Fastest, leaveOpen: true))
        {
            JsonSerializer.Serialize(gzip, state, ScenarioLoader.JsonOptions);
        }
        return buffer.ToArray();
    }

    private static SqliteCommand Create(SqliteConnection connection, string sql, SqliteTransaction? transaction = null) =>
        new(sql, connection, transaction);

    private static SqliteCommand BranchQuery(SqliteConnection connection, string sql, Guid branchId,
        SqliteTransaction? transaction = null)
    {
        var command = Create(connection, sql, transaction);
        command.Parameters.AddWithValue("$branch", branchId.ToString("D", CultureInfo.InvariantCulture));
        return command;
    }

    private static byte[] Serialize<T>(T value) => JsonSerializer.SerializeToUtf8Bytes(value, ScenarioLoader.JsonOptions);

    private static T Deserialize<T>(byte[] value) =>
        JsonSerializer.Deserialize<T>(value, ScenarioLoader.JsonOptions)
        ?? throw new InvalidDataException("A database record is empty.");

    public void Dispose() => _lease.Dispose();
}
