using System.Text.Json;
using Microsoft.Data.Sqlite;
using WorldSim.Application;
using WorldSim.Core;

namespace WorldSim.Data;

public sealed partial class SqliteRunStore
{
    IReadOnlyList<PendingOrder> IPendingOrderStore.Waiting(Guid branch)
    {
        using var db = Open();
        using var query = BranchQuery(db, """
            SELECT body FROM pending_orders WHERE branch=$branch AND result IS NULL AND failure IS NULL ORDER BY seq
            """, branch);
        using var rows = query.ExecuteReader();
        var orders = new List<PendingOrder>();
        while (rows.Read()) orders.Add(JsonSerializer.Deserialize<PendingOrder>(rows.GetString(0))!);
        return orders;
    }

    private static void Identify(SqliteCommand query, Guid account, Guid id)
    {
        query.Parameters.AddWithValue("$id", account.ToString("D"));
        query.Parameters.AddWithValue("$key", id.ToString("D"));
    }

    QueueStatus? IPendingOrderStore.Status(Guid branch, Guid account, Guid id, PendingOrder? retry)
    {
        using var db = Open();
        using var query = BranchQuery(db, """
            SELECT submitted,body,result,failure FROM pending_orders
            WHERE branch=$branch AND account_id=$id AND request=$key
            """, branch);
        Identify(query, account, id);
        using var row = query.ExecuteReader();
        if (!row.Read()) return null;
        var on = DateOnly.FromDayNumber(row.GetInt32(0));
        if (retry != null && row.GetString(1) != JsonSerializer.Serialize(retry with { Submitted = on }))
            throw new InvalidOperationException("Identifikátor už byl použit pro jiný pokyn.");
        return new(id, on, row.IsDBNull(2) ? null : JsonSerializer.Deserialize<JsonElement>(row.GetString(2)),
            row.IsDBNull(3) ? null : row.GetString(3));
    }

    void IPendingOrderStore.Enqueue(PendingOrder order)
    {
        using var db = Open();
        using var tx = db.BeginTransaction(deferred: false);
        using var insert = BranchQuery(db, $"""
            INSERT OR IGNORE INTO pending_orders(branch, account_id, request, submitted, body, held)
            SELECT $branch,$id,$key,$day,$body,$hold
            WHERE $hold=0 OR {SqliteAccountStore.AvailableForAccount} >= $hold
            """, order.Branch, tx);
        Identify(insert, order.Account, order.Id);
        insert.Parameters.AddWithValue("$day", order.Submitted.DayNumber);
        insert.Parameters.AddWithValue("$body", JsonSerializer.Serialize(order));
        insert.Parameters.AddWithValue("$hold", order.Credits);
        if (insert.ExecuteNonQuery() != 1)
            throw new InvalidOperationException("Nedostatek kreditů nebo pokyn již existuje.");
        tx.Commit();
    }

    // Release the hold inside the debit transaction. A rollback restores the
    // pending row, so a crash cannot leave a receipt without its world change.
    private static void FinishQueued(SqliteConnection db, SqliteTransaction tx, Guid branch, Guid account,
        Guid request, object receipt)
    {
        using var done = BranchQuery(db, """
            UPDATE pending_orders SET held=0,result=$result WHERE branch=$branch AND account_id=$id AND request=$key
                AND result IS NULL AND failure IS NULL
            """, branch, tx);
        Identify(done, account, request);
        done.Parameters.AddWithValue("$result", JsonSerializer.Serialize(receipt, JsonSerializerOptions.Web));
        done.ExecuteNonQuery();
    }

    void IPendingOrderStore.Reject(PendingOrder order, string message)
    {
        using var db = Open();
        using var fail = BranchQuery(db, """
            UPDATE pending_orders SET held=0,failure=$error WHERE branch=$branch AND account_id=$id AND request=$key
                AND result IS NULL AND failure IS NULL
            """, order.Branch);
        Identify(fail, order.Account, order.Id);
        fail.Parameters.AddWithValue("$error", message);
        fail.ExecuteNonQuery();
    }

    void IPendingOrderStore.CloseSeat(RunState stateToCommit, PendingOrder order)
    {
        var data = Prepare(stateToCommit);
        using var db = Open();
        using var tx = db.BeginTransaction(deferred: false);
        FinishQueued(db, tx, stateToCommit.BranchId, order.Account, order.Id, new { Closed = true });
        Save(db, tx, data, stateToCommit, [], [], paid: true);
        tx.Commit();
        Published(stateToCommit.ScenarioId, data);
    }
}
