using System.Collections.Immutable;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using WorldSim.Application;
using WorldSim.Core;
using WorldSim.Data;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed class DayQueueTests : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("day-queue-");
    private readonly TestClock _clock = new();
    private SqliteRunStore Open(string name = "world") => new(Path.Join(_root.FullName, name + ".db"));
    private static Scenario Scenario => WorldTestData.Opening;
    private static readonly DateOnly Today = new(2026, 12, 1);

    private sealed class TestClock : TimeProvider
    {
        public override long TimestampFrequency => 1000;
        internal long Now { get; set; }
        public override long GetTimestamp() => Now;
    }

    private static void Command(WorldRunner runner, string kind, int? speed = null) =>
        runner.Execute(new(Guid.NewGuid(), kind, speed));

    private WorldRunner Start(SqliteRunStore db)
    {
        var runner = new WorldRunner(Scenario, db, _clock);
        Command(runner, "speed", 60);
        Command(runner, "play");
        return runner;
    }

    private void Seal(WorldRunner runner)
    {
        var world = runner.Current.World;
        _clock.Now += 990;
        Assert.False(runner.Tick());
        Assert.Same(world, runner.Current.World);
    }

    private static Guid Account(SqliteAccountStore accounts, string name) =>
        accounts.SignIn("test", name, name, DateTimeOffset.UtcNow, Today);

    [Fact]
    public void PaidQueueIsPrivateReservedOrderedAndSurvivesRestartBeforeAndAfterPublication()
    {
        Guid a, b;
        InterventionOrder first, second;
        using (var db = Open())
        {
            var accounts = new SqliteAccountStore(db);
            a = Account(accounts, "first");
            b = Account(accounts, "second");
            var runner = Start(db);
            var opening = runner.Current;
            Seal(runner);
            first = new(Guid.NewGuid(), opening.BranchId, "CZE", "support", 100, 1, 1);
            second = first with { Id = Guid.NewGuid(), Direction = -1 };
            var ticket = Assert.IsType<QueueStatus>(runner.Submit(a, first));
            Assert.Null(ticket.Receipt);
            Assert.Equal(ticket, runner.Submit(a, first));
            Assert.Null(runner.Status(b, first.Id));
            Assert.Throws<InvalidOperationException>(() => runner.Submit(a, first with { Direction = -1 }));
            Assert.Throws<InvalidOperationException>(() => runner.Submit(a, first with { Id = Guid.NewGuid() }));
            Assert.IsType<QueueStatus>(runner.Submit(b, second));
            Assert.Same(opening.World, runner.Current.World);
            Assert.Equal(0, accounts.Visit(a, Today)!.Credits);
            Assert.Equal(100, accounts.History(a)!.Account.Reserved);
            Assert.Empty(db.Spending(a, 0));
            Assert.Equal(new[] { first.Id, second.Id }, ((IPendingOrderStore)db).Waiting(opening.BranchId).Select(p => p.Id));
            runner.Flush();
        }
        using (var db = Open())
        {
            var runner = new WorldRunner(Scenario, db, _clock);
            _clock.Now += 10;
            Assert.True(runner.Tick());
            Assert.Equal(Scenario.Start.AddDays(1), runner.Current.World.Date);
            // Simulate process loss after publication and before draining.
            Assert.Empty(db.Spending(a, 0));
        }
        using (var db = Open())
        {
            var runner = new WorldRunner(Scenario, db, _clock);
            Assert.True(runner.Tick());
            Assert.False(runner.Tick());
            var payment = Assert.Single(db.Spending(a, 0));
            Assert.Equal(Scenario.Start.AddDays(1), payment.Date);
            Assert.Equal(payment.Revision + 1, Assert.Single(db.Spending(b, 0)).Revision);
            Assert.Empty(((IPendingOrderStore)db).Waiting(first.Branch));
            var receipt = Assert.IsType<QueueStatus>(runner.Submit(a, first));
            Assert.Equal(payment.EventId, receipt.Receipt!.Value.GetProperty("eventId").GetString());
            Assert.Equal(0, new SqliteAccountStore(db).History(a)!.Account.Reserved);
            Assert.Single(db.Spending(a, 0));
        }
    }

    [Fact]
    public async Task TwentyConcurrentOrdersMatchSequentialSettlementOnTheNextDay()
    {
        using var db = Open();
        var accounts = new SqliteAccountStore(db);
        var runner = Start(db);
        var opening = runner.Current;
        var players = Enumerable.Range(0, 20).Select(i => (
            User: Account(accounts, $"player{i}"),
            Order: new InterventionOrder(Guid.NewGuid(), opening.BranchId, "CZE", "support", 100, i % 2 == 0 ? 1 : -1, 1)
        )).ToArray();
        Seal(runner);
        var tickets = await Task.WhenAll(players.Select(p => Task.Run(() => runner.Submit(p.User, p.Order))));
        Assert.All(tickets, t => Assert.IsType<QueueStatus>(t));
        var accepted = ((IPendingOrderStore)db).Waiting(opening.BranchId);
        Assert.Equal(players.Length, accepted.Count);
        Assert.Same(opening.World, runner.Current.World);
        Command(runner, "pause");
        var step = new WorldCommand(Guid.NewGuid(), "step", null);
        var published = runner.Execute(step);
        Assert.Equal(published, runner.Execute(step));
        var reference = new WorldEngine(Scenario);
        var expected = reference.Advance(opening.World, opening.ShockEnabled);
        var rules = db.Rules(Scenario.Id);
        foreach (var queued in accepted)
        {
            var plan = reference.Intervene(expected, queued.Paid!, rules);
            var paid = Assert.Single(db.Spending(queued.Account, 0));
            Assert.Equal(paid.EventId, runner.Status(queued.Account, queued.Id)!.Receipt!.Value.GetProperty("eventId").GetString());
            Assert.Equal(plan.Receipt.Changes, paid.Changes);
            // Each calculation creates a fresh audit GUID. Match it to the real
            // payment and compare every other field, including the event text.
            Assert.Equal(plan.Receipt with { EventId = paid.EventId, Changes = paid.Changes }, paid);
            var entry = Assert.Single(plan.World.Events);
            expected = plan.World with { Events = [entry with { Id = paid.EventId }] };
        }
        Assert.True(JsonElement.DeepEquals(JsonSerializer.SerializeToElement(expected, ScenarioLoader.JsonOptions),
            JsonSerializer.SerializeToElement(runner.Current.World, ScenarioLoader.JsonOptions)));
    }

    [Fact]
    public void RejectedQuoteReturnsTheReservationAndNeverRetriesAsANewPurchase()
    {
        using var db = Open();
        var accounts = new SqliteAccountStore(db);
        var account = Account(accounts, "payer");
        var runner = Start(db);
        var order = new InterventionOrder(Guid.NewGuid(), runner.Current.BranchId, "CZE", "support", 100, 1, 1);
        Seal(runner);
        Assert.IsType<QueueStatus>(runner.Submit(account, order));
        db.ChangeRules(Scenario.Id, new(false, 1, []));
        _clock.Now += 10;
        Assert.True(runner.Tick());
        runner.Tick();
        var ticket = Assert.IsType<QueueStatus>(runner.Submit(account, order));
        Assert.NotNull(ticket.Failure);
        Assert.Null(ticket.Receipt);
        Assert.Empty(db.Spending(account, 0));
        Assert.Equal(100, accounts.Visit(account, Today)!.Credits);
        Assert.Empty(((IPendingOrderStore)db).Waiting(order.Branch));
    }

    private sealed class TestPlaces : IFoundingPlaces
    {
        public ImmutableArray<string> CitiesFor(string map, string? region) => [];
        public IEnumerable<string> Names => [];
    }

    [Fact]
    public void CompetingFoundingsTransferOnlyTheWinningHoldToTheState()
    {
        using var db = Open();
        var accounts = new SqliteAccountStore(db);
        var first = Account(accounts, "first");
        var second = Account(accounts, "second");
        var admin = Account(accounts, "admin");
        var runner = new WorldRunner(Scenario, db, _clock, new TestPlaces());
        Command(runner, "speed", 60);
        Command(runner, "play");
        var draft = new StateDraft("CZE", "CZ-10", "vote", "parliament", "Vltavská země",
            new("wedge", "EABE6A", "953E34", "F9F4E3"));
        var quote = runner.FoundingMarketFor(runner.Current, draft.Region, []).Quote(draft, 1);
        var order = new FoundingOrder(Guid.NewGuid(), runner.Current.BranchId, quote.Draft, quote.Credits,
            quote.Version, quote.Effective, quote.Settlement, true);
        accounts.SetCredits(first, admin, 100, quote.Credits, DateTimeOffset.UtcNow);
        accounts.SetCredits(second, admin, 100, quote.Credits, DateTimeOffset.UtcNow);
        Seal(runner);
        Assert.IsType<QueueStatus>(runner.Submit(first, order));
        Assert.IsType<QueueStatus>(runner.Submit(second, order));
        _clock.Now += 10;
        runner.Tick();
        runner.Tick();
        Assert.NotNull(runner.Status(first, order.Id)!.Receipt);
        Assert.NotNull(runner.Status(second, order.Id)!.Failure);
        Assert.Equal(quote.Credits, accounts.History(first)!.Account.Reserved);
        Assert.Equal(quote.Credits, accounts.Visit(second, Today)!.Credits);
        Assert.Empty(db.Spending(first, 0));
        Assert.Empty(db.Spending(second, 0));
    }

    [Fact]
    public void CabinetOrderRetainsFilingDateAndCannotOutliveItsSeat()
    {
        using var db = Open();
        var accounts = new SqliteAccountStore(db);
        var leader = Account(accounts, "leader");
        var admin = Account(accounts, "admin");
        var runner = Start(db);
        Command(runner, "pause");
        Command(runner, "month");
        Command(runner, "play");
        var offer = GovernmentMarket.Offers(Scenario, runner.Current.World, runner.StateTariff, "AUT").Single();
        var job = offer.Offices.Single(x => x.Role == GovernmentMarket.Executive);
        accounts.SetCredits(leader, admin, 100, job.Credits, DateTimeOffset.UtcNow);
        var branch = runner.Current.BranchId;
        var purchase = new SeatOrder(Guid.NewGuid(), branch, offer.Country, job.Role, offer.Term, offer.Form, job.Party, job.Credits, 1);
        Seal(runner);
        Assert.IsType<QueueStatus>(runner.Submit(leader, purchase));
        _clock.Now += 10;
        runner.Tick();
        runner.Tick();
        var seat = Assert.IsType<SeatReceipt>(((IFoundingStore)db).Appointment(leader, purchase.Id));
        var player = runner.Current.World.PlayerStates!.Find(offer.Country)!;
        var order = new PlayerOrder(Guid.NewGuid(), branch, offer.Country, player.Office!.Leader.Mandate, "acknowledge", Seat: seat.Seat);
        var submitted = runner.Current.World.Date;
        Seal(runner);
        Assert.Throws<InvalidOperationException>(() => runner.Submit(admin, order));
        Assert.IsType<QueueStatus>(runner.Submit(leader, order));
        var exit = new CareerExit(branch, offer.Country, seat.Seat.ToString("D"), Guid.NewGuid());
        Assert.IsType<QueueStatus>(runner.Submit(leader, exit));
        var late = order with { Id = Guid.NewGuid() };
        Assert.IsType<QueueStatus>(runner.Submit(leader, late));
        _clock.Now += 10;
        runner.Tick();
        runner.Tick();
        Assert.Equal(submitted, ((IFoundingStore)db).Order(leader, order)!.Submitted);
        Assert.NotNull(runner.Status(leader, exit.Request!.Value)!.Receipt);
        Assert.NotNull(runner.Status(leader, late.Id)!.Failure);
        Assert.Single(db.Spending(leader, 0));
    }

    [Fact]
    public void PausingKeepsTheDayPrivateAndCatchUpPreservesTheClockAndState()
    {
        var scenario = ScenarioLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "fixtures", "laboratory.json"));
        using var db = Open();
        var runner = new WorldRunner(scenario, db, _clock);
        Command(runner, "speed", 60);
        Command(runner, "play");
        var initial = runner.Current.World;
        Seal(runner);
        Command(runner, "pause");
        _clock.Now += 30_000;
        Assert.False(runner.Tick());
        Assert.Equal(initial.Date, db.Load(scenario.Id, scenario.SaveGeneration).State!.World.Date);
        Command(runner, "play");
        _clock.Now += 2450;
        runner.Tick();
        runner.Tick();
        var engine = new WorldEngine(scenario);
        var expected = initial;
        for (int i = 0; i < 3; i++) expected = engine.Advance(expected, true);
        Assert.Equal(JsonSerializer.Serialize(expected, ScenarioLoader.JsonOptions),
            JsonSerializer.Serialize(runner.Current.World, ScenarioLoader.JsonOptions));
        Assert.Equal(SimulationClock.Day * 44 / 100, runner.Current.ClockRemainder);
    }

    public void Dispose()
    {
        using var connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = Path.Join(_root.FullName, "world.db"),
            DefaultTimeout = 5
        }.ToString());
        SqliteConnection.ClearPool(connection);
        _root.Delete(recursive: true);
    }
}
