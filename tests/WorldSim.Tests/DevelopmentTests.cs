using System.Collections.Immutable;
using WorldSim.Application;
using WorldSim.Core;
using WorldSim.Data;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed class DevelopmentTests
{
    private static readonly DateOnly Date = new(2000, 2, 1);
    private static readonly CountryObservation Data = new(Date, "A", 100000, 100, 1, 0.9, 40, 100, 0, 1, 120, 70, 5, 100);
    private static readonly CountryState Country = new("A", 40, 0.2, 1, 1, 1, 0, 100, Date, 1);
    private static readonly CabinetPolicy Policy = new("Innovation", "Investment", Date, 1, 1, 1, 1.18);

    private static Development Report() => new(Data, DevelopmentModel.Age(null, 100000, 120, 70, 5, 0.014, 0.1),
        Policy, null, null, 1, 0.5, 0, [], 1, 0.2, 1, 1, 1, 1);

    [Fact]
    public void RebuildingOnlyRestoresProvenCapacityWithWorkingEquipment()
    {
        static double Gain(double trend = .6, double investment = .16, double power = 1, double stress = 0) =>
            DevelopmentModel.Rebuild(trend, 1, investment, .9, power, .8, .7, stress);
        Assert.Equal(0, Gain(1));
        Assert.Equal(0, Gain(1.2));
        Assert.Equal(0, Gain(investment: 0));
        Assert.Equal(0, Gain(power: 0));
        Assert.Equal(0, Gain(stress: 1));
        Assert.InRange(Gain(), .001, .01);
        Assert.Equal(Gain() / 2, Gain(stress: .5), 10);
        Assert.Equal(Gain() / 2, Gain(.8), 10);
    }

    [Fact]
    public void AgeGroupsReconcileAfterMigrationAndBoundaryChanges()
    {
        var age = Report().Ages;
        for (var month = 1; month <= 240; month++)
        {
            var population = month < 60 ? 100000 + 55 * month : 38000 + 55 * month;
            age = DevelopmentModel.Age(age, population, 120, 70, 5, 0.014, 0.1);
            Assert.Equal(population, age.Children + age.WorkingAge + age.Seniors);
            Assert.True(age.Children >= 0 && age.Seniors >= 0 && age.WorkingAge >= 0);
        }
    }

    [Fact]
    public void PersistentShortageEscalatesWithTraceableCausesAndEventuallyRecovers()
    {
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var report = Report();
        for (var i = 0; i < 30; i++)
        {
            var data = Data with { Shortfall = i < 4 ? 0.1 : 0, Published = Date.AddMonths(i) };
            var pressure = DevelopmentModel.Escalate(Country with { Development = report }, data, "harvest", events);
            report = report with { Pressure = pressure, Observation = data };
        }
        Assert.Null(report.Pressure);
        Assert.Equal("harvest", events[0].CauseId);
        Assert.Contains(events, e => e.Title == "Confidence crisis");
        Assert.Equal("Recovery", events[^1].Title);
        for (var i = 1; i < events.Count; i++) Assert.Equal(events[i - 1].Id, events[i].CauseId);
    }

    [Fact]
    public void InputBufferAbsorbsTheFirstShortfallAndRebuildsGradually()
    {
        var first = DevelopmentModel.Supply(0.5, 100, 50);
        Assert.Equal((1d, 0d), first);
        Assert.Equal((0.5, 0d), DevelopmentModel.Supply(first.Reserve, 100, 50));
        Assert.Equal((1d, 0d), DevelopmentModel.Supply(0, 100, 100));
        Assert.Equal((1d, 0.1), DevelopmentModel.Supply(0, 100, 110));
        Assert.Equal((1d, 0d), DevelopmentModel.Supply(0, 0, 0));
    }

    [Fact]
    public void ClosedRouteLeavesDemandUnfilledAndDoesNotCreateATradeContact()
    {
        var scenario = ScenarioLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "fixtures", "laboratory.json"));
        var world = new WorldEngine(scenario).Create();
        var regions = scenario.Countries.SelectMany(c => c.Regions).ToArray();
        var owners = scenario.Countries.SelectMany((c, i) => c.Regions.Select(_ => i)).ToArray();
        var destination = Array.IndexOf(owners, 1);
        var index = regions.Select((r, i) => (r.Id, i)).ToDictionary(r => r.Id, r => r.i);
        var market = new IndustrialTradeMarket([new(regions[0].Id, regions[destination].Id, 0.01)],
            index, regions, new int[regions.Length], owners);
        var dispute = new DisputeState("test", "", world.Countries[0].Id, world.Countries[1].Id, "", "", 0, 0,
            Date, null, null, "", []);
        var contacts = new HashSet<TradeContact>();
        var closed = market.Close(world with { Security = new([], [dispute]) }, null, contacts);
        Assert.True(closed[destination].OrderedUsd > 0);
        Assert.Equal(0, closed[destination].DeliveredUsd);
        Assert.Empty(contacts);
        Assert.True(market.Close(world with { Security = null }, null, contacts)[destination].DeliveredUsd > 0);
        Assert.Single(contacts);
    }

    [Fact]
    public void RecoveryRequiresSpareCapacityAndInputs()
    {
        static double Rate(double output, double opening, double jobs, double energy, double coverage, double investment,
            int count = 12, double? last = null)
        {
            var point = new EconomicPoint(Date, output, 1, 1, 1, 0, 0, 0, 0, 0);
            return DevelopmentModel.CapacityRecovery([point with { Real = opening }, .. Enumerable.Repeat(point, count - 1)], last ?? output, opening,
                jobs, energy, coverage, investment);
        }
        Assert.Equal(0, Rate(8, 10, 1, 1, 1, .2, 11));
        Assert.Equal(0, Rate(8, 10, 1, 1, 1, .2, last: 10.1));
        Assert.Equal(0, Rate(8, 10, 1, 1, 1, .2, last: 32));
        Assert.Equal(0, Rate(10, 10, 1, 1, 1, .2));
        Assert.Equal(0, Rate(8, 10, 1, 1, 0, .2));
        Assert.Equal(0, Rate(8, 10, 1, 1, 1, 0));
        Assert.InRange(Rate(8, 10, .8, 1, 1, .2), .02, .04);
        Assert.Equal(.05, Rate(1, 10, 1, 1, 1, .2), 8);
    }

    [Fact]
    public void TechnologyPathsDependOnSpecializationAndLocalAdoption()
    {
        var prior = Report() with { Innovation = 1.1 };
        string First(double industry, double imports) =>
            Assert.Single(DevelopmentModel.Innovate(prior, .02, 1, 1, .2, 0, Date, industry, 1, imports).Achieved).Name;
        Assert.Equal("Broadband networks", First(.12, 0));
        Assert.Equal("Industrial automation", First(.6, 0));
        Assert.Equal("Smart electricity grids", First(.27, 1));
        Assert.Empty(DevelopmentModel.Innovate(prior, .02, 1, 1, .2, 0, Date, .25, .49).Achieved);
        Assert.Empty(DevelopmentModel.Innovate(prior, 0, 1, 1, .2, 0, Date).Achieved);
        for (var i = 0; i < 8; i++)
        {
            prior = prior with { Innovation = DevelopmentModel.NextMilestoneCost(i) };
            var step = DevelopmentModel.Innovate(prior, .02, 1, 1, .2, 0, Date, .6);
            Assert.Equal(i + 1, step.Achieved.DistinctBy(m => m.Name).Count());
            prior = prior with { Milestones = step.Achieved };
        }
        var names = prior.Milestones.Select(m => m.Name).ToList();
        Assert.True(names.IndexOf("Machine learning") > names.IndexOf("Broadband networks"));
        Assert.True(names.IndexOf("Advanced energy storage") > names.IndexOf("Smart electricity grids"));
    }

    [Fact]
    public void ResearchNeedsFundingAndTradeCanAccelerateAdoption()
    {
        var prior = Report() with { Innovation = 1 };
        Assert.Equal(1, DevelopmentModel.Innovate(prior, 0, 1, 1, 0.2, 5, Date).Progress);
        Assert.Empty(DevelopmentModel.Innovate(prior, 0.02, 1, 1, 0.2, 0, Date).Achieved);
        var next = DevelopmentModel.Innovate(prior, 0.02, 1, 1, 0.2, 5, Date);
        Assert.Equal(Date, Assert.Single(next.Achieved).Adopted);
        Assert.True(next.Progress < 0.1);
    }

    [Fact]
    public void SocialDistressTriggersAnEarlyCabinetReview()
    {
        var definition = new CountryDefinition("A", "A", "USD", "", "", 0.2, 0.1, 100, []);
        var cabinet = Country with { Development = Report() };
        Assert.Equal(Policy, DevelopmentModel.Review(definition, cabinet, Data, 0.2, 1, false));
        Assert.True(DevelopmentModel.Review(definition, cabinet, Data, 0.2, 1, true).Transfers > 1);
        var debt = Data with { Published = Date.AddMonths(2), DebtUsd = 5000 };
        Assert.True(DevelopmentModel.Review(definition, cabinet, debt, 0.2, 1, true).Transfers < 1);
    }

    [Fact]
    public void FullJournalHistoryExtendsBeyondFiftyYearsAndStopsAtSelectedDate()
    {
        var directory = Directory.CreateTempSubdirectory("journal-");
        var path = Path.Combine(directory.FullName, "test.db");
        try
        {
            var scenario = ScenarioLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "fixtures", "laboratory.json"));
            using var store = new SqliteRunStore(path);
            var runner = new WorldRunner(scenario, store, TimeProvider.System);
            var observations = Enumerable.Range(0, 602).Select(i => Data with { Published = Date.AddMonths(i) }).ToArray();
            store.Commit(runner.Current, [], [], observations: observations);
            var through = observations[^2].Published;
            Assert.Equal(600, runner.Observations("A", through).Count);
            Assert.Equal(observations[..^1], runner.Observations("A", through, fullHistory: true));
        }
        finally { TestDatabase.Remove(directory, path); }
    }

    [Fact]
    public void PublishedSeriesSurvivesRestartAndRespectsObservationDate()
    {
        var directory = Directory.CreateTempSubdirectory("journal-");
        var path = Path.Combine(directory.FullName, "test.db");
        try
        {
            var scenario = ScenarioLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "fixtures", "laboratory.json"))
                with
            { GlobalCalibration = true };
            using var store = new SqliteRunStore(path);
            var runner = new WorldRunner(scenario, store, TimeProvider.System);
            var first = runner.Execute(new(Guid.NewGuid(), "month", null));
            var second = runner.Execute(new(Guid.NewGuid(), "month", null));
            var reloaded = new WorldRunner(scenario, store, TimeProvider.System);
            var country = reloaded.Current.World.Countries[0];
            Assert.Empty(reloaded.Observations(country.Id, scenario.Start));
            Assert.Equal(first.Date, Assert.Single(reloaded.Observations(country.Id, first.Date)).Published);
            var history = reloaded.Observations(country.Id, second.Date);
            Assert.Equal(2, history.Count);
            Assert.Equal(country.Development!.Observation, history[^1]);
            Assert.All(reloaded.Edition(first.Date, first.Date), item => Assert.Equal(first.Date, item.Date));
        }
        finally { TestDatabase.Remove(directory, path); }
    }
}
