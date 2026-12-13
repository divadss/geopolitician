using System.Globalization;
using Microsoft.Data.Sqlite;

namespace WorldSim.Data;

public sealed record AccountProfile(Guid Id, string Provider, string ProviderSubject, string Name,
    DateTimeOffset CreatedAt, DateTimeOffset LastSignInAt, long Credits);

public sealed class SqliteAccountStore
{
    public const int DailyCredits = 100;
    private readonly SqliteRunStore _database;

    private const string AccountFields = """
        a.id, a.provider, a.subject, a.display_name, a.created_utc, a.last_sign_in_utc,
        COALESCE((SELECT SUM(g.amount) FROM credit_daily_grants g WHERE g.account_id = a.id), 0)
        - COALESCE((SELECT SUM(s.cost) FROM credit_spend s WHERE s.account_id = a.id), 0)
        """;

    public SqliteAccountStore(SqliteRunStore database)
    {
        _database = database;
        using var connection = _database.Open(enforceForeignKeys: true);
        using var migration = connection.BeginTransaction(deferred: false);
        using var command = new SqliteCommand("""
            CREATE TABLE IF NOT EXISTS account_users (
                id TEXT PRIMARY KEY NOT NULL, provider TEXT NOT NULL, subject TEXT NOT NULL,
                display_name TEXT NOT NULL, created_utc TEXT NOT NULL, last_sign_in_utc TEXT NOT NULL,
                UNIQUE (provider, subject)
            );
            CREATE INDEX IF NOT EXISTS account_users_by_creation ON account_users (created_utc DESC, id);
            CREATE TABLE IF NOT EXISTS credit_spend (
                account_id TEXT NOT NULL REFERENCES account_users(id), request TEXT NOT NULL,
                cost INTEGER NOT NULL CHECK(cost > 0), receipt TEXT NOT NULL,
                applied_utc TEXT NOT NULL, PRIMARY KEY (account_id, request)
            );
            CREATE TABLE IF NOT EXISTS credit_rules (
                scenario TEXT PRIMARY KEY NOT NULL, version INTEGER NOT NULL, policy TEXT NOT NULL
            );
            CREATE TABLE IF NOT EXISTS credit_public (
                branch TEXT NOT NULL, event TEXT NOT NULL, country TEXT NOT NULL, day INTEGER NOT NULL,
                payload TEXT NOT NULL, PRIMARY KEY(branch,event)
            );
            CREATE INDEX IF NOT EXISTS credit_public_country ON credit_public(branch,country,day);
            CREATE TABLE IF NOT EXISTS credit_daily_grants (
                account_id TEXT NOT NULL REFERENCES account_users(id),
                credit_date INTEGER NOT NULL,
                amount INTEGER NOT NULL CHECK (amount > 0),
                PRIMARY KEY (account_id, credit_date)
            );
            """, connection, migration);
        command.ExecuteNonQuery();
        migration.Commit();
    }

    public Guid SignIn(string provider, string subject, string name, DateTimeOffset utc, DateOnly day)
    {
        using var connection = _database.Open(enforceForeignKeys: true);
        using var transaction = connection.BeginTransaction(deferred: false);
        using var command = new SqliteCommand("""
            INSERT INTO account_users (id, provider, subject, display_name, created_utc, last_sign_in_utc)
            VALUES ($id, $provider, $subject, $name, $now, $now)
            ON CONFLICT(provider, subject) DO UPDATE SET
                display_name = excluded.display_name,
                last_sign_in_utc = MAX(account_users.last_sign_in_utc, excluded.last_sign_in_utc)
            RETURNING id;
            """, connection, transaction);
        command.Parameters.AddWithValue("$id", Guid.NewGuid().ToString("D"));
        command.Parameters.AddWithValue("$provider", provider);
        command.Parameters.AddWithValue("$subject", subject);
        command.Parameters.AddWithValue("$name", name);
        command.Parameters.AddWithValue("$now", utc.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture));
        var id = (string)command.ExecuteScalar()!;
        Grant(connection, transaction, id, day);
        transaction.Commit();
        return Guid.Parse(id);
    }

    public AccountProfile? Visit(Guid accountId, DateOnly day)
    {
        using var connection = _database.Open(enforceForeignKeys: true);
        var id = accountId.ToString("D");
        var (account, credited) = Read(connection, id, day);
        if (account is null || credited) return account;

        using (var transaction = connection.BeginTransaction(deferred: false))
        {
            Grant(connection, transaction, id, day);
            transaction.Commit();
        }
        return Read(connection, id, day).Account;
    }

    public IReadOnlyList<AccountProfile> List(int offset, int limit)
    {
        using var connection = _database.Open();
        using var command = new SqliteCommand($"""
            SELECT {AccountFields}
            FROM account_users a ORDER BY a.created_utc DESC, a.id LIMIT $limit OFFSET $offset;
            """, connection);
        command.Parameters.AddWithValue("$limit", limit);
        command.Parameters.AddWithValue("$offset", offset);
        using var reader = command.ExecuteReader();
        var page = new List<AccountProfile>();
        while (reader.Read()) page.Add(Profile(reader));
        return page;
    }

    private static void Grant(SqliteConnection connection, SqliteTransaction transaction, string id, DateOnly day)
    {
        using var command = new SqliteCommand("""
            INSERT INTO credit_daily_grants (account_id, credit_date, amount)
            SELECT id, $day, $amount FROM account_users WHERE id = $id
            ON CONFLICT(account_id, credit_date) DO NOTHING;
            """, connection, transaction);
        command.Parameters.AddWithValue("$id", id);
        command.Parameters.AddWithValue("$day", day.DayNumber);
        command.Parameters.AddWithValue("$amount", DailyCredits);
        command.ExecuteNonQuery();
    }

    private static (AccountProfile? Account, bool Credited) Read(SqliteConnection connection, string id, DateOnly day)
    {
        using var command = new SqliteCommand($"""
            SELECT {AccountFields},
                EXISTS(SELECT 1 FROM credit_daily_grants WHERE account_id = a.id AND credit_date = $day)
            FROM account_users a WHERE a.id = $id;
            """, connection);
        command.Parameters.AddWithValue("$id", id);
        command.Parameters.AddWithValue("$day", day.DayNumber);
        using var reader = command.ExecuteReader();
        return reader.Read() ? (Profile(reader), reader.GetBoolean(7)) : (null, false);
    }

    private static AccountProfile Profile(SqliteDataReader reader) => new(Guid.Parse(reader.GetString(0)),
        reader.GetString(1), reader.GetString(2), reader.GetString(3),
        DateTimeOffset.Parse(reader.GetString(4), CultureInfo.InvariantCulture),
        DateTimeOffset.Parse(reader.GetString(5), CultureInfo.InvariantCulture), reader.GetInt64(6));
}
