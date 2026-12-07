using System.Globalization;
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
            if (schema is not (0 or 1))
            {
                throw new InvalidDataException($"Unsupported database version {schema}.");
            }

            using var wal = Create(connection, "PRAGMA journal_mode=WAL;");
            wal.ExecuteNonQuery();
            using var migration = Create(connection, """
                BEGIN IMMEDIATE;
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
                PRAGMA user_version=1;
                COMMIT;
                """);
            migration.ExecuteNonQuery();
        }
        catch
        {
            _lease.Dispose();
            throw;
        }
    }

    public RunState? Load(string scenarioId)
    {
        using var connection = Open();
        using var query = Create(connection, "SELECT payload, digest FROM runs WHERE scenario = $scenario;");
        query.Parameters.AddWithValue("$scenario", scenarioId);
        return ReadState(query);
    }

    public RunState? Checkpoint(Guid branchId, DateOnly checkpointDate)
    {
        using var connection = Open();
        using var query = BranchQuery(connection,
            "SELECT payload, digest FROM checkpoints WHERE branch = $branch AND day = $day;", branchId);
        query.Parameters.AddWithValue("$day", checkpointDate.DayNumber);
        return ReadState(query);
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
        WorldCommand? command = null)
    {
        using var connection = Open();
        using var transaction = connection.BeginTransaction();
        using var run = Create(connection, """
            INSERT INTO runs VALUES ($scenario, $payload, $digest)
            ON CONFLICT(scenario) DO UPDATE SET payload=excluded.payload, digest=excluded.digest;
            """, transaction);
        run.Parameters.AddWithValue("$scenario", stateToCommit.ScenarioId);
        SetState(run, stateToCommit);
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
            var payload = Serialize(state);
            checkpointDay.Value = state.World.Date.DayNumber;
            checkpointPayload.Value = payload;
            checkpointDigest.Value = SHA256.HashData(payload);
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

    private static RunState? ReadState(SqliteCommand query)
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
        return Deserialize<RunState>(payload);
    }

    private static void SetState(SqliteCommand command, RunState state)
    {
        var payload = Serialize(state);
        command.Parameters.AddWithValue("$payload", payload);
        command.Parameters.AddWithValue("$digest", SHA256.HashData(payload));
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
