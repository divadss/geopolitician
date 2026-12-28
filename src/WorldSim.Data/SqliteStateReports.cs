using System.Collections.Immutable;
using System.Globalization;
using System.Text.Json;
using WorldSim.Application;
using WorldSim.Core;

namespace WorldSim.Data;

public sealed partial class SqliteRunStore
{
    // One submission per account and field until the visible identity changes.
    // Count dismissals as final for that reporter. Repeated clicks are harmless.
    void IFoundingStore.Report(Guid account, DateTimeOffset submitted, IdentityReport request)
    {
        using var db = Open(enforceForeignKeys: true);
        using var submit = BranchQuery(db, """
            INSERT INTO state_reports(ticket,polity,reporter,subject,reason,submitted,cycle)
            SELECT $ticket,polity,$reporter,$subject,$reason,$utc,COALESCE((
                SELECT MAX(rowid) FROM state_reports WHERE polity=$polity AND subject=$subject AND decision IN ('hide','restore')
            ),0)
            FROM state_foundings WHERE branch=$branch AND polity=$polity AND status='Founded'
                AND ($reason <> 'appeal' OR account_id=$reporter)
            ON CONFLICT(polity,subject,reporter,cycle) DO NOTHING
            """, request.Branch);
        submit.Parameters.AddWithValue("$ticket", Guid.NewGuid().ToString("D"));
        submit.Parameters.AddWithValue("$polity", request.StateId);
        submit.Parameters.AddWithValue("$reporter", account.ToString("D"));
        submit.Parameters.AddWithValue("$subject", request.Subject);
        submit.Parameters.AddWithValue("$reason", request.Reason);
        submit.Parameters.AddWithValue("$utc", submitted.ToString("O", CultureInfo.InvariantCulture));
        submit.ExecuteNonQuery();
    }

    public ImmutableArray<IdentityCase> Reports(Guid branch, Guid? ticket = null)
    {
        using var db = Open();
        using var pending = BranchQuery(db, """
            SELECT r.ticket,r.polity,r.subject,r.reason,f.receipt FROM state_reports r
            JOIN state_foundings f ON f.polity=r.polity WHERE f.branch=$branch AND f.status='Founded'
                AND r.decision IS NULL AND ($ticket IS NULL OR r.ticket=$ticket)
            ORDER BY r.rowid LIMIT 50
            """, branch);
        pending.Parameters.AddWithValue("$ticket", (object?)ticket?.ToString("D") ?? DBNull.Value);
        using var reader = pending.ExecuteReader();
        var result = ImmutableArray.CreateBuilder<IdentityCase>();
        while (reader.Read())
        {
            var original = JsonSerializer.Deserialize<FoundingReceipt>(reader.GetString(4))!.Order.Draft;
            result.Add(new(Guid.Parse(reader.GetString(0)), reader.GetString(1), reader.GetString(2),
                reader.GetString(3), original.Name, original.Flag));
        }
        return result.ToImmutable();
    }

    void IFoundingStore.Resolve(Guid reviewer, DateTimeOffset reviewed, IdentityCase issue, string decision, RunState? update)
    {
        var data = update == null ? null : Prepare(update);
        using var db = Open(enforceForeignKeys: true);
        using var tx = db.BeginTransaction(deferred: false);
        using var close = Create(db, """
            UPDATE state_reports SET decision=$decision,moderator=$moderator,reviewed=$utc
            WHERE polity=$polity AND subject=$subject AND decision IS NULL
                AND ($decision <> 'dismiss' OR reason=$reason)
                AND EXISTS (SELECT 1 FROM state_reports WHERE ticket=$ticket AND decision IS NULL)
            """, tx);
        close.Parameters.AddWithValue("$ticket", issue.Ticket.ToString("D"));
        close.Parameters.AddWithValue("$subject", issue.Subject);
        close.Parameters.AddWithValue("$polity", issue.StateId);
        close.Parameters.AddWithValue("$reason", issue.Reason);
        close.Parameters.AddWithValue("$decision", decision);
        close.Parameters.AddWithValue("$moderator", reviewer.ToString("D"));
        close.Parameters.AddWithValue("$utc", reviewed.ToString("O", CultureInfo.InvariantCulture));
        if (close.ExecuteNonQuery() == 0) throw new InvalidOperationException("Toto hlášení už není dostupné.");
        if (data != null) Save(db, tx, data, update!, [], [], paid: true);
        tx.Commit();
        if (data != null) Published(update!.ScenarioId, data);
    }
}
