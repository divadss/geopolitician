using System.Collections.Immutable;
using System.Text.Json;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void TheClosedPopulationAccountsMatchEveryCountry()
    {
        var world = February.Value;
        foreach (var country in world.Countries)
        {
            var development = country.Development!;
            var history = Assert.IsType<DevelopmentHistory>(country.Progress!.History);
            var first = history.Current;
            Assert.Empty(history.Years);
            Assert.Equal(1, first.Months);
            Assert.Equal(world.Date.AddDays(-1), first.Through);
            Assert.Equal(first.Population, first.ResidentMonths);
            Assert.Equal(development.Observation.Population, first.Population);
            Assert.Equal(first.Population, first.OpeningPopulation + first.Births - first.Deaths +
                first.NetMigration + first.TerritoryChange + first.OtherChange);
            Assert.Equal(development.Ages.WorkingAge, first.WorkingAge);
            Assert.Equal(development.Ages.Seniors, first.Seniors);
            Assert.Equal(development.Ages.Turned15, first.Turned15);
            Assert.Equal(development.Ages.Turned65, first.Turned65);
            Assert.Equal(country.Progress.Reconstruction?.Displaced ?? 0, first.Displaced);
            Assert.Equal(country.Progress.Reconstruction?.Returned ?? 0, first.Returned);
            Assert.InRange(first.TechnologyShare, 0, 1);
            Assert.Equal(first, JsonSerializer.Deserialize<DevelopmentHistory>(JsonSerializer.Serialize(history))!.Current);
        }
        Assert.Contains(world.Regions, x => x.District?.Recovery?.PupilGap > 0);
        Assert.Contains(world.Regions, x => x.District != null && x.District.Recovery == null);
        WorldHealth.Validate(world);
    }

    [Fact]
    public void PeopleAndOutputReconcileAcrossBoundariesWithoutRepeatingStocks()
    {
        var date = new DateOnly(2000, 12, 1);
        var observation = new CountryObservation(date, "left", 100, 8, 1, .9, 50, 0, 0, 1, 4, 2, 1, 9);
        var ages = new AgeStructure(20, 60, 20, .6, .2, .2, 0, 0) { Turned15 = .75, Turned65 = .5 };
        DevelopmentHistory Close(DevelopmentHistory? history, CountryObservation period, long prior) =>
            DevelopmentLedger.Close(history, period, ages, prior, false, 77, .87, .1, .2, 4,
                new(100, 12, 3, .45, 50));
        var nov = Close(null, observation, 97);
        var dec = Close(nov, observation with { Published = date.AddMonths(1), Population = 80 }, 78);
        Assert.Equal(2, dec.Current.Months);
        Assert.Equal(-22, dec.Current.TerritoryChange);
        Assert.True(dec.Current.BoundaryChange);
        Assert.Equal(-1, dec.Current.OtherChange);
        Assert.Equal(80, dec.Current.Population);
        Assert.Equal(180, dec.Current.ResidentMonths);
        Assert.Equal(16, dec.Current.RealOutputUsd);
        Assert.Equal(8, dec.Current.Births);
        Assert.Equal(1.5, dec.Current.Turned15);
        Assert.Equal(1, dec.Current.Turned65);
        Assert.Equal(100, dec.Current.Displaced);
        Assert.Equal(24, dec.Current.Returned);
        Assert.Equal(100, dec.Current.RepairSpendingUsd);
        var saved = JsonSerializer.Deserialize<DevelopmentHistory>(JsonSerializer.Serialize(dec))!;
        var jan = Close(saved, observation with { Published = date.AddMonths(2), Population = 83 }, 80);
        Assert.Equal(1, jan.Current.Months);
        Assert.Equal(80, jan.Current.OpeningPopulation);
        Assert.Equal(0, jan.Current.TerritoryChange);
        Assert.False(jan.Current.BoundaryChange);
        Assert.Equal(dec.Current, Assert.Single(jan.Years));
        Assert.Same(jan, Close(jan, observation with { Published = date.AddMonths(2) }, 100));
        for (var y = 1; y <= 40; y++)
            jan = Close(jan, observation with { Published = date.AddMonths(2).AddYears(y) }, 97);
        Assert.Equal(DevelopmentLedger.RetainedYears, jan.Years.Length);
        Assert.Equal(jan.Current.Through.Year - 1, jan.Years[^1].Through.Year);
    }

    [Fact]
    public void AgeThresholdsMoveEachBirthYearOnce()
    {
        var counts = new double[18];
        counts[2] = 1200;
        counts[12] = 600;
        var ages = new AgeStructure(1200, 600, 0, 1d / 3, 0, 2d / 3, 0, 0, [.. counts]);
        var month = new CountryObservation(new(2000, 2, 1), "example", 1800, 1, 1, .8, 20, 0, 0, 1, 0, 0, 0, 1);
        double entering = 0, retiring = 0;
        for (var m = 0; m < 12; m++)
        {
            ages = PopulationDynamics.Advance(month.CountryId, ages, ages,
                month with { Published = month.Published.AddMonths(m) });
            entering += ages.Turned15;
            retiring += ages.Turned65;
            Assert.Equal(1800, ages.Children + ages.WorkingAge + ages.Seniors);
        }
        Assert.Equal(240, entering, 8);
        Assert.Equal(120, retiring, 8);
        Assert.Equal(720, ages.WorkingAge);
        Assert.Equal(120, ages.Seniors);
    }

    [Theory]
    [InlineData("BRA")]
    [InlineData("CZE")]
    public void ServiceNeedsRespondToRealAgesAndLearningWithoutCompounding(string id)
    {
        var country = February.Value.Countries.Single(c => c.Id == id);
        var rows = country.PublicAccounts!.Law.Original.Chapters.ToArray();
        var sum = rows.Sum(r => r.Total);
        var health = rows[(int)BudgetChapter.Healthcare];
        var unchanged = rows[(int)BudgetChapter.Pensions];
        country = country with
        {
            Development = country.Development! with { Ages = new(20, 65, 15, .7, .125, .2, 0, 0) },
            Progress = country.Progress! with { History = null }
        };
        var first = BudgetProcess.AdjustServices(country, null, rows)!;
        Assert.True(first.CareChange > 0);
        Assert.True(rows[(int)BudgetChapter.Healthcare].Total > health.Total);
        var repeated = BudgetProcess.AdjustServices(country, first, rows)!;
        Assert.Equal(0, repeated.SchoolChange, 6);
        Assert.Equal(0, repeated.CareChange, 6);
        var current = February.Value.Countries.Single(c => c.Id == id).Progress!.History!;
        country = country with
        {
            Progress = country.Progress with { History = current with { Current = current.Current with { PupilGap = 2 } } }
        };
        var correction = BudgetProcess.AdjustServices(country, repeated, rows)!;
        Assert.True(correction.SchoolChange > 0);
        Assert.Equal(unchanged, rows[(int)BudgetChapter.Pensions]);
        Assert.Equal(sum, rows.Sum(r => r.Total), sum * 1e-10);
        Assert.All(rows, r => Assert.True(r.Total >= 0));
        Assert.Equal(correction.SchoolChange,
            correction.Portion(.3).SchoolChange + correction.Portion(.7).SchoolChange, 6);
    }

    [Fact]
    public void ARegionalShockStaysWithItsCohortAndRecoveryTakesTime()
    {
        var ages = new AgeStructure(1200, 4700, 500, .7, .1, .2, 0, 0);
        SchoolRecovery? state = null;
        for (var m = 0; m < 11; m++)
            state = LearningRecovery.Advance(state, ages, false, .5, 0, .3, 0, 0);
        Assert.Equal(5.5, state!.PupilGap, 9);
        Assert.Equal(0, state.WorkerGap);
        var december = LearningRecovery.Advance(state, ages, true, .5, 0, .3, 0, 0)!;
        Assert.Equal(0, december.Cohorts[0]);
        Assert.Equal(6, december.Cohorts[^1]);
        Assert.Equal(6d / 47, december.WorkerGap, 8);
        Assert.InRange(december.SkillFactor, .99, .99999);
        var saved = JsonSerializer.Deserialize<SchoolRecovery>(JsonSerializer.Serialize(december))!;
        var january = LearningRecovery.Advance(saved, ages, false, 0, .1, .2, 1, 1)!;
        Assert.Equal(december.PupilGap - january.PupilGap, january.CaughtUp, 9);
        Assert.True(january.WorkerGap < december.WorkerGap);
        Assert.True(january.SkillFactor > december.SkillFactor);
        for (var m = 1; m < 120; m++)
            january = LearningRecovery.Advance(january, ages, (m + 1) % 12 == 0, 0, .1, 0, m, 1)!;
        Assert.Equal(0, january.PupilGap, 8);
        Assert.Equal(0, january.CaughtUp, 8);
        // A whole set of affected classes will graduate after the first
        // closure. The workforce gap can peak years after schools reopen.
        Assert.True(january.WorkerGap > december.WorkerGap);
        var tenYears = january.WorkerGap;
        for (var m = 0; m < 360; m++)
            january = LearningRecovery.Advance(january, ages, (m + 1) % 12 == 0, 0, .1, 0, 120, 1)!;
        Assert.InRange(january.WorkerGap, .00001, tenYears / 2);
        Assert.Equal(0, january.PupilGap);
        var shortGap = LearningRecovery.Advance(null, ages, false, .01, 0, 0, 0, 0);
        var clear = LearningRecovery.Advance(shortGap, ages, false, 0, .1, 0, 1, 1);
        Assert.Equal(.01, clear!.CaughtUp, 8);
        Assert.Null(LearningRecovery.Advance(clear, ages, false, 0, .1, 0, 2, 1));
    }

    [Fact]
    public void SchoolAdmissionOnlyAffectsOneCohortAcrossTheCalendarBoundary()
    {
        var world = February.Value;
        var ages = world.Countries[0].Development!.Ages;
        var september = new DateOnly(2000, 9, 1);
        var intake = new SchoolIntake(september, new(100, 80, 90, 8, 10, 1), 80, null);
        var r = world.Regions[0] with
        {
            EnergyCoverage = 1,
            EducationCoverage = .8,
            HealthCoverage = 1,
            Infrastructure = null,
            PublicServices = new(intake, null),
            Community = null,
            District = world.Regions[0].District! with { Damage = 0, Assistance = 0, Recovery = null }
        };
        SchoolRecovery? Post(SchoolRecovery? before, int month, double normal, long residents = 10000) =>
            LearningRecovery.Close(before, r, september.AddMonths(month), null, ages, null, null, 0, 0, 0,
                residents, 1, normal);
        Assert.Null(Post(null, 0, .8));
        Assert.Null(Post(null, 0, .9, 0));
        Assert.Null(Post(null, -1, .9));
        Assert.Null(Post(null, 12, .9));
        var state = Post(null, 0, .9)!;
        Assert.Equal(.1 / 12, state.Missed, 9);
        Assert.Equal(.1, state.Cohorts[0], 9);
        for (var m = 1; m < 12; m++)
        {
            state = Post(state, m, .9)!;
            Assert.Equal(0, state.WorkerGap);
            Assert.Equal(.1 * (m + 1), state.Cohorts[m < 3 ? 0 : 1], 9);
            Assert.Single(state.Cohorts, value => value > 0);
        }
        Assert.Equal(.1, state.PupilGap, 9);
        Assert.True(Post(state, 12, .9)!.PupilGap < state.PupilGap);
    }

    [Fact]
    public void RecoveryIncludesHostsAndDoesNotChargeForNormalOpeningConditions()
    {
        var world = February.Value;
        var ages = world.Countries[0].Development!.Ages;
        var when = world.Date.AddMonths(-1);
        var r = world.Regions[0] with
        {
            EnergyCoverage = 1,
            HealthCoverage = 1,
            EducationCoverage = .7,
            Employment = .95,
            Infrastructure = null,
            Community = null,
            Accounts = null,
            PublicServices = null,
            District = world.Regions[0].District! with { Damage = 0, Assistance = 0, Recovery = null }
        };
        var impact = new ConflictImpactState(r.Id, 0, [], .8, when);
        SchoolRecovery? Post(SchoolRecovery? before, ConflictImpactState? report, int arrivals = 0,
            PublicAccounts? book = null) =>
            LearningRecovery.Close(before, r, when, book, ages, report, null, 0, arrivals, 0, 1000, .7);
        Assert.Null(Post(null, null));
        Assert.Null(Post(null, impact with { LastSettledMonth = when.AddMonths(-1) }));
        Assert.True(Post(null, null, 200)!.PupilGap > 0);
        var war = Post(null, impact)!;
        Assert.True(war.PupilGap > 0 && war.Insecurity > 0);
        Assert.Equal(0, war.CaughtUp);
        var home = r with { District = r.District! with { Recovery = war } };
        Assert.True(CivilianReturns.Readiness(home, 0) < CivilianReturns.Readiness(r, 0));
        Assert.Equal(0, CivilianReturns.Readiness(home, .5));
        var after = war;
        for (var month = 0; month < 15; month++) after = Post(after, null)!;
        Assert.True(after.Insecurity < war.Insecurity);
        Assert.True(after.QuietMonths >= 15);
        var bills = world.Countries[0].PublicAccounts!;
        var charges = bills.Months[^1].Charges;
        var debt = new Ministry[Appropriation.Count];
        debt[(int)BudgetChapter.Education] = charges.Chapters[(int)BudgetChapter.Education];
        var failed = Post(after, null, book: bills with { Invoices = [.. debt] })!;
        Assert.Equal(0, failed.CaughtUp);
        Assert.True(failed.PupilGap >= after.PupilGap);
    }
}
