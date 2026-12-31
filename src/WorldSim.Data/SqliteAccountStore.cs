using System.Globalization;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using WorldSim.Core;

namespace WorldSim.Data;

public sealed record AccountProfile(Guid Id, string Provider, string ProviderSubject, string Name,
    DateTimeOffset CreatedAt, DateTimeOffset LastSignInAt, long Credits);

public sealed record AccountSummary(Guid Id, string Provider, string Name, DateTimeOffset CreatedAt,
    DateTimeOffset LastSignInAt, long TotalGranted, long TotalSpent, long PurchaseCount)
{
    public long Reserved { get; init; }
    public long TotalAdjusted { get; init; }
    public long Credits => TotalGranted + TotalAdjusted - TotalSpent - Reserved;
}

public sealed record AccountPayment(DateTimeOffset AppliedAt, long Cost, InterventionReceipt Receipt);
public sealed record AccountHistory(AccountSummary Account, IReadOnlyList<AccountPayment> Payments, long? NextBefore);

public sealed class SqliteAccountStore
{
    public const int DailyCredits = 100;
    public const long MaxSetCredits = 999_999_999_999;
    private readonly SqliteRunStore _database;

    private const string Granted = "COALESCE((SELECT SUM(g.amount) FROM credit_daily_grants g WHERE g.account_id = a.id), 0)";
    private const string Adjusted = "COALESCE((SELECT SUM(c.after_balance - c.before_balance) FROM credit_adjustments c WHERE c.account_id = a.id), 0)";
    private const string Spent = "COALESCE((SELECT SUM(s.cost) FROM credit_spend s WHERE s.account_id = a.id), 0)";
    private const string Reserved = "(COALESCE((SELECT cost FROM state_foundings WHERE account_id=a.id AND status='Preparing'),0)" +
        " + COALESCE((SELECT SUM(held) FROM pending_orders WHERE account_id=a.id AND held>0),0))";
    private const string Available = $"{Granted} + {Adjusted} - {Spent} - {Reserved}";
    internal const string AvailableForAccount = $"(SELECT {Available} FROM account_users a WHERE a.id = $id)";
    private const string SummaryFields = $"""
        a.id, a.provider, a.display_name, a.created_utc, a.last_sign_in_utc, {Granted}, {Spent},
        (SELECT COUNT(*) FROM credit_spend s WHERE s.account_id = a.id), {Reserved}, {Adjusted}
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
            CREATE TABLE IF NOT EXISTS credit_adjustments (
                account_id TEXT NOT NULL REFERENCES account_users(id),
                administrator_id TEXT NOT NULL REFERENCES account_users(id),
                before_balance INTEGER NOT NULL CHECK(before_balance >= 0),
                after_balance INTEGER NOT NULL CHECK(after_balance >= 0),
                applied_utc TEXT NOT NULL
            );
            CREATE INDEX IF NOT EXISTS credit_adjustments_by_account ON credit_adjustments(account_id);
            CREATE TABLE IF NOT EXISTS credit_spend (
                account_id TEXT NOT NULL REFERENCES account_users(id), request TEXT NOT NULL,
                cost INTEGER NOT NULL CHECK(cost > 0), receipt TEXT NOT NULL,
                applied_utc TEXT NOT NULL, PRIMARY KEY (account_id, request)
            );
            CREATE INDEX IF NOT EXISTS credit_spend_by_account ON credit_spend (account_id);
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

    public IReadOnlyList<AccountSummary> List(int offset, int limit, string? search = null)
    {
        using var connection = _database.Open();
        // SQLite's built-in case conversion only handles ASCII.
        connection.CreateFunction("account_matches", static (string text, string query) =>
            text.Contains(query, StringComparison.OrdinalIgnoreCase), isDeterministic: true);
        using var command = new SqliteCommand($"""
            SELECT {SummaryFields}
            FROM account_users a
            WHERE $q = '' OR account_matches(a.display_name, $q) OR account_matches(a.id, $q) OR account_matches(a.provider, $q)
            ORDER BY a.created_utc DESC, a.id LIMIT $limit OFFSET $offset;
            """, connection);
        command.Parameters.AddWithValue("$q", search?.Trim() ?? "");
        command.Parameters.AddWithValue("$limit", limit);
        command.Parameters.AddWithValue("$offset", offset);
        using var reader = command.ExecuteReader();
        var page = new List<AccountSummary>();
        while (reader.Read()) page.Add(Summary(reader));
        return page;
    }

    private static AccountSummary Summary(SqliteDataReader reader) => new(Guid.Parse(reader.GetString(0)),
        reader.GetString(1), reader.GetString(2), DateTimeOffset.Parse(reader.GetString(3), CultureInfo.InvariantCulture),
        DateTimeOffset.Parse(reader.GetString(4), CultureInfo.InvariantCulture),
        reader.GetInt64(5), reader.GetInt64(6), reader.GetInt64(7))
    { Reserved = reader.GetInt64(8), TotalAdjusted = reader.GetInt64(9) };

    private static AccountSummary? Summary(SqliteConnection connection, SqliteTransaction tx, string id)
    {
        using var query = new SqliteCommand($"SELECT {SummaryFields} FROM account_users a WHERE a.id = $id", connection, tx);
        query.Parameters.AddWithValue("$id", id);
        using var reader = query.ExecuteReader();
        return reader.Read() ? Summary(reader) : null;
    }

    public (AccountSummary? Account, bool Conflict) SetCredits(Guid accountId, Guid administratorId,
        long expectedCredits, long credits, DateTimeOffset utc)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(expectedCredits);
        ArgumentOutOfRangeException.ThrowIfNegative(credits);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(credits, MaxSetCredits);
        using var connection = _database.Open(enforceForeignKeys: true);
        // Serialize the balance check with purchases, reservations and daily grants.
        using var tx = connection.BeginTransaction(deferred: false);
        var id = accountId.ToString("D");
        var account = Summary(connection, tx, id);
        if (account == null) return (null, false);
        if (account.Credits != expectedCredits) return (account, true);
        if (credits == expectedCredits) return (account, false);

        using var command = new SqliteCommand("""
            INSERT INTO credit_adjustments (account_id, administrator_id, before_balance, after_balance, applied_utc)
            VALUES ($id, $admin, $before, $after, $utc);
            """, connection, tx);
        command.Parameters.AddWithValue("$id", id);
        command.Parameters.AddWithValue("$admin", administratorId.ToString("D"));
        command.Parameters.AddWithValue("$before", expectedCredits);
        command.Parameters.AddWithValue("$after", credits);
        command.Parameters.AddWithValue("$utc", utc.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture));
        command.ExecuteNonQuery();
        tx.Commit();
        return (account with { TotalAdjusted = account.TotalAdjusted + credits - expectedCredits }, false);
    }

    // A read-only snapshot keeps totals and receipts consistent without visiting the
    // player's account (which could grant a daily credit).
    public AccountHistory? History(Guid accountId, long? before = null)
    {
        const int pageSize = 20;
        using var connection = _database.Open();
        using var tx = connection.BeginTransaction(deferred: true);
        var id = accountId.ToString("D");
        var account = Summary(connection, tx, id);
        if (account == null) return null;

        // The spend ledger is append-only. A new purchase must not shift older pages.
        using var command = new SqliteCommand("""
            SELECT rowid, applied_utc, cost, receipt FROM credit_spend
            WHERE account_id = $id AND rowid < $before ORDER BY rowid DESC LIMIT $limit;
            """, connection, tx);
        command.Parameters.AddWithValue("$id", id);
        command.Parameters.AddWithValue("$before", before ?? long.MaxValue);
        command.Parameters.AddWithValue("$limit", pageSize + 1);
        using var rows = command.ExecuteReader();
        var payments = new List<AccountPayment>();
        long? cursor = null;
        while (rows.Read())
        {
            if (payments.Count == pageSize) return new(account, payments, cursor);
            cursor = rows.GetInt64(0);
            payments.Add(new(DateTimeOffset.Parse(rows.GetString(1), CultureInfo.InvariantCulture),
                rows.GetInt64(2), JsonSerializer.Deserialize<InterventionReceipt>(rows.GetString(3))!));
        }
        return new(account, payments, null);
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
            SELECT a.id, a.provider, a.subject, a.display_name, a.created_utc, a.last_sign_in_utc, {Available},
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
