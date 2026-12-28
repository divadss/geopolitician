using System.Collections.Immutable;
using System.Globalization;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using WorldSim.Application;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Data;

public sealed partial class SqliteRunStore
{
    private static void CreateFoundingTables(SqliteConnection db, SqliteTransaction tx)
    {
        using var migration = Create(db, """
            CREATE TABLE IF NOT EXISTS state_foundings (
                account_id TEXT NOT NULL REFERENCES account_users(id), request TEXT NOT NULL,
                branch TEXT NOT NULL, scenario TEXT NOT NULL, polity TEXT NOT NULL UNIQUE,
                parent TEXT NOT NULL, region TEXT NOT NULL, name_key TEXT NOT NULL,
                cost INTEGER NOT NULL CHECK(cost > 0), receipt TEXT NOT NULL, reserved_utc TEXT NOT NULL,
                status TEXT NOT NULL CHECK(status IN ('Preparing','Founded','Cancelled')), reason TEXT,
                PRIMARY KEY(account_id,request)
            );
            CREATE UNIQUE INDEX IF NOT EXISTS one_player_state ON state_foundings(account_id) WHERE status <> 'Cancelled';
            CREATE UNIQUE INDEX IF NOT EXISTS one_region_claim ON state_foundings(branch,region) WHERE status <> 'Cancelled';
            CREATE UNIQUE INDEX IF NOT EXISTS one_parent_negotiation ON state_foundings(branch,parent) WHERE status='Preparing';
            CREATE UNIQUE INDEX IF NOT EXISTS one_public_name ON state_foundings(branch,name_key) WHERE status <> 'Cancelled';
            CREATE INDEX IF NOT EXISTS founding_branch ON state_foundings(branch,status);
            CREATE INDEX IF NOT EXISTS founding_flag ON state_foundings(branch,json_extract(receipt,'$.Order.Draft.Flag.Symbol'))
                WHERE status <> 'Cancelled';
            CREATE TABLE IF NOT EXISTS state_reports (
                ticket TEXT NOT NULL PRIMARY KEY, polity TEXT NOT NULL REFERENCES state_foundings(polity),
                reporter TEXT NOT NULL REFERENCES account_users(id), subject TEXT NOT NULL CHECK(subject IN ('name','flag')),
                reason TEXT NOT NULL, submitted TEXT NOT NULL, cycle INTEGER NOT NULL,
                decision TEXT, moderator TEXT REFERENCES account_users(id), reviewed TEXT,
                UNIQUE(polity,subject,reporter,cycle)
            );
            CREATE INDEX IF NOT EXISTS pending_state_reports ON state_reports(polity,subject) WHERE decision IS NULL;
            CREATE TABLE IF NOT EXISTS state_orders (
                polity TEXT NOT NULL REFERENCES state_foundings(polity), request TEXT NOT NULL,
                decision TEXT NOT NULL, receipt TEXT NOT NULL, PRIMARY KEY(polity,request)
            );
            """, tx);
        migration.ExecuteNonQuery();
    }

    public FoundingReceipt? Founding(Guid account, Guid? request = null)
    {
        using var db = Open();
        using var query = Create(db, """
            SELECT receipt,status,reason FROM state_foundings WHERE account_id=$account
                AND ($request IS NULL OR request=$request) ORDER BY rowid DESC LIMIT 1
            """);
        query.Parameters.AddWithValue("$account", account.ToString("D"));
        query.Parameters.AddWithValue("$request", (object?)request?.ToString("D") ?? DBNull.Value);
        using var reader = query.ExecuteReader();
        return !reader.Read() ? null : JsonSerializer.Deserialize<FoundingReceipt>(reader.GetString(0))! with
        {
            Status = reader.GetString(1),
            Reason = reader.IsDBNull(2) ? null : reader.GetString(2)
        };
    }

    ImmutableArray<(string NameKey, string Symbol)> IFoundingStore.HeldIdentities(Guid branch)
    {
        using var db = Open();
        using var query = BranchQuery(db, """
            SELECT name_key,json_extract(receipt,'$.Order.Draft.Flag.Symbol')
            FROM state_foundings WHERE branch=$branch AND status <> 'Cancelled'
            """, branch);
        using var reader = query.ExecuteReader();
        var result = ImmutableArray.CreateBuilder<(string, string)>();
        while (reader.Read()) result.Add((reader.GetString(0), reader.GetString(1)));
        return result.DrainToImmutable();
    }

    void IFoundingStore.Reserve(Guid account, DateTimeOffset now, RunState updated, FoundingReceipt receipt)
    {
        var data = Prepare(updated);
        var order = receipt.Order;
        using var db = Open(enforceForeignKeys: true);
        using var tx = db.BeginTransaction(deferred: false);
        var policy = ReadRules(db, tx, updated.ScenarioId);
        if (!policy.Enabled || policy.Version != order.Version)
            throw new InvalidOperationException("Pravidla se změnila. Obnovte nabídku.");
        using var reserve = BranchQuery(db, """
            INSERT OR IGNORE INTO state_foundings
                (account_id,request,branch,scenario,polity,parent,region,name_key,cost,receipt,reserved_utc,status)
            SELECT $id,$key,$branch,$scenario,$polity,$parent,$region,$name,$amount,$receipt,$utc,'Preparing'
            WHERE NOT EXISTS(SELECT 1 FROM credit_spend WHERE account_id=$id AND request=$key)
                AND NOT EXISTS(SELECT 1 FROM state_foundings WHERE branch=$branch AND status <> 'Cancelled'
                    AND json_extract(receipt,'$.Order.Draft.Flag.Symbol')=$flag)
                AND COALESCE((SELECT SUM(amount) FROM credit_daily_grants WHERE account_id=$id),0)
                    - COALESCE((SELECT SUM(cost) FROM credit_spend WHERE account_id=$id),0) >= $amount
            """, updated.BranchId, tx);
        reserve.Parameters.AddWithValue("$id", account.ToString("D"));
        reserve.Parameters.AddWithValue("$key", order.Id.ToString("D"));
        reserve.Parameters.AddWithValue("$scenario", updated.ScenarioId);
        reserve.Parameters.AddWithValue("$polity", receipt.StateId);
        reserve.Parameters.AddWithValue("$parent", order.Draft.Parent);
        reserve.Parameters.AddWithValue("$region", order.Draft.Region);
        reserve.Parameters.AddWithValue("$name", StateIdentity.Key(order.Draft.Name));
        reserve.Parameters.AddWithValue("$flag", order.Draft.Flag.Symbol);
        reserve.Parameters.AddWithValue("$amount", order.Credits);
        reserve.Parameters.AddWithValue("$receipt", JsonSerializer.Serialize(receipt));
        reserve.Parameters.AddWithValue("$utc", now.ToString("O", CultureInfo.InvariantCulture));
        if (reserve.ExecuteNonQuery() != 1)
            throw new InvalidOperationException("Nedostatek kreditů nebo již zadaná rezervace.");
        Save(db, tx, data, updated, [], updated.World.Events, paid: true);
        tx.Commit();
        Published(updated.ScenarioId, data);
    }

    StateReceipt? IFoundingStore.Order(Guid account, PlayerOrder order)
    {
        using var db = Open();
        using var find = BranchQuery(db, """
            SELECT o.decision,o.receipt FROM state_orders o JOIN state_foundings f ON f.polity=o.polity
            WHERE f.account_id=$id AND f.branch=$branch AND o.polity=$polity AND o.request=$key
            """, order.Branch);
        find.Parameters.AddWithValue("$id", account.ToString("D"));
        find.Parameters.AddWithValue("$polity", order.StateId);
        find.Parameters.AddWithValue("$key", order.Id.ToString("D"));
        using var row = find.ExecuteReader();
        if (!row.Read()) return null;
        if (JsonSerializer.Deserialize<PlayerOrder>(row.GetString(0)) != order)
            throw new InvalidOperationException("Identifikátor už byl použit pro jiný pokyn.");
        return JsonSerializer.Deserialize<StateReceipt>(row.GetString(1));
    }

    void IFoundingStore.Record(Guid account, RunState updated, PlayerOrder order, StateReceipt receipt)
    {
        var data = Prepare(updated);
        using var db = Open(enforceForeignKeys: true);
        using var tx = db.BeginTransaction(deferred: false);
        using var insert = BranchQuery(db, """
            INSERT OR IGNORE INTO state_orders (polity,request,decision,receipt)
            SELECT polity,$key,$decision,$receipt FROM state_foundings
            WHERE account_id=$id AND branch=$branch AND polity=$polity AND status='Founded'
            """, updated.BranchId, tx);
        insert.Parameters.AddWithValue("$id", account.ToString("D"));
        insert.Parameters.AddWithValue("$polity", order.StateId);
        insert.Parameters.AddWithValue("$key", order.Id.ToString("D"));
        insert.Parameters.AddWithValue("$decision", JsonSerializer.Serialize(order));
        insert.Parameters.AddWithValue("$receipt", JsonSerializer.Serialize(receipt));
        if (insert.ExecuteNonQuery() != 1)
            throw new InvalidOperationException("Pokyn už byl přijat nebo jeho původce nemá oprávnění.");
        Save(db, tx, data, updated, [], updated.World.Events, paid: true);
        tx.Commit();
        Published(updated.ScenarioId, data);
    }

    // Only the two terminal events touch the account database. A batch can
    // span several proclamations and end many days after the actual split.
    private static bool CloseFoundings(SqliteConnection db, SqliteTransaction tx, RunState run, IReadOnlyList<WorldEvent> events)
    {
        var changed = false;
        foreach (var e in events)
        {
            if (e.Type is not ("state_founded" or "state_cancelled")) continue;
            var state = run.World.PlayerStates!.States.FirstOrDefault(p => p.Id + "/founding" == e.Id);
            if (state == null) continue;
            if (state.Status == "Founded")
            {
                if (!run.World.Countries.Any(c => c.Id == state.Id))
                    throw new InvalidDataException("A proclamation has no country.");
                using var charge = BranchQuery(db, """
                    INSERT INTO credit_spend (account_id,request,cost,receipt,applied_utc)
                    SELECT account_id,request,cost,$payment,$now FROM state_foundings
                    WHERE branch=$branch AND polity=$polity AND status='Preparing'
                    """, run.BranchId, tx);
                using var lookup = BranchQuery(db, """
                    SELECT receipt FROM state_foundings WHERE branch=$branch AND polity=$polity AND status='Preparing'
                    """, run.BranchId, tx);
                lookup.Parameters.AddWithValue("$polity", state.Id);
                if (lookup.ExecuteScalar() is not string json)
                    throw new InvalidDataException("The state does not have a reserved payment.");
                var order = JsonSerializer.Deserialize<FoundingReceipt>(json)!.Order;
                var purchase = new InterventionOrder(order.Id, run.BranchId, state.Id, "foundState", order.Credits,
                    1, order.Version, state.Region);
                var payment = new InterventionReceipt(e.Id, e.Date, run.World.Revision, run.ScenarioId,
                    purchase, false, [], TargetName: state.Name);
                charge.Parameters.AddWithValue("$payment", JsonSerializer.Serialize(payment));
                charge.Parameters.AddWithValue("$now", DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture));
                charge.Parameters.AddWithValue("$polity", state.Id);
                if (charge.ExecuteNonQuery() != 1)
                    throw new InvalidDataException("The state could not settle its reservation.");
            }
            using var finish = BranchQuery(db, """
                UPDATE state_foundings SET status=$status, reason=$reason
                WHERE branch=$branch AND polity=$polity AND status='Preparing'
                """, run.BranchId, tx);
            finish.Parameters.AddWithValue("$polity", state.Id);
            finish.Parameters.AddWithValue("$status", state.Status);
            finish.Parameters.AddWithValue("$reason", (object?)state.Cancellation ?? DBNull.Value);
            if (finish.ExecuteNonQuery() != 1)
                throw new InvalidDataException("A state reservation has already been resolved.");
            changed = true;
        }
        return changed;
    }

    private static void AbandonPreparations(SqliteConnection db, SqliteTransaction tx, Guid branch)
    {
        using var abandon = BranchQuery(db, """
            UPDATE state_foundings SET status='Cancelled',reason='Původní větev světa byla ukončena.'
            WHERE branch=$branch AND status='Preparing'
            """, branch, tx);
        abandon.ExecuteNonQuery();
    }

    // Read-only historical checkpoints never enter this path. A live rollback
    // across a paid state transition must use its matching recovery copy.
    private static void VerifyFoundings(SqliteConnection db, SqliteTransaction? tx, RunState state)
    {
        using var check = BranchQuery(db, """
            SELECT polity,status FROM state_foundings WHERE branch=$branch AND status <> 'Cancelled'
            """, state.BranchId, tx);
        using var rows = check.ExecuteReader();
        var count = 0;
        while (rows.Read())
        {
            count++;
            var id = rows.GetString(0);
            if (state.World.PlayerStates?.Find(id) is not { } entry || entry.Status != rows.GetString(1) ||
                (entry.Status == "Founded") != state.World.Countries.Any(c => c.Id == id))
                throw new SnapshotIntegrityException("Political status and the founding ledger disagree.");
        }
        if (count != (state.World.PlayerStates?.States.Count(x => x.Status != "Cancelled") ?? 0))
            throw new SnapshotIntegrityException("Political status and the founding ledger differ in length.");
    }
}
