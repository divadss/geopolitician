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
        Assert.Equal(10_265_000, czechia.Regions.Sum(region => region.Population));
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
            Run(runner, "play");
            clock.Add(TimeSpan.FromSeconds(45));
            Run(runner, "pause");
            runner.Execute(command);
            Run(runner, "save");
            runner.Flush();
        }

        clock.Add(TimeSpan.FromHours(2));
        using var reopened = Store();
        var restored = new WorldRunner(scenario, reopened, clock);
        Assert.Equal(branch, restored.Current.BranchId);
        Assert.Equal(1, restored.Execute(command).Revision);
        Assert.Throws<InvalidOperationException>(() => restored.Execute(command with { Kind = "save" }));
        Assert.Equal(1, restored.Checkpoint(new DateOnly(2000, 1, 2))!.World.Revision);
        Run(restored, "play");
        clock.Add(TimeSpan.FromSeconds(14.999));
        Assert.False(restored.Tick());
        clock.Add(TimeSpan.FromMilliseconds(1));
        Assert.True(restored.Tick());
        Assert.Equal(2, restored.Current.World.Revision);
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
        var reference = restored.Checkpoint(new DateOnly(2000, 2, 1))!;
        Assert.Equal(31, reference.World.Revision);
        var effect = restored.Events(restored.Current.World.Date).First(item => item.RegionId == "LYD-01");
        var root = restored.Event(effect.CauseId!);
        Assert.Equal("ARV", root?.CountryId);
        Assert.Equal(new DateOnly(2000, 2, 1), root?.Date);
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

    private SqliteRunStore Store() => new(Path.Combine(_directory, "worlds.db"));

    public void Dispose()
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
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
