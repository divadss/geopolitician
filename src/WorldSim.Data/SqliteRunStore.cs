using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using WorldSim.Application;
using WorldSim.Core;

namespace WorldSim.Data;

public enum SnapshotFormat { LargeTables, Packed, Zstandard }

public sealed partial class SqliteRunStore : IRunStore, IInterventionStore, IDisposable
{
    private readonly string _connectionString;
    private readonly FileStream _lease;
    private readonly int? _retainedCheckpoints;

    private readonly SnapshotFormat? _format;

    public SqliteRunStore(string path, int? retainedCheckpoints = null, bool packLargeTables = true,
        SnapshotFormat format = SnapshotFormat.Zstandard)
    {
        _format = packLargeTables ? format : null;
        ArgumentOutOfRangeException.ThrowIfLessThan(retainedCheckpoints ?? 1, 1, nameof(retainedCheckpoints));
        _retainedCheckpoints = retainedCheckpoints;
        path = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        _connectionString = new SqliteConnectionStringBuilder { DataSource = path, DefaultTimeout = 5 }.ToString();
        _lease = new FileStream(path + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        try
        {
            using var connection = Open();
            using var version = Create(connection, "PRAGMA user_version;");
            var schema = (long)version.ExecuteScalar()!;
            if (schema is not (0 or 1 or 2 or 3 or 4 or 5 or 6 or 7 or 8))
            {
                throw new InvalidDataException($"Unsupported database version {schema}.");
            }

            using var wal = Create(connection, "PRAGMA journal_mode=WAL;");
            wal.ExecuteNonQuery();
            if (schema == 8) return;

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
                """ : schema == 1 ? "DELETE FROM checkpoints;" : "SELECT 1;", transaction);
            migration.ExecuteNonQuery();
            using var auxiliaryTables = Create(connection, """
                CREATE INDEX IF NOT EXISTS events_country ON events
                    (branch, json_extract(CAST(payload AS TEXT), '$.countryId'), day DESC, id DESC);
                CREATE INDEX IF NOT EXISTS event_causes ON events
                    (branch, json_extract(CAST(payload AS TEXT), '$.causeId'), day)
                    WHERE json_extract(CAST(payload AS TEXT), '$.causeId') IS NOT NULL;
                CREATE INDEX IF NOT EXISTS events_partner ON events
                    (branch, json_extract(CAST(payload AS TEXT), '$.partnerCountryId'), day DESC, id DESC);
                CREATE TABLE IF NOT EXISTS observations (
                    branch TEXT NOT NULL, country TEXT NOT NULL, day INTEGER NOT NULL, payload BLOB NOT NULL,
                    PRIMARY KEY (branch, country, day)) WITHOUT ROWID;
                CREATE INDEX IF NOT EXISTS observations_day ON observations(branch, day);
                CREATE TABLE IF NOT EXISTS battle_days (
                    branch TEXT NOT NULL, battle TEXT NOT NULL, day INTEGER NOT NULL, payload BLOB NOT NULL,
                    PRIMARY KEY (branch, battle, day)
                );
                CREATE TABLE IF NOT EXISTS run_blocks (
                    scenario TEXT NOT NULL, hash TEXT NOT NULL, payload BLOB NOT NULL, backup BLOB NOT NULL,
                    PRIMARY KEY(scenario, hash)
                );
                CREATE TABLE IF NOT EXISTS run_bases (
                    scenario TEXT PRIMARY KEY, payload BLOB NOT NULL, backup BLOB NOT NULL, digest BLOB NOT NULL
                );
                CREATE TABLE IF NOT EXISTS run_recovery (
                    scenario TEXT PRIMARY KEY, payload BLOB NOT NULL, digest BLOB NOT NULL, newest_command TEXT
                );
                INSERT OR IGNORE INTO run_recovery (scenario, payload, digest) SELECT scenario, payload, digest FROM runs;
                """, transaction);
            auxiliaryTables.ExecuteNonQuery();
            using var hasRevision = Create(connection, "SELECT 1 FROM pragma_table_info('events') WHERE name='revision';", transaction);
            if (hasRevision.ExecuteScalar() is null)
            {
                using var addRevision = Create(connection, "ALTER TABLE events ADD COLUMN revision INTEGER NOT NULL DEFAULT 0;", transaction);
                addRevision.ExecuteNonQuery();
                // Older event records have no revision. The payment ledger does record
                // the exact revision of each purchase, including opening-day purchases.
                using var hasReceipts = Create(connection, "SELECT 1 FROM sqlite_master WHERE type='table' AND name='credit_spend';", transaction);
                if (hasReceipts.ExecuteScalar() is not null)
                {
                    using var backfill = Create(connection, """
                        UPDATE events SET revision = json_extract(receipt, '$.Revision')
                        FROM credit_spend WHERE events.id = json_extract(receipt, '$.EventId')
                          AND events.branch = json_extract(receipt, '$.Order.Branch');
                        """, transaction);
                    backfill.ExecuteNonQuery();
                }
            }
            using var upgraded = Create(connection, "PRAGMA user_version=8;", transaction);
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
        _bases.TryRemove(scenarioId, out _);
        using var query = Create(connection, "SELECT payload, digest FROM runs WHERE scenario = $scenario;");
        query.Parameters.AddWithValue("$scenario", scenarioId);
        try
        {
            return ReadRun(query, saveGeneration);
        }
        catch (Exception failure) when (IsCorruptPayload(failure))
        {
            return Recover(connection, scenarioId, saveGeneration, failure);
        }
    }

    private LoadedRun ReadRun(SqliteCommand query, int saveGeneration, bool recovery = false)
    {
        if (ReadPayload(query) is not { } payload) return default;

        // The envelope can be read even when the previous generation used a different world schema.
        using var document = JsonDocument.Parse(payload);
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object)
            throw new SnapshotIntegrityException("A world snapshot has an invalid envelope.");
        var storedGeneration = 0;
        if (root.TryGetProperty("saveGeneration", out var value) &&
            (value.ValueKind != JsonValueKind.Number || !value.TryGetInt32(out storedGeneration)))
            throw new SnapshotIntegrityException("A world snapshot has an invalid generation number.");
        if (storedGeneration > saveGeneration)
        {
            throw new InvalidDataException("The saved world belongs to a newer scenario generation.");
        }
        if (storedGeneration < saveGeneration)
        {
            if (!root.TryGetProperty("branchId", out var branch) || branch.ValueKind != JsonValueKind.String || !branch.TryGetGuid(out var id))
                throw new SnapshotIntegrityException("A world snapshot has an invalid branch identifier.");
            return new(null, id);
        }
        var index = root.TryGetProperty("blocks", out _) ? Deserialize<Manifest>(payload) : null;
        var state = index != null ? Assemble(query, index, recovery)
            : root.TryGetProperty("baseHash", out _)
            ? Expand(query, Deserialize<Daily>(payload), recovery)
            : Deserialize<RunState>(payload);
        if (state.World is null || state.World.Countries.IsDefaultOrEmpty || state.BranchId == Guid.Empty || state.RunId == Guid.Empty)
            throw new SnapshotIntegrityException("A world snapshot is missing required state.");
        if (!recovery && index != null) _bases[state.ScenarioId] = new(state, index);
        return new(state, null);
    }

    private static bool IsCorruptPayload(Exception failure) =>
        failure is SnapshotIntegrityException or JsonException;

    private LoadedRun Recover(SqliteConnection connection, string scenarioId, int generation, Exception failure)
    {
        using var transaction = connection.BeginTransaction();
        using var backup = Create(connection, "SELECT payload, digest FROM run_recovery WHERE scenario = $scenario;", transaction);
        backup.Parameters.AddWithValue("$scenario", scenarioId);
        RunState? state;
        try
        {
            var stored = ReadRun(backup, generation, recovery: true);
            if (stored.DiscardedBranch is not null) return stored;
            state = stored.State;
        }
        catch (Exception backupFailure) when (IsCorruptPayload(backupFailure))
        {
            throw new InvalidDataException("The current world and its recovery snapshot are unreadable.",
                new AggregateException(failure, backupFailure));
        }
        if (state is null || state.ScenarioId != scenarioId)
            throw new InvalidDataException("The current world is unreadable and has no compatible recovery snapshot.", failure);

        var restored = state with { Paused = true };
        var payload = SerializeState(restored);
        using var restore = BranchQuery(connection, """
            DELETE FROM checkpoints WHERE branch = $branch AND day > $day;
            DELETE FROM events WHERE branch = $branch AND (day > $day OR revision > $revision);
            DELETE FROM observations WHERE branch = $branch AND day > $day;
            DELETE FROM battle_days WHERE branch = $branch AND day > $day;
            DELETE FROM commands WHERE branch = $branch
                AND id = (SELECT newest_command FROM run_recovery WHERE scenario = $scenario);
            DELETE FROM run_blocks WHERE scenario = $scenario;
            DELETE FROM run_bases WHERE scenario = $scenario;
            UPDATE runs SET payload = $payload, digest = $digest WHERE scenario = $scenario;
            UPDATE run_recovery SET payload = $payload, digest = $digest, newest_command = NULL WHERE scenario = $scenario;
            INSERT OR IGNORE INTO events VALUES ($branch, $eventId, $day, $eventPayload, $revision);
            """, restored.BranchId, transaction);
        restore.Parameters.AddWithValue("$day", restored.World.Date.DayNumber);
        restore.Parameters.AddWithValue("$revision", restored.World.Revision);
        restore.Parameters.AddWithValue("$scenario", scenarioId);
        restore.Parameters.AddWithValue("$payload", payload);
        restore.Parameters.AddWithValue("$digest", SHA256.HashData(payload));
        var detail = new WorldEvent(FormattableString.Invariant($"snapshot-recovered-{restored.World.Date:yyyy-MM-dd}"),
            "snapshot_recovered", restored.World.Date, restored.World.Countries[0].Id, null, "World recovered from its previous save",
            "The newest snapshot failed verification. The simulation is paused at the previous verified commit.", null);
        restore.Parameters.AddWithValue("$eventId", detail.Id);
        restore.Parameters.AddWithValue("$eventPayload", Serialize(detail));
        restore.ExecuteNonQuery();
        transaction.Commit();
        return new(restored, null);
    }

    // The audit CLI can continue from a closed sample without acquiring
    // a writer, migrating an existing store or triggering recovery.
    public static RunState? ReadLastCheckpoint(string path)
    {
        using var connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = Path.GetFullPath(path),
            Mode = SqliteOpenMode.ReadOnly,
            Pooling = false
        }.ToString());
        connection.Open();
        using var query = Create(connection, "SELECT payload, digest FROM checkpoints ORDER BY day DESC LIMIT 1;");
        return ReadCheckpoint(query);
    }

    public RunState? Checkpoint(Guid branchId, DateOnly checkpointDate)
    {
        using var connection = Open();
        using var query = BranchQuery(connection,
            "SELECT payload, digest FROM checkpoints WHERE branch = $branch AND day = $day;", branchId);
        query.Parameters.AddWithValue("$day", checkpointDate.DayNumber);
        return ReadCheckpoint(query);
    }

    private static RunState? ReadCheckpoint(SqliteCommand query)
    {
        try
        {
            return ReadPayload(query) is { } payload ? Deserialize<RunState>(payload) : null;
        }
        catch (SnapshotIntegrityException failure)
        {
            throw new InvalidDataException(failure.Message, failure);
        }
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

    public IReadOnlyList<WorldEvent> ReadEvents(Guid branchId, DateOnly through, int limit, DateOnly? since = null, long maxRevision = long.MaxValue)
    {
        using var connection = Open();
        using var query = BranchQuery(connection, """
            SELECT payload FROM events WHERE branch = $branch AND day BETWEEN $since AND $day AND revision <= $revision
            ORDER BY day DESC, id DESC LIMIT $limit;
            """, branchId);
        query.Parameters.AddWithValue("$day", through.DayNumber);
        query.Parameters.AddWithValue("$limit", limit);
        query.Parameters.AddWithValue("$since", since?.DayNumber ?? 0);
        query.Parameters.AddWithValue("$revision", maxRevision);
        using var reader = query.ExecuteReader();
        var events = new List<WorldEvent>();
        while (reader.Read())
        {
            events.Add(Deserialize<WorldEvent>(reader.GetFieldValue<byte[]>(0)));
        }
        return events;
    }

    // Events are append-only within a running branch. A backdated report
    // receives the revision that committed it, just like a same-day purchase.
    public long EventDayVersion(Guid branchId, DateOnly day, long maxRevision)
    {
        using var connection = Open();
        using var query = BranchQuery(connection, """
            SELECT COALESCE(MAX(revision), -1) FROM events
            WHERE branch = $branch AND day = $day AND revision <= $revision;
            """, branchId);
        query.Parameters.AddWithValue("$day", day.DayNumber);
        query.Parameters.AddWithValue("$revision", maxRevision);
        return (long)query.ExecuteScalar()!;
    }

    public IReadOnlyList<WorldEvent> ReadCountryEvents(Guid branchId, DateOnly first, DateOnly through,
        long revision, IReadOnlyCollection<string> members)
    {
        using var connection = Open();
        using var query = BranchQuery(connection, """
            WITH selected AS (SELECT value FROM json_each($members)), matches AS (
                SELECT rowid AS n FROM events WHERE branch=$branch AND day BETWEEN $first AND $day
                  AND json_extract(CAST(payload AS TEXT), '$.countryId') IN selected
                UNION
                SELECT rowid FROM events WHERE branch=$branch AND day BETWEEN $first AND $day
                  AND json_extract(CAST(payload AS TEXT), '$.partnerCountryId') IN selected
            )
            SELECT payload FROM events WHERE rowid IN (SELECT n FROM matches) AND revision <= $revision
            ORDER BY day DESC, id DESC;
            """, branchId);
        query.Parameters.AddWithValue("$first", first.DayNumber);
        query.Parameters.AddWithValue("$day", through.DayNumber);
        query.Parameters.AddWithValue("$revision", revision);
        query.Parameters.AddWithValue("$members", JsonSerializer.Serialize(members));
        using var reader = query.ExecuteReader();
        var result = new List<WorldEvent>();
        while (reader.Read()) result.Add(Deserialize<WorldEvent>(reader.GetFieldValue<byte[]>(0)));
        return result;
    }

    public IReadOnlyList<CountryObservation> Observations(Guid branchId, string country, DateOnly through, bool fullHistory = false)
    {
        using var connection = Open();
        using var query = BranchQuery(connection, """
            SELECT payload FROM observations WHERE branch = $branch AND country = $country AND day <= $day
            ORDER BY day DESC LIMIT $months;
            """, branchId);
        query.Parameters.AddWithValue("$months", fullHistory ? -1 : 600);
        query.Parameters.AddWithValue("$country", country);
        query.Parameters.AddWithValue("$day", through.DayNumber);
        using var reader = query.ExecuteReader();
        var rows = new List<CountryObservation>();
        while (reader.Read()) rows.Add(Deserialize<CountryObservation>(reader.GetFieldValue<byte[]>(0)));
        rows.Reverse();
        return rows;
    }

    public IReadOnlyList<CountryObservation> PublishedBetween(Guid branchId, DateOnly first, DateOnly through)
    {
        using var connection = Open();
        using var query = BranchQuery(connection, """
            SELECT payload FROM observations WHERE branch = $branch AND day BETWEEN $first AND $day
            ORDER BY day, country;
            """, branchId);
        query.Parameters.AddWithValue("$first", first.DayNumber);
        query.Parameters.AddWithValue("$day", through.DayNumber);
        using var reader = query.ExecuteReader();
        var rows = new List<CountryObservation>();
        while (reader.Read()) rows.Add(Deserialize<CountryObservation>(reader.GetFieldValue<byte[]>(0)));
        return rows;
    }

    public WorldEvent? ReadEvent(Guid branchId, string eventId, long maxRevision = long.MaxValue)
    {
        using var connection = Open();
        using var query = BranchQuery(connection, "SELECT payload FROM events WHERE branch = $branch AND id = $id AND revision <= $revision;", branchId);
        query.Parameters.AddWithValue("$id", eventId);
        query.Parameters.AddWithValue("$revision", maxRevision);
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

    public IReadOnlyList<BattleDay> ReadBattleHistory(Guid branchId, string battleId, DateOnly through, int limit)
    {
        using var connection = Open();
        using var query = BranchQuery(connection, """
            SELECT payload FROM battle_days WHERE branch = $branch AND battle = $battle AND day <= $day
            ORDER BY day DESC LIMIT $limit;
            """, branchId);
        query.Parameters.AddWithValue("$battle", battleId);
        query.Parameters.AddWithValue("$day", through.DayNumber);
        query.Parameters.AddWithValue("$limit", limit);
        using var reader = query.ExecuteReader();
        var history = new List<BattleDay>();
        while (reader.Read()) history.Add(Deserialize<BattleDay>(reader.GetFieldValue<byte[]>(0)));
        return history;
    }

    public void Commit(RunState stateToCommit, IReadOnlyList<RunState> checkpoints, IReadOnlyList<WorldEvent> events,
        WorldCommand? command = null, Guid? discardedBranch = null, IReadOnlyList<BattleDay>? battleDays = null,
        IReadOnlyList<CountryObservation>? observations = null, IReadOnlyList<long>? eventRevisions = null)
    {
        var data = Prepare(stateToCommit);
        using var sample = new RuntimeTiming("write");
        using var connection = Open();
        using var transaction = connection.BeginTransaction();
        Save(connection, transaction, data, stateToCommit, checkpoints, events, command, discardedBranch, battleDays, observations, eventRevisions);
        transaction.Commit();
        Published(stateToCommit.ScenarioId, data);
    }

    private void Save(SqliteConnection connection, SqliteTransaction transaction, Prepared data, RunState stateToCommit,
        IReadOnlyList<RunState> checkpoints, IReadOnlyList<WorldEvent> events, WorldCommand? command = null,
        Guid? discardedBranch = null, IReadOnlyList<BattleDay>? battleDays = null,
        IReadOnlyList<CountryObservation>? observations = null, IReadOnlyList<long>? eventRevisions = null, bool paid = false)
    {
        if (discardedBranch is { } branch)
        {
            using var discard = BranchQuery(connection, """
                DELETE FROM checkpoints WHERE branch = $branch;
                DELETE FROM events WHERE branch = $branch;
                DELETE FROM observations WHERE branch = $branch;
                DELETE FROM commands WHERE branch = $branch;
                DELETE FROM battle_days WHERE branch = $branch;
                """, branch, transaction);
            discard.ExecuteNonQuery();
        }

        using var run = Create(connection, """
            INSERT INTO runs VALUES ($scenario, $payload, $digest)
            ON CONFLICT(scenario) DO UPDATE SET payload=excluded.payload, digest=excluded.digest;
            """, transaction);
        run.Parameters.AddWithValue("$scenario", stateToCommit.ScenarioId);
        var current = data.Bytes;
        var currentDigest = data.Hash;
        using var recovery = Create(connection, """
            INSERT INTO run_recovery (scenario, payload, digest, newest_command)
            VALUES ($scenario,
                COALESCE((SELECT payload FROM runs WHERE scenario = $scenario AND $keepPrevious), $payload),
                COALESCE((SELECT digest FROM runs WHERE scenario = $scenario AND $keepPrevious), $digest),
                $command)
            ON CONFLICT(scenario) DO UPDATE SET payload=excluded.payload, digest=excluded.digest, newest_command=excluded.newest_command;
            """, transaction);
        recovery.Parameters.AddWithValue("$scenario", stateToCommit.ScenarioId);
        recovery.Parameters.AddWithValue("$keepPrevious", !paid && discardedBranch is null);
        recovery.Parameters.AddWithValue("$payload", current);
        recovery.Parameters.AddWithValue("$digest", currentDigest);
        recovery.Parameters.AddWithValue("$command", command is null ? DBNull.Value : command.Id.ToString());
        recovery.ExecuteNonQuery();
        WriteBlocks(connection, transaction, stateToCommit.ScenarioId, data);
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
            var payload = data.Next == null && ReferenceEquals(state, stateToCommit) ? current : SerializeState(state);
            checkpointDay.Value = state.World.Date.DayNumber;
            checkpointPayload.Value = payload;
            checkpointDigest.Value = ReferenceEquals(payload, current) ? currentDigest : SHA256.HashData(payload);
            checkpoint.ExecuteNonQuery();
        }
        if (_retainedCheckpoints is { } retained)
        {
            using var prune = BranchQuery(connection, """
                DELETE FROM checkpoints WHERE branch = $branch AND day IN (
                    SELECT day FROM checkpoints WHERE branch = $branch ORDER BY day DESC LIMIT -1 OFFSET $retained
                );
                """, stateToCommit.BranchId, transaction);
            prune.Parameters.AddWithValue("$retained", retained);
            prune.ExecuteNonQuery();
        }

        if (observations is { Count: > 0 })
        {
            using var insert = BranchQuery(connection, "INSERT INTO observations VALUES ($branch, $country, $day, $payload);",
                stateToCommit.BranchId, transaction);
            var country = insert.Parameters.Add("$country", SqliteType.Text);
            var day = insert.Parameters.Add("$day", SqliteType.Integer);
            var payload = insert.Parameters.Add("$payload", SqliteType.Blob);
            foreach (var item in observations)
            {
                country.Value = item.CountryId;
                day.Value = item.Published.DayNumber;
                payload.Value = Serialize(item);
                insert.ExecuteNonQuery();
            }
        }
        using var news = BranchQuery(connection, "INSERT INTO events VALUES ($branch, $id, $day, $payload, $revision);",
            stateToCommit.BranchId, transaction);
        var newsId = news.Parameters.Add("$id", SqliteType.Text);
        var newsDay = news.Parameters.Add("$day", SqliteType.Integer);
        var newsPayload = news.Parameters.Add("$payload", SqliteType.Blob);
        var newsRevision = news.Parameters.Add("$revision", SqliteType.Integer);
        foreach (var (index, item) in events.Index())
        {
            newsRevision.Value = eventRevisions?[index] ?? stateToCommit.World.Revision;
            newsId.Value = item.Id;
            newsDay.Value = item.Date.DayNumber;
            newsPayload.Value = Serialize(item);
            news.ExecuteNonQuery();
        }

        if (battleDays is { Count: > 0 })
        {
            using var insert = BranchQuery(connection, "INSERT INTO battle_days VALUES ($branch, $battle, $day, $payload);",
                stateToCommit.BranchId, transaction);
            var battle = insert.Parameters.Add("$battle", SqliteType.Text);
            var day = insert.Parameters.Add("$day", SqliteType.Integer);
            var payload = insert.Parameters.Add("$payload", SqliteType.Blob);
            foreach (var entry in battleDays)
            {
                battle.Value = entry.BattleId;
                day.Value = entry.Date.DayNumber;
                payload.Value = Serialize(entry);
                insert.ExecuteNonQuery();
            }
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
    }

    internal SqliteConnection Open(bool enforceForeignKeys = false)
    {
        var connection = new SqliteConnection(_connectionString);
        try
        {
            connection.Open();
            if (enforceForeignKeys)
            {
                using var foreignKeys = Create(connection, "PRAGMA foreign_keys=ON;");
                foreignKeys.ExecuteNonQuery();
            }
            return connection;
        }
        catch
        {
            connection.Dispose();
            throw;
        }
    }

    private static byte[]? ReadPayload(SqliteCommand query, bool zstandard = false)
    {
        using var reader = query.ExecuteReader();
        if (!reader.Read())
        {
            return null;
        }
        var payload = reader.GetFieldValue<byte[]>(0);
        if (!SHA256.HashData(payload).AsSpan().SequenceEqual(reader.GetFieldValue<byte[]>(1)))
        {
            throw new SnapshotIntegrityException("A stored world snapshot failed its integrity check.");
        }
        if (!zstandard && (payload.Length < 2 || payload[0] != 0x1f || payload[1] != 0x8b)) return payload;

        using var compressed = new MemoryStream(payload);
        using var decoded = new MemoryStream();
        try
        {
            using Stream decoder = zstandard
                ? new ZstandardStream(compressed, CompressionMode.Decompress)
                : new GZipStream(compressed, CompressionMode.Decompress);
            decoder.CopyTo(decoded);
        }
        catch (InvalidDataException failure)
        {
            throw new SnapshotIntegrityException("A stored world snapshot failed decompression.", failure);
        }
        return decoded.ToArray();
    }

    private static byte[] SerializeState(RunState state)
    {
        if (state.World.Regions.Length < 500) return Serialize(state);

        return Compress(state);
    }

    private static byte[] Compress<T>(T state)
    {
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

    private sealed class SnapshotIntegrityException(string message, Exception? inner = null) : IOException(message, inner);
}
