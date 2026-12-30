using System.Text.Json;
using WorldSim.Core;

namespace WorldSim.Data;

public sealed record CabinetVisit(OfficeCheckpoint? Last, int Severity, bool Digest, string[] Handled, string? Notice = null, string? Draft = null);
public sealed partial class SqliteRunStore
{
    public CabinetVisit CabinetVisits(Guid account, Guid branch, string country, long mandate,
        OfficeCheckpoint? checkpoint = null, long revision = -1, int? severity = null, bool? digest = null,
        string? toggle = null, string? draft = null, string? notice = null, string? status = null)
    {
        using var db = Open(enforceForeignKeys: true);
        var write = draft != null || notice != null || checkpoint != null || severity != null || digest != null || toggle != null;
        using var tx = write ? db.BeginTransaction() : null;
        void Bind(Microsoft.Data.Sqlite.SqliteCommand c)
        {
            c.Parameters.AddWithValue("$account", account.ToString());
            c.Parameters.AddWithValue("$branch", branch.ToString());
            c.Parameters.AddWithValue("$country", country);
            c.Parameters.AddWithValue("$mandate", mandate);
        }
        using var query = Create(db, """
            SELECT snapshot,revision,severity,digest,handled FROM cabinet_visits
            WHERE account=$account AND branch=$branch AND polity=$country AND mandate=$mandate
            """, tx);
        Bind(query);
        var last = (OfficeCheckpoint?)null;
        var version = -1L;
        var handled = new List<string>();
        using (var row = query.ExecuteReader())
        {
            if (row.Read())
            {
                if (!row.IsDBNull(0)) last = JsonSerializer.Deserialize<OfficeCheckpoint>(row.GetString(0));
                version = row.GetInt64(1);
                severity ??= row.GetInt32(2);
                digest ??= row.GetBoolean(3);
                handled = JsonSerializer.Deserialize<List<string>>(row.GetString(4))!;
            }
        }
        if (toggle != null)
        {
            var wasHandled = handled.Contains(toggle);
            handled.RemoveAll(key => key == toggle || key == "read/" + toggle || key == "later/" + toggle);
            if (status is "read" or "later") handled.Add(status + "/" + toggle);
            else if (status == "done" || !wasHandled && status == null) handled.Add(toggle);
            if (handled.Count > 240) handled.RemoveAt(0);
        }
        if (draft != null || notice != null)
        {
            using var save = Create(db, """
                INSERT INTO cabinet_notes(account,branch,polity,mandate,draft,notice)
                VALUES($account,$branch,$country,$mandate,$draft,$notice)
                ON CONFLICT(account,branch,polity,mandate) DO UPDATE SET
                    draft=COALESCE(excluded.draft,cabinet_notes.draft), notice=COALESCE(excluded.notice,cabinet_notes.notice)
                """, tx);
            Bind(save);
            save.Parameters.AddWithValue("$draft", (object?)draft ?? DBNull.Value);
            save.Parameters.AddWithValue("$notice", (object?)notice ?? DBNull.Value);
            save.ExecuteNonQuery();
        }
        using var notes = Create(db, """
            SELECT draft,notice FROM cabinet_notes WHERE account=$account AND branch=$branch AND polity=$country AND mandate=$mandate
            """, tx);
        Bind(notes);
        using (var row = notes.ExecuteReader())
            if (row.Read())
            {
                draft = row.IsDBNull(0) ? null : row.GetString(0);
                notice = row.IsDBNull(1) ? null : row.GetString(1);
            }
        var result = new CabinetVisit(last, severity ?? 1, digest ?? false, [.. handled], notice, draft);
        if (write)
        {
            using var upsert = Create(db, """
                INSERT OR REPLACE INTO cabinet_visits(account,branch,polity,mandate,snapshot,revision,severity,digest,handled)
                VALUES($account,$branch,$country,$mandate,$snapshot,$revision,$severity,$digest,$handled)
                """, tx);
            Bind(upsert);
            upsert.Parameters.AddWithValue("$snapshot", JsonSerializer.Serialize(revision >= version && checkpoint != null ? checkpoint : last));
            upsert.Parameters.AddWithValue("$revision", Math.Max(revision, version));
            upsert.Parameters.AddWithValue("$severity", result.Severity);
            upsert.Parameters.AddWithValue("$digest", result.Digest);
            upsert.Parameters.AddWithValue("$handled", JsonSerializer.Serialize(handled));
            upsert.ExecuteNonQuery();
            tx!.Commit();
        }
        return result;
    }
}
