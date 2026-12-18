using Microsoft.Data.Sqlite;
using WorldSim.Application;
using WorldSim.Core;
using WorldSim.Data;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Theory]
    [InlineData("USA", "PRI")]
    [InlineData("CHN", "HKG")]
    public void PopulationPurchaseRecalculatesRegionalWeights(string country, string region)
    {
        var world = new WorldEngine(Scenario).Intervene(February.Value,
            new(Guid.NewGuid(), Guid.NewGuid(), country, "population", 1_000, 1, 1, Region: region),
            new(true, 1, [])).World;
        var ids = Scenario.Countries.Single(c => c.Id == country).Regions.Select(r => r.Id).ToHashSet();
        var rows = world.Regions.Where(r => ids.Contains(r.Id)).ToList();
        var workers = rows.Sum(r => r.Accounts!.LaborForce!.Value);
        var employed = rows.Sum(r => r.Employment * r.Accounts!.LaborForce!.Value);
        var nation = world.Countries.Single(c => c.Id == country);
        var report = nation.EconomyReport!;
        var d = nation.Development!;
        Assert.Equal(workers, report.Labour.Workforce, 5);
        Assert.Equal(workers - employed, report.Labour.Unemployed, 5);
        Assert.Equal(employed / workers, d.Observation.Employment, 10);
        Assert.Equal(d.Observation.Population, d.Ages.WorkingAge + d.Ages.Seniors + d.Ages.Children);
        var before = February.Value.Countries.Single(c => c.Id == country);
        Assert.Equal(before.EconomyReport!.RealPerCapita * before.Development!.Observation.Population /
            d.Observation.Population, report.RealPerCapita, 5);
    }

    [Fact]
    public void PurchasedVacanciesAffectHiringThenFade()
    {
        var engine = new WorldEngine(Scenario);
        var baseline = February.Value;
        var purchase = engine.Intervene(baseline,
            new(Guid.NewGuid(), Guid.NewGuid(), "USA", "vacancies", 1_000, 1, 1), new(true, 1, []));
        var paid = purchase.World;
        static LabourMarket Labour(WorldState world) => world.Countries.Single(c => c.Id == "USA").EconomyReport!.Labour;
        var impulse = Labour(paid).HiringAdjustment;
        Assert.True(impulse > 0);
        Assert.Equal(Labour(baseline).Vacancies + impulse * Labour(baseline).Workforce, Labour(paid).Vacancies, 6);
        for (var month = 1; month <= 3; month++)
        {
            do
            {
                baseline = engine.Advance(baseline, true);
                paid = engine.Advance(paid, true);
            } while (paid.Date.Day != 1);
            Assert.Equal(impulse / (1 << month), Labour(paid).HiringAdjustment, 12);
            if (month == 1) Assert.True(Labour(paid).Unemployed < Labour(baseline).Unemployed);
        }
    }

    [Fact]
    public void PaymentsOnCheckpointDayStayOutsideTheEarlierArchive()
    {
        var directory = Directory.CreateTempSubdirectory("worldsim-archive-");
        var path = Path.Combine(directory.FullName, "snapshot.db");
        try
        {
            using var store = new SqliteRunStore(path);
            var accounts = new SqliteAccountStore(store);
            var day = new DateOnly(2026, 12, 12);
            var alice = accounts.SignIn("test", "1", "Alice", DateTimeOffset.UtcNow, day);
            var bob = accounts.SignIn("test", "2", "Bob", DateTimeOffset.UtcNow, day);
            var runner = new WorldRunner(Scenario, store, TimeProvider.System);
            var branch = runner.Current.BranchId;
            runner.Execute(new(Guid.NewGuid(), "play", null));
            var order = new InterventionOrder(Guid.NewGuid(), branch, "CZE", "support", 100, 1, 1);
            var first = runner.Intervene(alice, order, false);
            var second = runner.Intervene(bob, order with { Id = Guid.NewGuid() }, false);
            Assert.Null(store.Receipt(bob, order.Id));
            Assert.Equal(first.EventId, runner.Intervene(alice, order, false).EventId);
            Assert.Single(store.Spending(alice, 0));
            Assert.Equal(0, accounts.Visit(alice, day)!.Credits);

            var reloaded = new WorldRunner(Scenario, store, TimeProvider.System);
            var archive = reloaded.Checkpoint(Scenario.Start)!.World;
            Assert.True(archive.Revision < first.Revision);
            Assert.Equal(first.Changes[0].Before, archive.Countries.Single(c => c.Id == "CZE").GovernmentSupport);
            Assert.Empty(store.PlayerEvents(branch, "CZE", archive.Date, 0, archive.Revision));
            Assert.Null(reloaded.Event(first.EventId, archive.Revision));
            Assert.DoesNotContain(reloaded.Events(archive.Date, archive.Revision), e => e.Type == "player_intervention");
            Assert.Equal(first.EventId, Assert.Single(store.PlayerEvents(branch, "CZE", archive.Date, 0, first.Revision)).Id);
            Assert.Equal(2, store.PlayerEvents(branch, "CZE", archive.Date, 0, second.Revision).Count);

            var child = new WorldEvent("test-child", "followup", archive.Date, "CZE", null, "", "", first.EventId);
            var later = child with { Id = "test-later", CauseId = child.Id, Date = archive.Date.AddDays(1) };
            store.Commit(runner.Current, [], [child, later], eventRevisions: [first.Revision, second.Revision]);
            Assert.Empty(store.Consequences(branch, first.EventId, archive.Date, archive.Revision));
            Assert.Equal(child, Assert.Single(store.Consequences(branch, first.EventId, archive.Date, second.Revision)));
            Assert.Equal(new[] { child, later }, store.Consequences(branch, first.EventId, later.Date, second.Revision));
            Assert.Empty(store.Consequences(branch, second.EventId, later.Date, second.Revision));

            var next = Scenario with { SaveGeneration = Scenario.SaveGeneration + 1 };
            var reset = new WorldRunner(next, store, TimeProvider.System);
            Assert.NotEqual(branch, reset.Current.BranchId);
            Assert.Equal(Scenario.Start, reset.Current.World.Date);
            Assert.True(reset.Current.Paused);
            Assert.Equal(0, accounts.Visit(alice, day)!.Credits);
            Assert.Single(store.Spending(alice, 0));
            Assert.Empty(store.CheckpointDates(branch));
            Assert.Equal(reset.Current.BranchId, new WorldRunner(next, store, TimeProvider.System).Current.BranchId);
        }
        finally { TestDatabase.Remove(directory, path); }
    }

    [Fact]
    public void RecoveryRemovesUndoneTradeEventFromTheSameDay()
    {
        var scenario = ScenarioLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "scenarios", "10-m4-laboratory.json"));
        var directory = Directory.CreateTempSubdirectory("worldsim-recovery-");
        var path = Path.Combine(directory.FullName, "save.db");
        try
        {
            WorldCommand order;
            long previous;
            using (var store = new SqliteRunStore(path))
            {
                var runner = new WorldRunner(scenario, store, TimeProvider.System);
                runner.Execute(new(Guid.NewGuid(), "month", null));
                previous = runner.Current.World.Revision;
                order = new(Guid.NewGuid(), "trade-request", null, Trade: new("VES", "bay-certification", previous));
                runner.Execute(order);
            }
            using var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString());
            connection.Open();
            using var damage = new SqliteCommand("UPDATE runs SET payload=X'00';", connection);
            Assert.Equal(1, damage.ExecuteNonQuery());
            using var reopened = new SqliteRunStore(path);
            var restored = new WorldRunner(scenario, reopened, TimeProvider.System);
            Assert.Equal(previous, restored.Current.World.Revision);
            Assert.Null(restored.Event("trade-case-bay-certification"));
            Assert.Null(reopened.ReadCommand(restored.Current.BranchId, order.Id));
            var result = restored.Execute(order);
            Assert.Equal(result, restored.Execute(order));
            Assert.Single(restored.Events(result.Date), e => e.Id == "trade-case-bay-certification");
        }
        finally { TestDatabase.Remove(directory, path); }
    }
}
