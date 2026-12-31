using System.Globalization;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using WorldSim.Application;
using WorldSim.Core;

namespace WorldSim.Data;

public sealed partial class SqliteRunStore
{
    public CareerLink? Career(Guid account)
    {
        using var db = Open();
        using var query = Create(db, """
            SELECT branch,scenario,country,role,seat,available_on,reason FROM player_careers
            WHERE account_id=$id ORDER BY rowid DESC LIMIT 1
            """);
        query.Parameters.AddWithValue("$id", account.ToString("D"));
        using var row = query.ExecuteReader();
        if (!row.Read() || !row.IsDBNull(5) && row.GetInt32(5) == 0) return null;
        DateOnly? next = row.IsDBNull(5) ? null : DateOnly.FromDayNumber(row.GetInt32(5));
        return new(Guid.Parse(row.GetString(0)), row.GetString(1), row.GetString(2), row.GetString(3),
            row.GetString(4), next, next <= _creditDay(), row.IsDBNull(6) ? null : row.GetString(6));
    }

    private void AddCareer(SqliteConnection db, SqliteTransaction tx, Guid account, RunState run, Guid request,
        string country, string role, string seat, string? receipt)
    {
        using var add = BranchQuery(db, """
            INSERT OR IGNORE INTO player_careers(account_id,request,branch,scenario,country,role,seat,receipt)
            SELECT $id,$key,$branch,$scenario,$country,$role,$seat,$receipt
            WHERE NOT EXISTS (SELECT 1 FROM player_careers WHERE account_id=$id
                AND (available_on IS NULL OR available_on > $today))
            """, run.BranchId, tx);
        add.Parameters.AddWithValue("$id", account.ToString("D"));
        add.Parameters.AddWithValue("$key", request.ToString("D"));
        add.Parameters.AddWithValue("$scenario", run.ScenarioId);
        add.Parameters.AddWithValue("$country", country);
        add.Parameters.AddWithValue("$role", role);
        add.Parameters.AddWithValue("$seat", seat);
        add.Parameters.AddWithValue("$receipt", (object?)receipt ?? DBNull.Value);
        add.Parameters.AddWithValue("$today", _creditDay().DayNumber);
        if (add.ExecuteNonQuery() != 1)
            throw new InvalidOperationException("Funkce nebo účet už jsou obsazené, případně trvá čekání na další den.");
    }

    SeatReceipt? IFoundingStore.Appointment(Guid account, Guid request)
    {
        using var db = Open();
        using var query = Create(db, "SELECT receipt FROM player_careers WHERE account_id=$id AND request=$key");
        query.Parameters.AddWithValue("$id", account.ToString("D"));
        query.Parameters.AddWithValue("$key", request.ToString("D"));
        return query.ExecuteScalar() is string json ? JsonSerializer.Deserialize<SeatReceipt>(json) : null;
    }

    void IFoundingStore.Purchase(Guid account, DateTimeOffset now, RunState updated, SeatReceipt receipt, string name)
    {
        var data = Prepare(updated);
        var order = receipt.Order;
        using var db = Open(enforceForeignKeys: true);
        using var tx = db.BeginTransaction(deferred: false);
        FinishQueued(db, tx, updated.BranchId, account, order.Id, receipt);
        var policy = ReadRules(db, tx, updated.ScenarioId);
        if (!policy.Enabled || policy.Version != order.Version)
            throw new InvalidOperationException("Pravidla se změnila. Obnovte nabídku.");
        AddCareer(db, tx, account, updated, order.Id, order.Country, order.Role, receipt.Seat.ToString("D"),
            JsonSerializer.Serialize(receipt));
        var purchase = new InterventionOrder(order.Id, updated.BranchId, order.Country,
            "governmentOffice", order.Credits, 1, order.Version);
        var payment = new InterventionReceipt(receipt.Seat.ToString("D"), updated.World.Date, updated.World.Revision,
            updated.ScenarioId, purchase, false, [], TargetName: name);
        using var spend = Create(db, $"""
            INSERT OR IGNORE INTO credit_spend(account_id,request,cost,receipt,applied_utc)
            SELECT $id,$key,$amount,$payment,$now
            WHERE NOT EXISTS(SELECT 1 FROM state_foundings WHERE account_id=$id AND request=$key)
                AND {SqliteAccountStore.AvailableForAccount} >= $amount
            """, tx);
        spend.Parameters.AddWithValue("$id", account.ToString("D"));
        spend.Parameters.AddWithValue("$key", order.Id.ToString("D"));
        spend.Parameters.AddWithValue("$amount", order.Credits);
        spend.Parameters.AddWithValue("$payment", JsonSerializer.Serialize(payment));
        spend.Parameters.AddWithValue("$now", now.ToString("O", CultureInfo.InvariantCulture));
        if (spend.ExecuteNonQuery() != 1)
            throw new InvalidOperationException("Nedostatek kreditů nebo již zadaná platba.");
        Save(db, tx, data, updated, [], updated.World.Events, paid: true);
        tx.Commit();
        Published(updated.ScenarioId, data);
    }

    private bool CloseCareers(SqliteConnection db, SqliteTransaction tx, RunState run)
    {
        using var query = BranchQuery(db, """
            SELECT seat,country,role FROM player_careers WHERE branch=$branch AND available_on IS NULL
            """, run.BranchId, tx);
        var closed = new List<(string Seat, string Reason)>();
        using (var row = query.ExecuteReader())
        {
            while (row.Read())
            {
                var player = run.World.PlayerStates!.Find(row.GetString(1)) ??
                    throw new SnapshotIntegrityException("Missing cabinet for an active account.");
                var seat = row.GetString(0);
                if (row.GetString(2) == "founder")
                {
                    if (player.Status == "Cancelled") closed.Add((seat, "cancelled"));
                    else if (player.Retired) closed.Add((seat, player.Office?.Leader.Cause ?? "retired"));
                }
                else if (player.Seats?.Any(s => s.Id.ToString("D") == seat) != true) closed.Add((seat, "term"));
            }
        }
        if (closed.Count == 0) return false;
        var next = _creditDay().DayNumber + 1;
        foreach (var (seat, reason) in closed)
        {
            using var finish = Create(db, "UPDATE player_careers SET available_on=$day, reason=$reason WHERE seat=$seat", tx);
            finish.Parameters.AddWithValue("$day", reason == "cancelled" ? 0 : next);
            finish.Parameters.AddWithValue("$seat", seat);
            finish.Parameters.AddWithValue("$reason", reason);
            finish.ExecuteNonQuery();
        }
        return true;
    }

    private static void VerifyCareers(SqliteConnection db, SqliteTransaction? tx, RunState run)
    {
        using var query = BranchQuery(db, """
            SELECT seat,country,role FROM player_careers WHERE branch=$branch AND available_on IS NULL
            """, run.BranchId, tx);
        var expected = new HashSet<(string, string, string)>();
        foreach (var state in run.World.PlayerStates?.States ?? [])
        {
            if (!state.Retired && state.Status is "Preparing" or "Founded") expected.Add((state.Id, state.Id, "founder"));
            foreach (var member in state.Seats ?? []) expected.Add((member.Id.ToString("D"), state.Id, member.Role));
        }
        using var row = query.ExecuteReader();
        while (row.Read())
            if (!expected.Remove((row.GetString(0), row.GetString(1), row.GetString(2))))
                throw new SnapshotIntegrityException("Account has no matching office.");
        if (expected.Count != 0) throw new SnapshotIntegrityException("Office has no matching account.");
    }
}
