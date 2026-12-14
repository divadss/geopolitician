using Microsoft.Data.Sqlite;

namespace WorldSim.Tests;

internal static class TestDatabase
{
    internal static void Remove(DirectoryInfo directory, string path)
    {
        // Pooled SQLite handles keep the database open on Windows after disposing the store.
        using var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, DefaultTimeout = 5 }.ToString());
        SqliteConnection.ClearPool(connection);
        directory.Delete(true);
    }
}
