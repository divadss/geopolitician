namespace WorldSim.Data;

public sealed record CabinetDevice(string Endpoint, Guid Account, string Scenario, Guid Branch,
    string Country, long Mandate, string Marker);

public sealed partial class SqliteRunStore
{
    public byte[] PushKey(Func<byte[]> generate)
    {
        using var db = Open();
        using var tx = db.BeginTransaction();
        using var query = Create(db, "SELECT seed FROM cabinet_push_key WHERE singleton=1", tx);
        if (query.ExecuteScalar() is byte[] key) return key;
        var created = generate();
        using var insert = Create(db, "INSERT INTO cabinet_push_key VALUES(1,$seed)", tx);
        insert.Parameters.AddWithValue("$seed", created);
        insert.ExecuteNonQuery();
        tx.Commit();
        return created;
    }

    public List<CabinetDevice> Devices()
    {
        using var db = Open();
        using var query = Create(db, "SELECT endpoint,account,scenario,branch,polity,mandate,marker FROM cabinet_devices");
        using var rows = query.ExecuteReader();
        var result = new List<CabinetDevice>();
        while (rows.Read())
            result.Add(new(rows.GetString(0), Guid.Parse(rows.GetString(1)), rows.GetString(2),
                Guid.Parse(rows.GetString(3)), rows.GetString(4), rows.GetInt64(5), rows.GetString(6)));
        return result;
    }

    public void Subscribe(CabinetDevice device, long now)
    {
        using var db = Open(enforceForeignKeys: true);
        using var cmd = Create(db, """
            INSERT OR REPLACE INTO cabinet_devices VALUES ($endpoint,$account,$world,$branch,$country,$mandate,$marker,$now);
            DELETE FROM cabinet_devices WHERE endpoint IN
                (SELECT endpoint FROM cabinet_devices WHERE account=$account ORDER BY updated DESC,rowid DESC LIMIT -1 OFFSET 5);
            """);
        cmd.Parameters.AddWithValue("$endpoint", device.Endpoint);
        cmd.Parameters.AddWithValue("$account", device.Account.ToString("D"));
        cmd.Parameters.AddWithValue("$world", device.Scenario);
        cmd.Parameters.AddWithValue("$branch", device.Branch.ToString("D"));
        cmd.Parameters.AddWithValue("$country", device.Country);
        cmd.Parameters.AddWithValue("$mandate", device.Mandate);
        cmd.Parameters.AddWithValue("$marker", device.Marker);
        cmd.Parameters.AddWithValue("$now", now);
        cmd.ExecuteNonQuery();
    }

    public void UpdateDevice(Guid account, string endpoint, string? marker, Guid? branch = null, long? mandate = null)
    {
        using var db = Open();
        var action = marker == null ? "DELETE FROM cabinet_devices" : "UPDATE cabinet_devices SET marker=$marker";
        using var cmd = Create(db, action + " WHERE endpoint=$endpoint AND account=$account AND ($branch IS NULL OR (branch=$branch AND mandate=$mandate))");
        if (marker != null) cmd.Parameters.AddWithValue("$marker", marker);
        cmd.Parameters.AddWithValue("$account", account.ToString("D"));
        cmd.Parameters.AddWithValue("$endpoint", endpoint);
        cmd.Parameters.AddWithValue("$branch", (object?)branch?.ToString("D") ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$mandate", (object?)mandate ?? DBNull.Value);
        cmd.ExecuteNonQuery();
    }
}
