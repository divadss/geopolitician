using Microsoft.Data.Sqlite;
using WorldSim.Data;

namespace WorldSim.Tests;

public sealed class AccountTests : IDisposable
{
    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("worldsim-accounts-");
    private static readonly DateOnly FirstDay = new(2026, 12, 11);
    private static readonly DateTimeOffset FirstSignIn = new(2026, 12, 11, 12, 0, 0, TimeSpan.Zero);
    private string Database => Path.Combine(_directory.FullName, "test.db");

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

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        foreach (var file in _directory.EnumerateFiles()) file.Delete();
        _directory.Delete();
    }
}
