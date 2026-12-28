using System.Globalization;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Data;

public sealed partial class SqliteRunStore
{
    public InterventionPolicy Rules(string world)
    {
        using var db = Open();
        return ReadRules(db, null, world);
    }

    private static InterventionPolicy ReadRules(SqliteConnection db, SqliteTransaction? tx, string world)
    {
        using var query = Create(db, "SELECT policy FROM credit_rules WHERE scenario=$world", tx);
        query.Parameters.AddWithValue("$world", world);
        return query.ExecuteScalar() is string json ? JsonSerializer.Deserialize<InterventionPolicy>(json)!
            : new(world == "world-2000", 1, []);
    }

    public InterventionPolicy ChangeRules(string world, InterventionPolicy policy)
    {
        if (policy.Prices == null || policy.Prices.Any(x => x.Value < 1 || !InterventionMarket.Catalog.ContainsKey(x.Key)))
            throw new InvalidOperationException("Neplatný ceník.");
        using var db = Open();
        using var tx = db.BeginTransaction(deferred: false);
        if (ReadRules(db, tx, world).Version != policy.Version)
            throw new InvalidOperationException("Pravidla se změnila. Načtěte je znovu.");
        var updated = policy with { Version = checked(policy.Version + 1) };
        using var save = Create(db, "INSERT OR REPLACE INTO credit_rules VALUES ($world,$version,$policy)", tx);
        save.Parameters.AddWithValue("$world", world);
        save.Parameters.AddWithValue("$version", updated.Version);
        save.Parameters.AddWithValue("$policy", JsonSerializer.Serialize(updated));
        save.ExecuteNonQuery();
        tx.Commit();
        return updated;
    }

    public InterventionReceipt? Receipt(Guid account, Guid request)
    {
        using var db = Open();
        using var query = Create(db, "SELECT receipt FROM credit_spend WHERE account_id=$account AND request=$key");
        query.Parameters.AddWithValue("$account", account.ToString("D"));
        query.Parameters.AddWithValue("$key", request.ToString("D"));
        return query.ExecuteScalar() is string json ? JsonSerializer.Deserialize<InterventionReceipt>(json) : null;
    }

    public List<InterventionReceipt> Spending(Guid account, int offset)
    {
        using var db = Open();
        using var query = Create(db, """
            SELECT receipt FROM credit_spend WHERE account_id=$id ORDER BY rowid DESC LIMIT 50 OFFSET $offset
            """);
        query.Parameters.AddWithValue("$id", account.ToString("D"));
        query.Parameters.AddWithValue("$offset", Math.Max(0, offset));
        using var rows = query.ExecuteReader();
        var result = new List<InterventionReceipt>();
        while (rows.Read()) result.Add(JsonSerializer.Deserialize<InterventionReceipt>(rows.GetString(0))!);
        return result;
    }

    public List<WorldEvent> Consequences(Guid branch, string root, DateOnly through, long revision)
    {
        using var db = Open();
        using var query = BranchQuery(db, """
            WITH RECURSIVE linked(id) AS (
                SELECT $root
                UNION
                SELECT e.id FROM events e JOIN linked l ON json_extract(CAST(e.payload AS TEXT), '$.causeId')=l.id
                WHERE e.branch=$branch AND e.day <= $day AND e.revision <= $revision
                LIMIT 51
            )
            SELECT e.payload FROM linked l JOIN events e ON e.branch=$branch AND e.id=l.id
            WHERE l.id<>$root ORDER BY e.day, e.revision, e.id
            """, branch);
        query.Parameters.AddWithValue("$root", root);
        query.Parameters.AddWithValue("$day", through.DayNumber);
        query.Parameters.AddWithValue("$revision", revision);
        using var reader = query.ExecuteReader();
        var result = new List<WorldEvent>();
        while (reader.Read()) result.Add(Deserialize<WorldEvent>(reader.GetFieldValue<byte[]>(0)));
        return result;
    }

    public List<WorldEvent> PlayerEvents(Guid branch, string country, DateOnly through, int offset, long maxRevision = long.MaxValue)
    {
        using var db = Open();
        using var query = BranchQuery(db, """
            SELECT p.payload FROM credit_public p JOIN events e ON p.branch=e.branch AND p.event=e.id
            WHERE p.branch=$branch AND p.country=$country AND p.day<=$day AND e.revision<=$revision
            ORDER BY p.day DESC,p.rowid DESC LIMIT 50 OFFSET $offset
            """, branch);
        query.Parameters.AddWithValue("$country", country);
        query.Parameters.AddWithValue("$day", through.DayNumber);
        query.Parameters.AddWithValue("$revision", maxRevision);
        query.Parameters.AddWithValue("$offset", Math.Max(0, offset));
        using var rows = query.ExecuteReader();
        var result = new List<WorldEvent>();
        while (rows.Read()) result.Add(JsonSerializer.Deserialize<WorldEvent>(rows.GetString(0))!);
        return result;
    }

    void WorldSim.Application.IInterventionStore.Settle(Guid account, DateTimeOffset now, RunState updated, InterventionReceipt receipt)
    {
        var data = Prepare(updated);
        using var db = Open(enforceForeignKeys: true);
        using var tx = db.BeginTransaction(deferred: false);
        var rules = ReadRules(db, tx, updated.ScenarioId);
        if (!rules.Enabled || rules.Version != receipt.Order.Version)
            throw new InvalidOperationException("Pravidla se změnila. Obnovte náhled.");
        using var debit = Create(db, """
            INSERT OR IGNORE INTO credit_spend (account_id,request,cost,receipt,applied_utc)
            SELECT $id,$key,$amount,$receipt,$utc WHERE
                COALESCE((SELECT SUM(amount) FROM credit_daily_grants WHERE account_id=$id),0)
                - COALESCE((SELECT SUM(cost) FROM credit_spend WHERE account_id=$id),0)
                - COALESCE((SELECT cost FROM state_foundings WHERE account_id=$id AND status='Preparing'),0) >= $amount
                AND NOT EXISTS(SELECT 1 FROM state_foundings WHERE account_id=$id AND request=$key)
            """, tx);
        debit.Parameters.AddWithValue("$id", account.ToString("D"));
        debit.Parameters.AddWithValue("$key", receipt.Order.Id.ToString("D"));
        debit.Parameters.AddWithValue("$amount", receipt.Order.Credits);
        debit.Parameters.AddWithValue("$receipt", JsonSerializer.Serialize(receipt));
        debit.Parameters.AddWithValue("$utc", now.ToString("O", CultureInfo.InvariantCulture));
        if (debit.ExecuteNonQuery() != 1)
            throw new InvalidOperationException("Nedostatek kreditů nebo již zpracovaná žádost.");
        var root = updated.World.Events[0];
        using var news = BranchQuery(db, "INSERT INTO credit_public VALUES ($branch,$event,$country,$day,$payload)", updated.BranchId, tx);
        news.Parameters.AddWithValue("$event", root.Id);
        news.Parameters.AddWithValue("$country", root.CountryId);
        news.Parameters.AddWithValue("$day", root.Date.DayNumber);
        news.Parameters.AddWithValue("$payload", JsonSerializer.Serialize(root));
        news.ExecuteNonQuery();
        Save(db, tx, data, updated, [], updated.World.Events, paid: true);
        tx.Commit();
        Published(updated.ScenarioId, data);
    }
}
