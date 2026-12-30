using System.Text.Json;
using Microsoft.Data.Sqlite;
using WorldSim.Core;
using WorldSim.Data;

namespace WorldSim.Tests;

public sealed class AccountTests : IDisposable
{
    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("worldsim-accounts-");
    private static readonly DateOnly FirstDay = new(2026, 12, 11);
    private static readonly DateTimeOffset FirstSignIn = new(2026, 12, 11, 12, 0, 0, TimeSpan.Zero);
    private string Database => Path.Combine(_directory.FullName, "test.db");

    [Fact]
    public void OfflineDevicesKeepOneSigningKeyAndCannotBeRevokedByAnotherAccount()
    {
        using var db = new SqliteRunStore(Database);
        var id = new SqliteAccountStore(db).SignIn("Google", "device-test", "Test", FirstSignIn, FirstDay);
        var key = db.PushKey(() => [1, 2, 3]);
        Assert.Equal(key, db.PushKey(() => throw new InvalidOperationException()));
        var device = new CabinetDevice("https://example.invalid/disabled", id, "world", Guid.NewGuid(), "PS-A", 1, "");
        db.Subscribe(device, 1000);
        db.UpdateDevice(Guid.NewGuid(), device.Endpoint, null);
        db.UpdateDevice(id, device.Endpoint, null, device.Branch, 2);
        Assert.Equal(device, Assert.Single(db.Devices()));
        db.UpdateDevice(id, device.Endpoint, "received");
        Assert.Equal("received", Assert.Single(db.Devices()).Marker);
        db.UpdateDevice(id, device.Endpoint, null);
        Assert.Empty(db.Devices());
    }

    [Fact]
    public void CreditsAccumulateAcrossActiveDaysAndSurviveRestart()
    {
        Guid id;
        using (var database = new SqliteRunStore(Database))
        {
            var store = new SqliteAccountStore(database);
            id = store.SignIn("Google", "123", "Original name", FirstSignIn, FirstDay);
            Assert.Equal(100, store.Visit(id, FirstDay)!.Credits);
            Assert.Equal(id, store.SignIn("Google", "123", "Updated name", FirstSignIn.AddHours(1), FirstDay));
            Assert.Equal(100, store.Visit(id, FirstDay)!.Credits);
        }

        using var reopened = new SqliteRunStore(Database);
        var accounts = new SqliteAccountStore(reopened);
        var nextVisit = accounts.Visit(id, FirstDay.AddDays(7))!;
        Assert.Equal(200, nextVisit.Credits);
        Assert.Equal("Updated name", nextVisit.Name);
        Assert.Equal(FirstSignIn.AddHours(1), nextVisit.LastSignInAt);
        Assert.Equal(200, Assert.Single(accounts.List(0, 10)).Credits);
        Assert.Null(accounts.Visit(Guid.NewGuid(), FirstDay));
    }

    [Fact]
    public async Task AdminEditsAreAtomicAndSeparateFromDailyGrantsAndPayments()
    {
        Guid player;
        using (var database = new SqliteRunStore(Database))
        {
            var store = new SqliteAccountStore(database);
            var admin = store.SignIn("Google", "1", "Admin", FirstSignIn, FirstDay);
            player = store.SignIn("Microsoft", "1", "Player", FirstSignIn, FirstDay);
            Assert.Null(store.SetCredits(Guid.NewGuid(), admin, 100, 0, FirstSignIn).Account);
            Assert.Throws<ArgumentOutOfRangeException>(() => store.SetCredits(player, admin, 100, -1, FirstSignIn));
            Assert.Throws<ArgumentOutOfRangeException>(() => store.SetCredits(player, admin, 100, long.MaxValue, FirstSignIn));
            var changes = await Task.WhenAll(
                Task.Run(() => store.SetCredits(player, admin, 100, 250, FirstSignIn)),
                Task.Run(() => store.SetCredits(player, admin, 100, 400, FirstSignIn)));
            var saved = Assert.Single(changes, result => !result.Conflict).Account!;
            Assert.Equal(saved, Assert.Single(changes, result => result.Conflict).Account);
            Assert.Equal(saved, Assert.Single(store.List(0, 10, "Player")));
            Assert.Equal(saved.Credits, store.Visit(player, FirstDay)!.Credits);
            Assert.Equal(0, store.SetCredits(player, admin, saved.Credits, 0, FirstSignIn).Account!.Credits);
            Assert.Equal(100, store.Visit(admin, FirstDay)!.Credits);
        }

        using var reopened = new SqliteRunStore(Database);
        var accounts = new SqliteAccountStore(reopened);
        var history = accounts.History(player)!;
        Assert.Empty(history.Payments);
        Assert.Equal(100, history.Account.TotalGranted);
        Assert.Equal(-100, history.Account.TotalAdjusted);
        Assert.Equal(0, accounts.Visit(player, FirstDay)!.Credits);
        Assert.Equal(100, accounts.Visit(player, FirstDay.AddDays(1))!.Credits);
    }

    [Fact]
    public async Task ConcurrentSignInsAndVisitsCreateOneAccountAndOneGrantPerDay()
    {
        using var database = new SqliteRunStore(Database);
        var store = new SqliteAccountStore(database);
        var signIns = Enumerable.Range(0, 12).Select(_ => Task.Run(() =>
            store.SignIn("Microsoft", "same-subject", "Player", FirstSignIn, FirstDay)));
        var ids = await Task.WhenAll(signIns);
        var id = Assert.Single(ids.Distinct());
        var visits = Enumerable.Range(0, 12).Select(_ => Task.Run(() => store.Visit(id, FirstDay.AddDays(1))));
        var accounts = await Task.WhenAll(visits);
        Assert.All(accounts, account => Assert.Equal(200, account!.Credits));

        var otherId = store.SignIn("Facebook", "same-subject", "Player", FirstSignIn, FirstDay);
        Assert.NotEqual(id, otherId);
        Assert.Equal(100, store.Visit(otherId, FirstDay)!.Credits);
        var first = Assert.Single(store.List(0, 1));
        var second = Assert.Single(store.List(1, 1));
        Assert.NotEqual(first.Id, second.Id);
        Assert.Empty(store.List(2, 1));
    }

    [Fact]
    public void DirectorySearchAndHistoryDoNotGrantCreditsOrExposeAnotherAccount()
    {
        using var database = new SqliteRunStore(Database);
        var store = new SqliteAccountStore(database);
        var a = store.SignIn("Google", "private-1", "Šárka", FirstSignIn, FirstDay);
        var b = store.SignIn("Microsoft", "private-2", "Šárka", FirstSignIn, FirstDay);
        Assert.Equal(2, store.List(0, 50, "  šÁR ").Count);
        Assert.Equal(a, Assert.Single(store.List(0, 50, "google")).Id);
        Assert.Equal(b, Assert.Single(store.List(0, 50, b.ToString("D"))).Id);
        Assert.Empty(store.List(0, 50, "private-1"));
        Assert.Empty(store.List(0, 50, "%"));
        Assert.Null(store.History(Guid.NewGuid()));
        var empty = store.History(b)!;
        Assert.Empty(empty.Payments);
        Assert.Null(empty.NextBefore);
        Assert.Equal(0, empty.Account.TotalSpent);
        Assert.Equal(100, empty.Account.Credits);
        Assert.Equal(200, store.Visit(b, FirstDay.AddDays(1))!.Credits);
    }

    [Fact]
    public void OlderPaymentsStayInOrderAcrossWorldsWhenNewPurchasesArrive()
    {
        using var database = new SqliteRunStore(Database);
        var store = new SqliteAccountStore(database);
        var id = store.SignIn("Google", "test", "Player", FirstSignIn, FirstDay);
        using var db = new SqliteConnection("Data Source=" + Database);
        db.Open();
        void Pay(int index)
        {
            var order = new InterventionOrder(Guid.NewGuid(), Guid.NewGuid(), "CZE", "opinion", 2, -1, 1, Partner: "FJI");
            var receipt = new InterventionReceipt($"paid-{index}", new(2000, 1, 1), index,
                index == 1 ? "old-world" : "world-2000", order, false, [new("opinion", 5, 4.98, "b.")]);
            using var command = db.CreateCommand();
            command.CommandText = "INSERT INTO credit_spend VALUES ($id, $request, 2, $receipt, $time)";
            command.Parameters.AddWithValue("$id", id.ToString("D"));
            command.Parameters.AddWithValue("$request", order.Id.ToString("D"));
            // The oldest receipt predates the optional display names.
            command.Parameters.AddWithValue("$receipt", index == 1
                ? JsonSerializer.Serialize(new
                {
                    receipt.EventId,
                    receipt.Date,
                    receipt.Revision,
                    receipt.World,
                    receipt.Order,
                    receipt.DeclaresWar,
                    receipt.Changes
                })
                : JsonSerializer.Serialize(receipt));
            command.Parameters.AddWithValue("$time", FirstSignIn);
            command.ExecuteNonQuery();
        }

        for (int i = 1; i <= 21; i++) Pay(i);
        var latest = store.History(id)!;
        Assert.Equal(20, latest.Payments.Count);
        Assert.Equal("paid-21", latest.Payments[0].Receipt.EventId);
        Assert.Equal(58, latest.Account.Credits);
        Assert.NotNull(latest.NextBefore);
        Pay(22);
        var older = store.History(id, latest.NextBefore)!;
        Assert.Null(older.NextBefore);
        var last = Assert.Single(older.Payments);
        Assert.Equal(FirstSignIn, last.AppliedAt);
        Assert.Equal("old-world", last.Receipt.World);
        Assert.Equal("paid-1", last.Receipt.EventId);
        Assert.Equal(44, older.Account.TotalSpent);
        Assert.Equal(56, older.Account.Credits);
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        foreach (var file in _directory.EnumerateFiles()) file.Delete();
        _directory.Delete();
    }
}
