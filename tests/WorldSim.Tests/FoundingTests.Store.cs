using Microsoft.Data.Sqlite;
using WorldSim.Application;
using WorldSim.Core;
using WorldSim.Data;

namespace WorldSim.Tests;

public sealed partial class FoundingTests
{
    private sealed class Registry : IDisposable
    {
        private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory();
        private string Database => Path.Combine(_directory.FullName, "test.db");
        public SqliteRunStore Store { get; private set; }
        public SqliteAccountStore Accounts { get; private set; }
        public WorldRunner Runner { get; private set; }

        public Registry()
        {
            Store = new(Database);
            Accounts = new(Store);
            Runner = new(Scenario, Store, TimeProvider.System);
            Runner.Execute(new(Guid.NewGuid(), "play", null));
        }

        public Guid Account(string user, int days = 10)
        {
            var day = new DateOnly(2026, 12, 1);
            var id = Accounts.SignIn("test", user, user, DateTimeOffset.UtcNow, day);
            for (var i = 1; i < days; i++) Accounts.Visit(id, day.AddDays(i));
            return id;
        }

        public FoundingOrder Proposal(StateDraft? draft = null)
        {
            var request = draft ?? Prague;
            var quote = Runner.FoundingMarketFor(Runner.Current, request.Region, []).Quote(request, 1);
            return new(Guid.NewGuid(), Runner.Current.BranchId, quote.Draft, quote.Credits, quote.Version, quote.Effective, quote.Settlement);
        }

        public void Reopen(bool corrupt = false)
        {
            Store.Dispose();
            if (corrupt)
            {
                using var db = new SqliteConnection("Data Source=" + Database);
                db.Open();
                using var update = db.CreateCommand();
                update.CommandText = "UPDATE runs SET payload=X'00'";
                update.ExecuteNonQuery();
                SqliteConnection.ClearPool(db);
            }
            Store = new(Database);
            Accounts = new(Store);
            Runner = new(Scenario, Store, TimeProvider.System);
        }

        public void Dispose()
        {
            Store.Dispose();
            using var db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = Database, DefaultTimeout = 5 }.ToString());
            SqliteConnection.ClearPool(db);
            _directory.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task SimultaneousClaimsReserveOnceAndSurviveRecovery()
    {
        using var reg = new Registry();
        var first = reg.Account("first");
        var second = reg.Account("second");
        var request = reg.Proposal();
        var results = await Task.WhenAll(new[] { first, second }.Select(account => Task.Run(() =>
        {
            try { return (account, claim: (FoundingReceipt?)reg.Runner.ReserveState(account, request, [])); }
            catch (InvalidOperationException) { return (account, claim: null); }
        })));
        var (winner, receipt) = Assert.Single(results, x => x.claim != null);
        var other = winner == first ? second : first;
        Assert.Equal(1000, reg.Accounts.History(other)!.Account.Credits);
        Assert.Null(reg.Store.Founding(other));
        Assert.Equal(receipt, reg.Runner.ReserveState(winner, request, []));
        Assert.Throws<InvalidOperationException>(() => reg.Runner.ReserveState(winner, request with { Id = Guid.NewGuid() }, []));
        Assert.Throws<InvalidOperationException>(() => reg.Runner.ReserveState(winner, request with { Credits = 25 }, []));
        Assert.Throws<InvalidOperationException>(() => reg.Runner.Intervene(winner,
            new(Guid.NewGuid(), request.Branch, "AUT", "support", 100, 1, 1), false));
        reg.Reopen(corrupt: true);
        var ledger = reg.Accounts.History(winner)!;
        Assert.Equal(0, ledger.Account.Credits);
        Assert.Equal(1000, ledger.Account.Reserved);
        Assert.Empty(ledger.Payments);
        Assert.Equal(receipt, reg.Store.Founding(winner));
        Assert.Equal(receipt, reg.Runner.ReserveState(winner, request, []));
        var state = Assert.Single(reg.Runner.Current.World.PlayerStates!.States);
        Assert.Equal(receipt!.StateId, state.Id);
        Assert.Equal("Preparing", state.Status);
        Assert.Equal(request.Effective, state.Effective);
        Assert.Equal(Prague.Name, state.Name);
    }

    [Fact]
    public void StaleOrUnaffordableTermsDoNotClaimTheAccountOrChangeTheWorld()
    {
        using var reg = new Registry();
        var account = reg.Account("first", 1);
        var request = reg.Proposal();
        var before = reg.Runner.Current;
        Assert.Throws<InvalidOperationException>(() => reg.Runner.ReserveState(account, request, []));
        Assert.Equal(account, reg.Account("first"));
        foreach (var stale in new[] { request with { Branch = Guid.NewGuid() }, request with { Settlement = "" },
            request with { Credits = 100 }, request with { Version = 3 }, request with { Effective = before.World.Date } })
            Assert.Throws<InvalidOperationException>(() => reg.Runner.ReserveState(account, stale, []));
        Assert.Same(before, reg.Runner.Current);
        Assert.Null(reg.Store.Founding(account));
        Assert.Equal(1000, reg.Accounts.History(account)!.Account.Credits);
        reg.Runner.Execute(new(Guid.NewGuid(), "pause", null));
        Assert.Throws<InvalidOperationException>(() => reg.Runner.ReserveState(account, request, []));
        reg.Runner.Execute(new(Guid.NewGuid(), "play", null));
        Assert.Equal("Preparing", reg.Runner.ReserveState(account, request, []).Status);
    }
}
