using System.Diagnostics.Metrics;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Data.Sqlite;
using WorldSim.Application;
using WorldSim.Core;
using WorldSim.Data;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed class WorldTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("worldsim-tests-").FullName;

    [Fact]
    public void LeapYearCountsEveryDay()
    {
        var engine = new WorldEngine(Scenario());
        var world = engine.Create();
        for (var index = 0; index < 366; index++)
        {
            world = engine.Advance(world, true);
        }
        Assert.Equal(new DateOnly(2001, 1, 1), world.Date);
        Assert.Equal(366, world.Revision);
    }

    [Fact]
    public void CzechPopulationCountsEveryAdm1Once()
    {
        var scenario = ScenarioLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "scenarios", "00-world.json"));
        var czechia = Assert.Single(scenario.Countries, country => country.Id == "CZE");
        Assert.Equal(14, czechia.Regions.Length);
        Assert.Single(czechia.Regions, region => region.Id == "CZ-10");
        Assert.Single(czechia.Regions, region => region.Id == "CZ-20");
        Assert.Equal(10_255_063, czechia.Regions.Sum(region => region.Population));
    }

    [Theory]
    [InlineData("CZE", "CZ-10", 14, 492708, 1984831)]
    [InlineData("SVK", "SK-BL", 8, 5790.74, 22368.58)]
    public void RegionalGdpAllocatesTheEntireDomesticOpeningOutput(string id, string capital, int count,
        double publishedCapital, double publishedTotal)
    {
        var scenario = ScenarioLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "scenarios", "00-world.json"));
        var country = Assert.Single(scenario.Countries, item => item.Id == id);
        Assert.Equal(count, country.Regions.Length);
        var original = Assert.IsAssignableFrom<IReadOnlyDictionary<string, double>>(scenario.OriginalRegionalOutput);
        Assert.Equal(556, original.Count);

        var openingOutput = country.Regions.Sum(region => region.MonthlyOutputMillions);
        Assert.Equal(country.Regions.Sum(region => original[region.Id]), openingOutput, 8);
        var world = new WorldEngine(scenario).Create();
        var capitalOutput = Assert.Single(world.Regions, region => region.Id == capital).NominalOutput;
        Assert.Equal(publishedCapital / publishedTotal, capitalOutput / openingOutput, 10);
        Assert.True(capitalOutput > original[capital]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RegionalGdpRestartsKeepTheirOriginalProductionBaseline(bool legacy)
    {
        const string capital = "CZ-10";
        var calibrated = ScenarioLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "scenarios", "00-world.json"));
        var original = Assert.IsAssignableFrom<IReadOnlyDictionary<string, double>>(calibrated.OriginalRegionalOutput);
        var uncalibrated = calibrated with
        {
            OriginalRegionalOutput = null,
            Countries = [.. calibrated.Countries.Select(country => country with
            {
                Regions = [.. country.Regions.Select(region => region with
                {
                    MonthlyOutputMillions = original.GetValueOrDefault(region.Id, region.MonthlyOutputMillions)
                })]
            })]
        };
        var baseline = legacy ? uncalibrated : calibrated;
        var openingOutput = baseline.Countries.SelectMany(country => country.Regions)
            .Single(region => region.Id == capital).MonthlyOutputMillions;

        using var store = Store();
        var first = new WorldRunner(baseline, store, new ManualClock());
        Run(first, "month");
        var saved = first.Current;
        Assert.Equal(legacy, saved.OpeningRegionalOutput is null);

        var reopened = new WorldRunner(legacy ? calibrated : uncalibrated, store, new ManualClock());
        Assert.Equal(saved.BranchId, reopened.Current.BranchId);
        Assert.Equal(saved.World.Date, reopened.Current.World.Date);
        Assert.Equal(openingOutput, reopened.Scenario.Countries.SelectMany(country => country.Regions)
            .Single(region => region.Id == capital).MonthlyOutputMillions);
        Assert.Equal(openingOutput, reopened.Checkpoint(baseline.Start)!.World.Regions
            .Single(region => region.Id == capital).NominalOutput);

        var engine = new WorldEngine(baseline);
        var expected = saved.World;
        do
        {
            expected = engine.Advance(expected, saved.ShockEnabled);
        } while (expected.Date.Day != 1);
        Run(reopened, "month");
        var settled = reopened.Current.World.Regions.Single(region => region.Id == capital);
        Assert.NotNull(settled.Accounts);
        Assert.Equal(expected.Regions.Single(region => region.Id == capital).NominalOutput, settled.NominalOutput, 8);
    }

    [Fact]
    public void EuroConversionStartsOnTheGreekAdoptionDate()
    {
        var scenario = ScenarioLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "scenarios", "00-world.json"));
        var engine = new WorldEngine(scenario);
        var opening = engine.Create();
        var drachma = Assert.Single(opening.Currencies, currency => currency.Id == "GRD");
        var euro = Assert.Single(opening.Currencies, currency => currency.Id == "EUR");
        Assert.NotEqual(euro.UnitsPerDollar * 340.75, drachma.UnitsPerDollar);
        var members = opening.Europe!.Countries.ToDictionary();
        members["GRC"] = members["GRC"] with { Euro = true, EuroSince = new(2001, 1, 1), EuroRatio = 340.75 };
        var december = opening with
        {
            Date = new DateOnly(2000, 12, 30),
            Europe = opening.Europe with { Countries = members }
        };
        var before = engine.Advance(december, shockEnabled: false);
        Assert.Equal(drachma, Assert.Single(before.Currencies, currency => currency.Id == "GRD"));

        var adopted = engine.Advance(before, shockEnabled: false);
        Assert.Equal(new DateOnly(2001, 1, 1), adopted.Date);
        var settledEuro = Assert.Single(adopted.Currencies, currency => currency.Id == "EUR");
        var settledDrachma = Assert.Single(adopted.Currencies, currency => currency.Id == "GRD");
        Assert.Equal(settledEuro.UnitsPerDollar * 340.75, settledDrachma.UnitsPerDollar, 10);
        Assert.Equal(settledEuro.PolicyRate, settledDrachma.PolicyRate);
        Assert.Equal(settledEuro.TransmittedRate, settledDrachma.TransmittedRate);
        var february = engine.Advance(adopted with { Date = new(2001, 1, 31) }, shockEnabled: false);
        var units = scenario.Countries.SelectMany((country, i) => country.Regions.Select(_ =>
            (country.CurrencyId, Openness: EconomicFinance.FinancialOpenness(adopted.Countries[i])))).ToArray();
        double change = 0, total = 0, openness = 0;
        for (var index = 0; index < units.Length; index++)
        {
            if (units[index].CurrencyId is not ("EUR" or "GRD")) continue;
            var old = adopted.Regions[index];
            var weight = old.Accounts!.Expenditure.HouseholdConsumption / (units[index].CurrencyId == "GRD" ? 340.75 : 1);
            openness += weight * units[index].Openness;
            change += weight * (february.Regions[index].PriceIndex / old.PriceIndex - 1);
            total += weight;
        }
        var effective = february.Currencies.Single(currency => currency.Id == "EUR");
        var usd = adopted.Currencies.Single(currency => currency.Id == "USD");
        var rateEffect = MarketDynamics.InterestRateEffect(settledEuro.PolicyRate - usd.PolicyRate, openness / total);
        // January belongs to the common policy, including the new member's
        // previous payment balance even though its books remain in drachmas.
        var area = scenario.Countries.Index().Where(row => row.Item.CurrencyId is "EUR" or "GRD")
            .Select(row => adopted.Countries[row.Index]).ToArray();
        var pressure = area.Sum(c => c.Development!.Observation.NominalOutputUsd * c.EconomyReport!.External.ExchangePressure)
            / area.Sum(c => c.Development!.Observation.NominalOutputUsd);
        var effect = MarketDynamics.ExchangePressureResponse * pressure;
        Assert.Equal(settledEuro.UnitsPerDollar * Math.Clamp((1 + change / total) / (1 + 0.02 / 12) + rateEffect + effect, 0.98, 1.02),
            effective.UnitsPerDollar, 10);
        Assert.Equal(effective.PolicyRate, february.Currencies.Single(currency => currency.Id == "GRD").PolicyRate);

        string[] legacyUnits = ["SIM-AND", "SIM-MCO", "SIM-SMR", "SIM-VAT"];
        foreach (var id in legacyUnits)
        {
            var definition = Assert.Single(scenario.Currencies, currency => currency.Id == id);
            var fixedRate = Assert.IsType<CurrencyPeg>(definition.Peg);
            var currency = Assert.Single(adopted.Currencies, currency => currency.Id == id);
            Assert.Equal(settledEuro.UnitsPerDollar * fixedRate.Ratio, currency.UnitsPerDollar, 10);
            Assert.True(fixedRate.SharesPolicyRate);
            Assert.Equal(settledEuro.PolicyRate, currency.PolicyRate);
            Assert.Equal(settledEuro.TransmittedRate, currency.TransmittedRate);
            Assert.Equal(february.Currencies.Single(c => c.Id == "EUR").PolicyRate,
                february.Currencies.Single(c => c.Id == id).PolicyRate);
        }
    }

    [Fact]
    public void EnergyDisruptionPreservesStocksAndExposesForeignEffects()
    {
        using var store = Store();
        var runner = new WorldRunner(Scenario(), store, new ManualClock());
        var results = runner.CompareEnergy();
        Assert.Equal(5, results.Count);
        for (var index = 0; index < results.Count; index++)
        {
            var (observed, baseline) = results[index];
            var valley = observed.Regions.Single(region => region.Id == "LYD-01");
            Assert.InRange(valley.EnergyCoverage, 0, 1);
            Assert.True(valley.EnergyStock >= 0);
            Assert.Equal(1, baseline.Regions.Single(region => region.Id == valley.Id).EnergyCoverage, 10);
            Assert.Equal(observed.Regions.Sum(item => item.EnergyExports), observed.Regions.Sum(item => item.EnergyImports), 10);
            Assert.All(observed.Regions, item => Assert.Equal(item.NominalOutput, item.OutputExpenditure, 8));
        }

        Assert.True(results[2].Observed.Countries[1].GovernmentSupport < results[2].Baseline.Countries[1].GovernmentSupport);
        Assert.True(results[2].Observed.Regions[2].Employment < results[2].Baseline.Regions[2].Employment);
        Assert.Equal(2, results[2].Observed.Currencies.Length);
    }

    [Fact]
    public void IsolatedEnergyFixtureUsesAllIndustrialAllocations()
    {
        var delivered = new double[] { 60, 30, 30, 30, 60 };
        var expectedIndustry = new double[] { 60, 50, 30, 30, 60 };
        var expectedStock = new double[] { 20, 0, 0, 0, 0 };
        var stock = 20.0;
        for (var month = 0; month < delivered.Length; month++)
        {
            var balance = Economy.AllocateEnergy(stock, 40, delivered[month], 0, 40, 60);
            Assert.Equal(40, balance.HouseholdUse);
            Assert.Equal(expectedIndustry[month], balance.IndustrialUse);
            Assert.Equal(expectedStock[month], balance.ClosingStock);
            stock = balance.ClosingStock;
        }
    }

    [Fact]
    public void SlowClockAndSpeedChangesPreserveFractionalDays()
    {
        using var store = Store();
        var clock = new ManualClock();
        var runner = new WorldRunner(Scenario(), store, clock);
        Assert.Equal(SimulationClock.Quarter, runner.Current.Speed);
        Run(runner, "speed", 1);
        Run(runner, "play");
        clock.Add(TimeSpan.FromMilliseconds(59_999));
        Assert.False(runner.Tick());
        Assert.Equal(0, runner.Current.World.Revision);
        clock.Add(TimeSpan.FromMilliseconds(1));
        Assert.True(runner.Tick());
        Assert.Equal(1, runner.Current.World.Revision);
        clock.Add(TimeSpan.FromSeconds(30));
        Run(runner, "speed", 60);
        clock.Add(TimeSpan.FromMilliseconds(499));
        Assert.False(runner.Tick());
        clock.Add(TimeSpan.FromMilliseconds(1));
        Assert.True(runner.Tick());
        Assert.Equal(2, runner.Current.World.Revision);
    }

    [Fact]
    public void FastClockProcessesAllClosuresAndCapsOverload()
    {
        using var store = Store();
        var clock = new ManualClock();
        var runner = new WorldRunner(Scenario(), store, clock);
        Run(runner, "speed", 5400);
        Run(runner, "play");
        for (var tick = 0; tick < 10; tick++)
        {
            clock.Add(TimeSpan.FromMilliseconds(100));
            Assert.True(runner.Tick());
        }
        Assert.Equal(90, runner.Current.World.Revision);
        Assert.Equal(new DateOnly(2000, 3, 31), runner.Current.World.Date);
        Assert.NotEmpty(runner.Events(runner.Current.World.Date));
        clock.Add(TimeSpan.FromMinutes(10));
        runner.Tick();
        Assert.Equal(90 + SimulationClock.MaximumBatch, runner.Current.World.Revision);
    }

    [Fact]
    public void TheatreReadsMixedSchemaEightAndCompressedReportsWithoutLeakingFutureContact()
    {
        RunState run;
        using (var initial = Store())
            run = new WorldRunner(Scenario(), initial, new ManualClock()).Current;
        var day = run.World.Date;
        var side = new FieldForce(100, 60, .75, .9, .8, .7, .2, .5, 0, 0, .5, .5, 0, 0, 0, 0, 1, 25, .5, 0, 0, 0, 0, 0, 0);
        var line = new FieldFront(day, "Holding", 0, 20, .1, 1, 0, .5, side, side with { Delivery = .25 },
            [new ContactSector(.25, .5, 0, 0) { Hours = 3 }], 0, 0, 0);
        var opening = new BattleDay("a", day, "Active", 5, 5, 1, null, "opening") { Line = line };
        var pause = opening with { Date = day.AddDays(1), Status = "Paused", Decision = "no contact" };
        var other = opening with { BattleId = "b", Date = day.AddDays(2), Score = -5, Line = null };
        var resumed = opening with
        {
            Date = other.Date,
            ActiveDays = 2,
            Line = line with { On = other.Date },
            Participation = [new("A", ConflictSide.A, 1, 60, 60, DeployedPersonnel: 100)]
        };
        using (var connection = new SqliteConnection("Data Source=" + DatabasePath))
        {
            connection.Open();
            using var seed = new SqliteCommand("""
                ALTER TABLE battle_days DROP COLUMN overview;
                INSERT INTO battle_days VALUES ($branch, 'a', $day, $payload);
                PRAGMA user_version=8;
                """, connection);
            seed.Parameters.AddWithValue("$branch", run.BranchId.ToString("D"));
            seed.Parameters.AddWithValue("$day", day.DayNumber);
            seed.Parameters.AddWithValue("$payload", JsonSerializer.SerializeToUtf8Bytes(opening, ScenarioLoader.JsonOptions));
            seed.ExecuteNonQuery();
        }

        using (var migrated = Store())
            migrated.Commit(run, [], [], battleDays: [pause, resumed, other]);
        using var store = Store();
        var branch = run.BranchId;
        string[] ids = ["a", "b", "missing"];
        Assert.Empty(store.ReadBattleOverviews(branch, [], other.Date));
        Assert.Empty(store.ReadBattleOverviews(branch, ids, day.AddDays(-1)));
        Assert.Empty(store.ReadBattleOverviews(Guid.NewGuid(), ids, other.Date));
        var first = Assert.Single(store.ReadBattleOverviews(branch, ids, day)).Value;
        Assert.Equal(BattleOverview.From(opening), first);
        Assert.True(first.FoughtOn(day));
        var quiet = Assert.Single(store.ReadBattleOverviews(branch, ids, pause.Date)).Value;
        Assert.Equal("Paused", quiet.Status);
        Assert.Equal(day, quiet.On);
        Assert.False(quiet.FoughtOn(pause.Date));
        var latest = store.ReadBattleOverviews(branch, ids, other.Date);
        Assert.Equal(2, latest.Count);
        Assert.Equal(BattleOverview.From(other), latest["b"]);
        Assert.True(latest["a"].FoughtOn(other.Date));
        Assert.Equal(.25, latest["a"].Supply);
        Assert.Equal(.25, latest["a"].Disputed);
        Assert.Equal([BattleTimelineEntry.From(pause), BattleTimelineEntry.From(opening)],
            store.ReadBattleTimeline(branch, "a", pause.Date, 3));
        Assert.Equal(BattleTimelineEntry.From(resumed), Assert.Single(store.ReadBattleTimeline(branch, "a", other.Date, 1)));
        Assert.Empty(store.ReadBattleTimeline(Guid.NewGuid(), "a", other.Date, 3));
        var actual = store.ReadBattleHistory(branch, "a", other.Date, 3);
        Assert.Equal(JsonSerializer.Serialize(new[] { resumed, pause, opening }, ScenarioLoader.JsonOptions),
            JsonSerializer.Serialize(actual, ScenarioLoader.JsonOptions));
    }

    [Fact]
    public void EventDayVersionTracksOnlyVisibleReportsOnTheRequestedBranchAndDate()
    {
        using var store = Store();
        var run = new WorldRunner(Scenario(), store, new ManualClock()).Current;
        var day = run.World.Date;
        WorldEvent Report(string id, DateOnly date) => new(id, "test", date, "CZ", null, id, id, null);

        store.Commit(run, [], [Report("first", day), Report("tomorrow", day.AddDays(1)), Report("late", day)],
            eventRevisions: [1, 2, 3]);
        Assert.Equal(-1, store.EventDayVersion(run.BranchId, day, 0));
        Assert.Equal(1, store.EventDayVersion(run.BranchId, day, 2));
        Assert.Equal(3, store.EventDayVersion(run.BranchId, day, 3));
        Assert.Equal(2, store.EventDayVersion(run.BranchId, day.AddDays(1), 3));
        Assert.Equal(-1, store.EventDayVersion(Guid.NewGuid(), day, 3));
    }

    [Fact]
    public void SchemaSevenDailySnapshotAndCountryJournalSurviveMigration()
    {
        var scenario = Scenario();
        RunState start;
        using (var store = Store())
        {
            start = new WorldRunner(scenario, store, new ManualClock()).Current;
            var date = start.World.Date;
            WorldEvent Event(string id, string country, string partner) =>
                new(id, "test", date, country, null, id, id, null, PartnerCountryId: partner);
            store.Commit(start, [], [Event("a", "CZ", "DE"), Event("b", "DE", "CZ"), Event("c", "FR", "DE")],
                eventRevisions: [1, 2, 3]);
        }
        // Recreate a v7 daily envelope and its independent recovery basis.
        using (var db = new SqliteConnection("Data Source=" + DatabasePath))
        {
            db.Open();
            using var command = db.CreateCommand();
            command.CommandText = "SELECT digest FROM runs WHERE scenario=$id;";
            command.Parameters.AddWithValue("$id", scenario.Id);
            var delta = JsonSerializer.SerializeToUtf8Bytes(new
            {
                BaseHash = (byte[])command.ExecuteScalar()!,
                start.BranchId,
                start.SaveGeneration,
                Date = start.World.Date.AddDays(1),
                Revision = 2L,
                Speed = 2,
                Paused = true,
                ClockRemainder = 123L,
                start.World.Security,
                start.World.Events,
                Countries = new Dictionary<int, CountryState>()
            }, ScenarioLoader.JsonOptions);
            command.CommandText = """
                INSERT INTO run_bases SELECT scenario,payload,payload,digest FROM runs;
                UPDATE runs SET payload=$delta,digest=$hash WHERE scenario=$id;
                DROP TABLE run_blocks;
                DROP INDEX events_country;
                DROP INDEX events_partner;
                PRAGMA user_version=7;
                """;
            command.Parameters.AddWithValue("$delta", delta);
            command.Parameters.AddWithValue("$hash", SHA256.HashData(delta));
            command.ExecuteNonQuery();
        }

        using var migrated = Store();
        var run = migrated.Load(scenario.Id, scenario.SaveGeneration).State!;
        Assert.Equal(123, run.ClockRemainder);
        Assert.Equal(2, run.Speed);
        Assert.Equal(start.World.Date.AddDays(1), run.World.Date);
        var local = migrated.ReadCountryEvents(run.BranchId, start.World.Date, run.World.Date, run.World.Revision, ["DE", "CZ"]);
        Assert.Equal(["b", "a"], local.Select(e => e.Id));
        Assert.Single(migrated.ReadCountryEvents(run.BranchId, start.World.Date, run.World.Date, 1, ["DE"]));
    }

    [Fact]
    public void SnapshotAndCommandResultSurviveReopeningSqlite()
    {
        var clock = new ManualClock();
        var scenario = Scenario();
        var command = new WorldCommand(Guid.NewGuid(), "step", null);
        Guid branch;
        using (var store = Store())
        {
            var runner = new WorldRunner(scenario, store, clock);
            branch = runner.Current.BranchId;
            Run(runner, "speed", 1);
            Run(runner, "play");
            clock.Add(TimeSpan.FromSeconds(45));
            Run(runner, "pause");
            runner.Execute(command);
            runner.Flush();
        }

        clock.Add(TimeSpan.FromHours(2));
        using var reopened = Store();
        var restored = new WorldRunner(scenario, reopened, clock);
        Assert.Equal(branch, restored.Current.BranchId);
        Assert.Equal(1, restored.Execute(command).Revision);
        Assert.Throws<InvalidOperationException>(() => restored.Execute(command with { Kind = "pause" }));
        Assert.Equal(1, restored.Current.World.Revision);
        Assert.Equal(0, restored.Checkpoint(scenario.Start)!.World.Revision);
        Assert.Null(restored.Checkpoint(new DateOnly(2000, 1, 2)));
        Run(restored, "play");
        clock.Add(TimeSpan.FromSeconds(14.999));
        Assert.False(restored.Tick());
        clock.Add(TimeSpan.FromMilliseconds(1));
        Assert.True(restored.Tick());
        Assert.Equal(2, restored.Current.World.Revision);
    }

    [Fact]
    public void CorruptCurrentSnapshotRecoversThePreviousCommitAndReleasesItsRolledBackCommand()
    {
        var fixture = Scenario();
        var scenario = fixture with
        {
            Security = new([], [new("recovery-dispute", "Recovery fixture", "ARV", "LYD", "Retain administration",
                "Seek a change of administration", -70, -75, fixture.Start, [new("LYD-01", 0.4, 0.4)])])
        };
        var first = new WorldCommand(Guid.NewGuid(), "step", null);
        var second = new WorldCommand(Guid.NewGuid(), "month", null);
        const string battle = "recovery-dispute-LYD-01";
        CommandResult prior;
        CommandResult undone;
        Guid branch;
        using (var store = Store())
        {
            var runner = new WorldRunner(scenario, store, new ManualClock());
            branch = runner.Current.BranchId;
            prior = runner.Execute(first);
            undone = runner.Execute(second);
            Assert.Contains(runner.BattleHistory(branch, battle, undone.Date, 60), entry => entry.Date > prior.Date);
        }

        using (var connection = new SqliteConnection("Data Source=" + DatabasePath))
        {
            connection.Open();
            using var damage = new SqliteCommand("UPDATE runs SET payload = X'00' WHERE scenario = $scenario;", connection);
            damage.Parameters.AddWithValue("$scenario", scenario.Id);
            Assert.Equal(1, damage.ExecuteNonQuery());
        }

        using var reopened = Store();
        var restored = new WorldRunner(scenario, reopened, new ManualClock());
        Assert.True(restored.Current.Paused);
        Assert.Equal(branch, restored.Current.BranchId);
        Assert.Equal(prior.Revision, restored.Current.World.Revision);
        Assert.Equal(prior, restored.Execute(first));
        Assert.Null(reopened.ReadCommand(branch, second.Id));
        Assert.Contains(restored.Events(undone.Date), item => item.Type == "snapshot_recovered");
        Assert.All(restored.Events(undone.Date), item => Assert.True(item.Date <= prior.Date));
        Assert.All(restored.BattleHistory(branch, battle, undone.Date, 60), item => Assert.True(item.Date <= prior.Date));
        Assert.Equal(undone, restored.Execute(second));
        Assert.Contains(restored.BattleHistory(branch, battle, undone.Date, 60), item => item.Date > prior.Date);
    }

    [Fact]
    public void FrontReplaysShareAnArchiveMissOnlyWithinTheSamePublishedRevision()
    {
        using var store = Store();
        var runner = new WorldRunner(Scenario(), store, new ManualClock());
        var opening = runner.Current.World.Date;
        var day = opening.AddDays(1);
        var thread = Environment.CurrentManagedThreadId;
        var probes = 0;
        using var listener = new MeterListener();
        listener.InstrumentPublished = (instrument, source) =>
        {
            if (instrument.Meter.Name == "WorldSim.Application" && instrument.Name == "worldsim.duration")
                source.EnableMeasurementEvents(instrument);
        };
        listener.SetMeasurementEventCallback<double>((_, _, tags, _) =>
        {
            if (Environment.CurrentManagedThreadId == thread && tags[0].Value is "archive") probes++;
        });
        listener.Start();
        Assert.Null(runner.Checkpoint(day));
        Assert.Null(runner.Checkpoint(day));
        Assert.Equal(2, probes);
        Run(runner, "month");
        for (var i = 0; i < 20; i++) Assert.Null(runner.Checkpoint(day));
        Assert.Equal(3, probes);
        Run(runner, "step");
        Assert.Null(runner.Checkpoint(day));
        Assert.Equal(4, probes);
        Assert.Equal(opening, runner.Checkpoint(opening)!.World.Date);
    }

    [Fact]
    public void ConfiguredArchiveRetentionKeepsTheNewestAnnualCheckpoints()
    {
        var scenario = Scenario();
        var target = new DateOnly(2002, 1, 1);
        using var store = new SqliteRunStore(DatabasePath, retainedCheckpoints: 2);
        var runner = new WorldRunner(scenario, store, new ManualClock());
        while (runner.Current.World.Date < target) Run(runner, "month");
        Assert.Equal([target, target.AddYears(-1)], runner.Checkpoints());
        Assert.Null(runner.Checkpoint(scenario.Start));
        Assert.Equal(target, runner.Checkpoint(target)!.World.Date);
    }

    [Fact]
    public void MonthCommandSettlesFebruaryAndRetainsHistoricalCausalityAfterRestart()
    {
        var scenario = Scenario();
        using (var store = Store())
        {
            var runner = new WorldRunner(scenario, store, new ManualClock());
            Run(runner, "month");
            Run(runner, "month");
            Assert.Equal(new DateOnly(2000, 3, 1), runner.Current.World.Date);
            Assert.Equal(60, runner.Current.World.Revision);
        }
        using var reopened = Store();
        var restored = new WorldRunner(scenario, reopened, new ManualClock());
        Assert.Equal(new DateOnly(2000, 3, 1), restored.Current.World.Date);
        Assert.Equal([scenario.Start], restored.Checkpoints());
        var effect = restored.Events(restored.Current.World.Date).First(item => item.RegionId == "LYD-01");
        var root = restored.Event(effect.CauseId!);
        Assert.Equal("ARV", root?.CountryId);
        Assert.Equal(new DateOnly(2000, 2, 1), root?.Date);
    }

    [Fact]
    public void UpgradingArchiveClearsLegacyDatesAndKeepsTheLiveRun()
    {
        var scenario = Scenario();
        var month = new WorldCommand(Guid.NewGuid(), "month", null);
        var annualDate = new DateOnly(2001, 1, 1);
        RunState previous;
        CommandResult monthResult;
        string eventId;
        using (var store = Store())
        {
            var runner = new WorldRunner(scenario, store, new ManualClock());
            monthResult = runner.Execute(month);
            var february = runner.Current;
            Run(runner, "month");
            Run(runner, "step");
            previous = runner.Current;
            eventId = runner.Events(previous.World.Date)[0].Id;
            store.Commit(previous, [february, previous], []);
            Assert.Equal([previous.World.Date, february.World.Date, scenario.Start], runner.Checkpoints());

            using var connection = new SqliteConnection("Data Source=" + DatabasePath);
            connection.Open();
            using var version = new SqliteCommand("DROP TABLE battle_days; PRAGMA user_version=1;", connection);
            version.ExecuteNonQuery();
        }

        using (var migrated = Store())
        {
            var runner = new WorldRunner(scenario, migrated, new ManualClock());
            Assert.Equal(previous.BranchId, runner.Current.BranchId);
            Assert.Equal(previous.RunId, runner.Current.RunId);
            Assert.Equal(previous.Paused, runner.Current.Paused);
            Assert.Equal(previous.World.Date, runner.Current.World.Date);
            Assert.Equal(previous.World.Revision, runner.Current.World.Revision);
            Assert.Empty(runner.Checkpoints());
            Assert.Null(runner.Checkpoint(scenario.Start));
            Assert.Null(runner.Checkpoint(monthResult.Date));
            Assert.Null(runner.Checkpoint(previous.World.Date));
            Assert.NotNull(runner.Event(eventId));
            Assert.Equal(monthResult, runner.Execute(month));

            while (runner.Current.World.Date < annualDate)
            {
                Run(runner, "month");
            }
            Run(runner, "month");
        }

        using var reopened = Store();
        var restored = new WorldRunner(scenario, reopened, new ManualClock());
        Assert.Equal([annualDate], restored.Checkpoints());
        Assert.Equal(annualDate, restored.Checkpoint(annualDate)!.World.Date);
        Assert.Equal(366, restored.Checkpoint(annualDate)!.World.Revision);
        Assert.Equal(new DateOnly(2001, 2, 1), restored.Current.World.Date);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void IncompatibleWorldStartsOverAndDropsItsOwnHistory(bool generationChanged)
    {
        var scenario = Scenario();
        var command = new WorldCommand(Guid.NewGuid(), "month", null);
        using var store = Store();
        var other = new WorldRunner(scenario with { Id = "other-world" }, store, new ManualClock());
        var original = new WorldRunner(scenario, store, new ManualClock());
        original.Execute(command);
        Run(original, "month");
        var previous = original.Current;
        Assert.NotEmpty(original.Events(previous.World.Date));
        Assert.NotNull(store.ReadCommand(previous.BranchId, command.Id));

        if (generationChanged) ReplaceWorldPayload(scenario.Id);
        var updated = generationChanged
            ? scenario with { SaveGeneration = scenario.SaveGeneration + 1 }
            : scenario with { Countries = [.. scenario.Countries.Reverse()] };
        var reset = new WorldRunner(updated, store, new ManualClock());

        Assert.NotEqual(previous.BranchId, reset.Current.BranchId);
        Assert.Equal(updated.Start, reset.Current.World.Date);
        Assert.Equal(updated.SaveGeneration, reset.Current.SaveGeneration);
        Assert.Equal(0, reset.Current.World.Revision);
        Assert.True(reset.Current.Paused);
        Assert.Equal([updated.Start], reset.Checkpoints());
        Assert.Empty(store.CheckpointDates(previous.BranchId));
        Assert.Empty(store.ReadEvents(previous.BranchId, previous.World.Date, 10));
        Assert.Null(store.ReadCommand(previous.BranchId, command.Id));
        Assert.Equal(other.Current.BranchId, store.Load(other.Scenario.Id, other.Scenario.SaveGeneration).State?.BranchId);
    }

    [Fact]
    public void CountriesStartWithDistinctYear2000ObservationsAndKeepTheirBaselines()
    {
        var scenario = ScenarioLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "scenarios", "00-world.json"));
        Assert.All(scenario.Countries, country => Assert.NotNull(country.Opening));
        var engine = new WorldEngine(scenario);
        var world = engine.Create();
        var regions = world.Regions.ToDictionary(region => region.Id, StringComparer.Ordinal);
        RegionState FirstRegion(string id, IReadOnlyDictionary<string, RegionState> states) =>
            states[scenario.Countries.Single(country => country.Id == id).Regions[0].Id];

        var czechia = FirstRegion("CZE", regions);
        var usa = scenario.Countries.Single(country => country.Id == "USA");
        var alabama = regions["US-AL"];
        var local = usa.Regions.Single(region => region.Id == alabama.Id).Opening!;
        var japan = FirstRegion("JPN", regions);
        Assert.Equal(0.91236, scenario.Countries.Single(country => country.Id == "CZE").Opening!.Employment, 5);
        Assert.Equal(0.958, czechia.Employment, 5);
        Assert.Equal(0.96008, usa.Opening!.Employment, 5);
        Assert.Equal(local.Employment, alabama.Employment, 5);
        Assert.NotEqual(usa.Opening.Employment, alabama.Employment);
        var national = scenario.Countries.Single(country => country.Id == "JPN");
        var prefecture = national.Regions.Single(r => r.Id == japan.Id).Opening!;
        Assert.Equal(0.95252, national.Opening!.Employment, 5);
        Assert.Equal(prefecture.Employment, japan.Employment, 5);
        Assert.NotEqual(national.Opening.Employment, japan.Employment);
        Assert.Equal(78.2, usa.Opening.Satisfaction, 1);
        Assert.Equal(local.Satisfaction, alabama.Satisfaction, 5);
        Assert.Equal(60.9, national.Opening.Satisfaction, 1);
        Assert.Equal(prefecture.Satisfaction, japan.Satisfaction, 5);
        Assert.True(alabama.PurchasingPower > japan.PurchasingPower);
        Assert.True(japan.PurchasingPower > czechia.PurchasingPower);
        Assert.True(FirstRegion("VAT", regions).PurchasingPower > 0);

        do world = engine.Advance(world, true);
        while (world.Date.Day != 1);
        var settled = world.Regions.ToDictionary(region => region.Id, StringComparer.Ordinal);
        Assert.True(settled[alabama.Id].Employment > settled["CZ-42"].Employment);
        Assert.True(settled[alabama.Id].PurchasingPower > FirstRegion("JPN", settled).PurchasingPower);
    }

    [Fact]
    public void DependentTerritoriesKeepTheirStatisticsInsideSovereignCountries()
    {
        var scenario = ScenarioLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "scenarios", "00-world.json"));
        var countries = scenario.Countries.ToDictionary(country => country.Id, StringComparer.Ordinal);
        var greenland = Assert.Single(countries["DNK"].Regions, region => region.Id == "GRL");
        Assert.Equal("Greenland", greenland.Name);
        Assert.Equal(56_185, greenland.Population);
        Assert.InRange(countries["AUS"].Regions.Sum(region => region.Population), 19_000_000, 19_100_000);
        Assert.Equal(2_040, Assert.Single(countries["AUS"].Regions, region => region.Id == "IOA").Population);
        Assert.Equal(1, Assert.Single(countries["FRA"].Regions, region => region.Id == "CLP").Population);
        Assert.Equal(15_501_103, countries["KAZ"].Regions.Sum(region => region.Population));
        Assert.Equal(84_494, countries["KIR"].Regions.Sum(region => region.Population));
        var starbuck = Assert.Single(countries["KIR"].Regions, region => region.Id == "KIR+99?");
        Assert.Equal("Starbuck Island", starbuck.Name);
        Assert.InRange(starbuck.Longitude, -155.91, -155.86);
        Assert.Equal(33_960_769, Assert.Single(countries["USA"].Regions, region => region.Id == "US-CA").Population);
        Assert.Equal(12_056_223, Assert.Single(countries["JPN"].Regions, region => region.Id == "JP-13").Population);
        Assert.Single(countries["GBR"].Regions, region => region.Id == "WSB");
        Assert.Single(countries["GBR"].Regions, region => region.Id == "ESB");
        Assert.Single(countries["CYP"].Regions, region => region.Id == "CNM");
        foreach (var id in new[] { "GRL", "WSB", "ESB", "CNM", "ATA" })
        {
            Assert.False(countries.ContainsKey(id));
        }

        var world = new WorldEngine(scenario).Create();
        var opening = Assert.IsType<OpeningStatistics>(greenland.Opening);
        var region = Assert.Single(world.Regions, state => state.Id == greenland.Id);
        Assert.Equal(opening.Employment, region.Employment);
        Assert.Equal(opening.PurchasingPower, region.PurchasingPower);
        Assert.NotEqual(countries["DNK"].Opening!.PurchasingPower, region.PurchasingPower);
    }

    [Fact]
    public void DenseSmallCountriesUseCompactRegionsAndKeepTheirNationalTotals()
    {
        var scenario = ScenarioLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "scenarios", "00-world.json"));
        var countries = scenario.Countries.ToDictionary(country => country.Id, StringComparer.Ordinal);
        var slovenia = countries["SVN"].Regions;
        var latvia = countries["LVA"].Regions;
        Assert.Equal(6, slovenia.Length);
        Assert.Equal(6, latvia.Length);
        Assert.Equal(4, countries["MLT"].Regions.Length);
        Assert.Equal(5, countries["SGP"].Regions.Length);
        Assert.Equal(14, countries["CZE"].Regions.Length);
        Assert.Contains(slovenia, region => region.Name == "Central Slovenia");
        Assert.Contains(latvia, region => region.Name == "Riga");
        Assert.Equal(1_988_925, slovenia.Sum(region => region.Population));
        Assert.Equal(2_367_550, latvia.Sum(region => region.Population));
        Assert.Equal(374_047.2078737, slovenia.Sum(region => region.MonthlyOutputMillions), 6);
        Assert.Equal(392.2666421886, latvia.Sum(region => region.MonthlyOutputMillions), 6);
        Assert.Single(countries["GBR"].Regions, region => region.Name == "Greater London");
        Assert.Equal(5, countries["DOM"].Regions.Length);
        Assert.Equal(4, countries["UGA"].Regions.Length);
        Assert.Equal(8_584_190, countries["DOM"].Regions.Sum(region => region.Population));
        Assert.Equal(24_000_150, countries["UGA"].Regions.Sum(region => region.Population));
    }

    [Fact]
    public void SeparateTerritorialAdministrationsUseTheNationalSimulation()
    {
        var scenario = ScenarioLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "scenarios", "00-world.json"));
        var definitions = scenario.Countries.ToDictionary(country => country.Id, StringComparer.Ordinal);
        var engine = new WorldEngine(scenario);
        var opening = engine.Create();
        foreach (var id in new[] { "KOS", "SAH", "TWN", "COK", "NIU" })
        {
            var definition = definitions[id];
            Assert.NotNull(definition.Leadership);
            Assert.Equal(id, Assert.Single(definition.Regions).Id);
            Assert.Single(opening.Countries, country => country.Id == id);
        }

        var kosovo = Assert.Single(opening.Countries, country => country.Id == "KOS");
        Assert.Equal("UNMIK", definitions["KOS"].Leadership?.Opening.Holder);
        Assert.Null(kosovo.Assembly);
        var eve = new DateOnly(2001, 12, 9);
        var independent = engine.Advance(opening with { Date = eve }, false);
        Assert.Null(Assert.Single(independent.Countries, country => country.Id == "KOS").Assembly);
        Assert.Null(engine.PlayableScenario.Countries.Single(d => d.Id == "KOS").ElectionLaw);
        Assert.Empty(engine.PlayableScenario.Countries.Single(d => d.Id == "TWN").CompetitiveElections!.Presidency!.Ballots);

        // Only a reference experiment reconstructs the later Kosovo assembly.
        var reference = new WorldEngine(scenario with { ReferenceExperiment = true });
        var convening = reference.Advance(reference.Create() with { Date = eve }, false);
        var assembly = Assert.Single(convening.Countries, country => country.Id == "KOS").Assembly;
        Assert.NotNull(assembly);
        Assert.Equal(120, assembly.Seats.Values.Sum());
        Assert.Equal(51, Assert.Single(opening.Countries, country => country.Id == "SAH").Assembly?.Seats.Values.Sum());
        Assert.Equal(new DateOnly(2000, 3, 18), definitions["TWN"].ExecutiveElectionLaw?.FirstElection);
        Assert.Contains(definitions["TWN"].CompetitiveElections!.Presidency!.Ballots[2000], candidate => candidate.PartyId == "dpp");
        Assert.False(definitions.ContainsKey("KAS"));
        Assert.False(definitions.ContainsKey("BJN"));
        Assert.False(definitions.ContainsKey("SER"));
    }

    [Fact]
    public void GlobalRunSettlesEveryTerritoryAndCanBeReadBackFromStorage()
    {
        var scenario = ScenarioLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "scenarios", "00-world.json"));
        Guid branch;
        using (var store = Store())
        {
            var runner = new WorldRunner(scenario, store, new ManualClock());
            branch = runner.Current.BranchId;
            Run(runner, "month");
        }

        using var reopened = Store();
        var current = new WorldRunner(scenario, reopened, new ManualClock()).Current;
        Assert.Equal(branch, current.BranchId);
        Assert.Equal(new DateOnly(2000, 2, 1), current.World.Date);
        Assert.Equal(198, current.World.Countries.Length);
        Assert.Equal(3470, current.World.Regions.Length);
        Assert.All(current.World.Countries, country => Assert.NotNull(country.Budget));
        Assert.All(current.World.Regions, region => Assert.NotNull(region.Accounts));
        Assert.Equal([scenario.Start], reopened.CheckpointDates(branch));
        Assert.Null(reopened.Checkpoint(branch, current.World.Date));
    }

    [Fact]
    public void VerifiesAllowedProjectReferences()
    {
        DirectoryInfo? root = new(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "WorldSim.slnx")))
        {
            root = root.Parent;
        }
        Assert.NotNull(root);
        var expected = new Dictionary<string, string[]>
        {
            ["Core"] = [],
            ["Simulation"] = ["Core"],
            ["Application"] = ["Core", "Simulation"],
            ["Data"] = ["Application", "Core"],
            ["Cli"] = ["Application", "Core", "Data", "Simulation"],
            ["Server"] = ["Application", "Core", "Data"]
        };
        foreach (var (project, allowed) in expected)
        {
            var name = "WorldSim." + project;
            var document = System.Xml.Linq.XDocument.Load(Path.Combine(root.FullName, "src", name, name + ".csproj"));
            var actual = document.Descendants("ProjectReference")
                .Select(reference => Path.GetFileNameWithoutExtension((string)reference.Attribute("Include")!)[9..])
                .Order(StringComparer.Ordinal);
            Assert.Equal(allowed, actual);
        }
    }

    private static void Run(WorldRunner runner, string kind, int? speed = null) =>
        runner.Execute(new(Guid.NewGuid(), kind, speed));

    private static Scenario Scenario() =>
        ScenarioLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "fixtures", "laboratory.json"));

    private void ReplaceWorldPayload(string scenarioId)
    {
        using var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = DatabasePath }.ToString());
        connection.Open();
        using var read = new SqliteCommand("SELECT payload FROM runs WHERE scenario = $scenario;", connection);
        read.Parameters.AddWithValue("$scenario", scenarioId);
        var document = JsonNode.Parse((byte[])read.ExecuteScalar()!)!;
        document["world"] = "Payload from an incompatible schema";
        var payload = System.Text.Encoding.UTF8.GetBytes(document.ToJsonString());
        using var write = new SqliteCommand("UPDATE runs SET payload = $payload, digest = $digest WHERE scenario = $scenario;", connection);
        write.Parameters.AddWithValue("$scenario", scenarioId);
        write.Parameters.AddWithValue("$payload", payload);
        write.Parameters.AddWithValue("$digest", SHA256.HashData(payload));
        write.ExecuteNonQuery();
    }

    private string DatabasePath => Path.Combine(_directory, "worlds.db");

    private SqliteRunStore Store() => new(DatabasePath);

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        foreach (var path in Directory.EnumerateFiles(_directory))
        {
            File.Delete(path);
        }
        Directory.Delete(_directory);
    }

    private sealed class ManualClock : TimeProvider
    {
        private long _timestamp;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => _timestamp;
        public void Add(TimeSpan duration) => _timestamp += duration.Ticks;
    }
}
