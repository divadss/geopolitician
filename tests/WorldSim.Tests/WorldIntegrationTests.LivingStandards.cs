using System.Collections.Immutable;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    private static LivingStandards Budgets(params double[] savings) =>
        new([.. savings.Select((v, i) => new IncomeGroup(i + 1, 20, 15, v, 0, 0, .3, v / 15, 0))], 0, 0, 0, 0, 0, 0);

    [Fact]
    public void QuintileOrdersCannotUseAnotherGroupsDeposits()
    {
        static HouseholdBudget Orders(LivingStandards previous) =>
            HouseholdBudget.Plan(previous, 100, 100, 50, 100, .95, 0, 0)!;
        var shared = Orders(Budgets(20, 20, 20, 20, 20));
        var concentrated = Orders(Budgets(0, 0, 0, 0, 100));
        Assert.Equal(100, shared.Orders, 9);
        Assert.Equal(60, concentrated.Orders, 9);
        var settled = concentrated.Settle(30, 10);
        Assert.Equal(90, settled.Sum(), 9);
        Assert.Equal(17, settled[0], 9);
        Assert.Equal(22, settled[4], 9);
        Assert.Null(HouseholdBudget.Plan(null, 100, 100, 0, 100, .95, 0, 0));
    }

    [Fact]
    public void QuintileExpensesIncludeUnfundedCommitmentsWithoutCreatingPurchasingPower()
    {
        var plan = HouseholdBudget.Plan(Budgets(0, 0, 0, 0, 100), 100, 100, 215, 50, .95, 0, 1)!;
        Assert.Equal(0, plan.Orders);
        var expenses = plan.Settle(0, 10);
        Assert.Equal(225, expenses.Sum(), 9);
        Assert.Equal(20 + 15d / 4 + 2, expenses[0], 9);
        Assert.Equal(120 + 2, expenses[4], 9);

        var feesOnly = HouseholdBudget.Plan(Budgets(20, 20, 20, 20, 20), 100, 100, 50, 0, .95, 0, 0)!;
        Assert.Equal(0, feesOnly.Orders);
        Assert.All(feesOnly.Settle(5, 0), amount => Assert.Equal(11, amount, 9));
    }

    [Fact]
    public void QuintileCashBuffersRemainPrecautionaryInACrisis()
    {
        var old = Budgets(0, 0, 0, 0, 600);
        var calm = HouseholdBudget.Plan(old, 100, 600, 0, 50, .95, 0, 1)!;
        var stressed = HouseholdBudget.Plan(old, 100, 600, 0, 50, .95, 1, 1)!;
        Assert.True(calm.Orders > stressed.Orders);
        Assert.Equal(50, stressed.Orders, 9);
        Assert.Equal(0, HouseholdBudget.Plan(old, 100, 600, 700, 50, .95, 0, 1)!.Orders, 9);
    }

    [Fact]
    public void OnlyHouseholdsPayingEssentialsCanReplaceLostCashFromTheirOwnReserve()
    {
        static double Orders(double savings, double committed)
        {
            var prior = Budgets(savings, savings, savings, savings, savings);
            return HouseholdBudget.Plan(prior, 100, savings * 5, committed, 50, .95, 1, 1)!.Orders;
        }
        Assert.Equal(Orders(0, 0), Orders(120, 0), 9);
        Assert.True(Orders(0, 20) < Orders(120, 20));
        Assert.True(Orders(120, 20) < Orders(120, 0));
    }

    [Fact]
    public void SpendingOnlyReboundsFromPersistentCashBuffersAndLowExpenses()
    {
        static double Orders(double savings, double spent, double stress = 0)
        {
            var previous = Budgets(savings, savings, savings, savings, savings);
            previous = previous with { Groups = [.. previous.Groups.Select(g => g with { Expenses = spent })] };
            return HouseholdBudget.Plan(previous, 100, savings * 5, 0, 40, .95, stress, 1)!.Orders;
        }
        // Twenty per group, including one month of cash flow. A reserve of
        // six months still provides no extra lift for low past spending.
        Assert.Equal(Orders(120, 20), Orders(120, 5), 9);
        Assert.True(Orders(300, 10) > Orders(300, 20));
        Assert.True(Orders(360, 10) > Orders(300, 10));
        // The extra response to low spending saturates at eighteen
        // months. Ordinary drawdown from savings still grows until 27.
        Assert.Equal(Orders(360, 0) - Orders(360, 20), Orders(720, 0) - Orders(720, 20), 9);
        Assert.Equal(Orders(540, 0), Orders(720, 0), 9);
        Assert.Equal(40, Orders(360, 0, 1), 9);
        Assert.Equal(40, Orders(0, 0), 9);
    }

    [Fact]
    public void CapitalInstallationSeparatesMaintenanceRepairsAndExpansion()
    {
        var prices = new GoodsPrices(2, 4, 1);
        var first = ProductionCapacity.Install(null, 30, 10, 6, 2, prices);
        Assert.Equal(8, first.Installed, 9);
        Assert.Equal(32, first.Pending!.Total, 9);
        Assert.Equal(20, first.Value, 9);
        var second = ProductionCapacity.Install(first.Pending, 0, 0, 0, 0, prices);
        Assert.Equal(8, second.Installed, 9);
        var third = ProductionCapacity.Install(second.Pending, 0, 0, 0, 0, prices);
        Assert.Equal(0, third.Installed, 9);
        var last = ProductionCapacity.Install(third.Pending, 0, 0, 0, 0, prices);
        Assert.Equal(24, last.Installed, 9);
        Assert.Null(last.Pending);
        Assert.Equal(100, first.Value + second.Value + third.Value + last.Value, 9);
    }

    [Fact]
    public void SectorHourlyOutputRespondsToSkillsAndInstalledEquipmentPerHour()
    {
        static double Factory(double capital, double hours, double skills) =>
            ProductionCapacity.HourlyFactor(true, capital, hours, skills);
        static double Services(double capital, double hours, double skills) =>
            ProductionCapacity.HourlyFactor(false, capital, hours, skills);
        Assert.Equal(1, Factory(2, 2, 0));
        Assert.Equal(1, Services(1, 1, 0));
        Assert.True(Factory(2, 1, 0) > Services(2, 1, 0));
        Assert.True(Services(1, 1, .2) > Factory(1, 1, .2));
        Assert.True(Factory(1, 2, 0) < 1);
    }

    [Fact]
    public void ProductivityHistoryRecordsTheRegionalPayrollIncludingDefenseExactlyOnce()
    {
        var regions = February.Value.Regions.ToDictionary(r => r.Id);
        var countries = February.Value.Countries.ToDictionary(c => c.Id);
        foreach (var country in Scenario.Countries)
        {
            if (countries[country.Id].EconomyReport is not { } report) continue;
            var workers = country.Regions.Sum(r =>
            {
                var accounts = regions[r.Id].Accounts!;
                return accounts.Production.Industry.Jobs + accounts.Production.Services.Jobs + accounts.DefensePersonnel;
            });
            Assert.Equal(workers, report.History[^1].EmployedPeople, 5);
        }
    }

    [Fact]
    public void ProductivityUsesTwelveClosesAndDoesNotExtrapolateASeasonalPeak()
    {
        static double Growth(double jobs, double inputs, params double[] output)
        {
            var history = output.Select(x => new EconomicPoint(default, x, 1, 1, 1, 1, 1, 1, 1, 1)).ToImmutableArray();
            return DevelopmentModel.ProductivityAdjustment("advanced", history, jobs, 1, 100, .21, 1, inputs, 0);
        }
        var stable = Enumerable.Repeat(1d, 12).ToArray();
        Assert.Equal(0, Growth(100, 1, 10));
        Assert.Equal(0, Growth(0, 1, stable));
        Assert.Equal(Growth(100, 1, stable), Growth(100, 1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 12), 10);
        Assert.True(Growth(120, 1, stable) > Growth(120, 0, stable));
        Assert.True(Growth(50, 1, stable) < 0);
    }

    [Fact]
    public void ProductivityAveragesJobsOverTheSameYearAndCanReadOlderMonthlyAccounts()
    {
        static EconomicPoint Point(double workers) => new(default, 1, 1, 1, 1, 1, 1, 1, 1, 1) { EmployedPeople = workers };
        static double Return(ImmutableArray<EconomicPoint> year, double currentJobs) =>
            DevelopmentModel.ProductivityAdjustment("advanced", year, currentJobs, 1, 100, .21, 1, 1, 0);
        var steady = Enumerable.Repeat(Point(100), 12).ToImmutableArray();
        var seasonal = Enumerable.Range(0, 12).Select(i => Point(i < 6 ? 60 : 140)).ToImmutableArray();
        var legacy = Enumerable.Repeat(Point(0), 12).ToImmutableArray();
        Assert.Equal(Return(steady, 100), Return(seasonal, 140), 10);
        Assert.Equal(Return(steady, 100), Return(legacy, 100), 10);
        Assert.Equal(Return(steady, 100), Return(seasonal.Insert(0, Point(10000)), 140), 10);
    }

    [Fact]
    public void ProductivityCatchUpHasAFiniteHorizonAndRequiresFunctionalEquipment()
    {
        var point = new EconomicPoint(default, 1, 1, 1, 1, 1, 1, 1, 1, 1);
        var history = Enumerable.Repeat(point, 12).ToImmutableArray();
        double Return(double years, double jobs = 4000, double investment = .24, double inputs = 1) =>
            DevelopmentModel.ProductivityAdjustment("mixed", history, jobs, 1, jobs, investment, 1,
                inputs, 0, diffusionYears: years);
        Assert.True(Return(20) > Return(10));
        Assert.True(Return(10) > Return(0));
        Assert.Equal(Return(20), Return(60));
        Assert.Equal(Return(0, jobs: 100), Return(20, jobs: 100));
        Assert.Equal(0, Return(20, investment: .08));
        Assert.Equal(0, Return(20, inputs: 0));
    }

    [Fact]
    public void OpeningOverlapRequiresAnActualPerWorkerGainAndAnExistingDemandTrend()
    {
        var month = new EconomicPoint(default, 100, 1, 1, 1, 1, 1, 1, 1, 1) { EmployedPeople = 20 };
        var year = Enumerable.Repeat(month, 12).ToImmutableArray();
        double Adjustment(double output, double jobs, double trend = .04, string group = "mixed") =>
            DevelopmentModel.OpeningOverlap(group, year, output, jobs, trend);
        Assert.Equal(0, Adjustment(110, 22));
        Assert.Equal(0, Adjustment(90, 20));
        Assert.Equal(0, Adjustment(100, 15));
        Assert.Equal(0, Adjustment(90, 15));
        Assert.Equal(0, Adjustment(110, 20, 0));
        Assert.Equal(0, Adjustment(110, 20, group: "advanced"));
        Assert.Equal(0, DevelopmentModel.OpeningOverlap("mixed", year[1..], 110, 20, .04));
        Assert.Equal(0, DevelopmentModel.OpeningOverlap("mixed", year.SetItem(0, month with { EmployedPeople = 0 }), 110, 20, .04));
        Assert.InRange(Adjustment(110, 20, .01), .001, .01);
        Assert.InRange(Adjustment(110, 20, group: "agrarian"), .001, .025);
    }

    [Fact]
    public void SingleMarketLearningIsGradualAndStopsWhenAccessEnds()
    {
        var date = new DateOnly(2006, 3, 1);
        var member = new EuropeanParticipation(EuropeanStage.Member, date, 1, 1, false, false, Admitted: date);
        var countries = new Dictionary<string, EuropeanParticipation> { ["POL"] = member };
        var eu = new EuropeanUnion(countries, 70);
        Assert.Equal(0, DevelopmentModel.MarketIntegration(null, "POL", date));
        Assert.Equal(0, DevelopmentModel.MarketIntegration(eu, "POL", date.AddMonths(24)));
        Assert.Equal(.5, DevelopmentModel.MarketIntegration(eu, "POL", date.AddYears(6)));
        var later = date.AddYears(15);
        Assert.Equal(1, DevelopmentModel.MarketIntegration(eu, "POL", later));
        Assert.Equal(0, DevelopmentModel.MarketIntegration(eu with { Dissolved = later }, "POL", later));
        countries["POL"] = member with { Stage = EuropeanStage.Former };
        Assert.Equal(0, DevelopmentModel.MarketIntegration(eu, "POL", later));
    }

    [Fact]
    public void SingleMarketAdoptionNeedsAnOutputGapSkillsAndUsableCapital()
    {
        static double Return(double jobs = 1000, double opening = 1, double investment = .24,
            double skills = 1, double supply = 1, double stress = 0)
        {
            var point = new EconomicPoint(default, 1, 1, 1, 1, 1, 1, 1, 1, 1);
            var year = Enumerable.Repeat(point, 12).ToImmutableArray();
            double Growth(double integration) => DevelopmentModel.ProductivityAdjustment("mixed", year,
                jobs, opening, jobs, investment, skills, supply, stress, integration);
            return Growth(1) - Growth(0);
        }
        Assert.InRange(Return(), .01, .04);
        Assert.InRange(Return(jobs: 600), .001, Return() - .001);
        Assert.Equal(0, Return(jobs: 400));
        Assert.Equal(0, Return(opening: .4));
        Assert.Equal(0, Return(investment: .08));
        Assert.Equal(0, Return(skills: 0));
        Assert.Equal(0, Return(supply: 0));
        Assert.Equal(0, Return(stress: 1));
    }

    [Fact]
    public void SectorHoursAndQuintilesReconcileWithSettledRegionalAccounts()
    {
        var world = February.Value;
        var engine = new WorldEngine(Scenario);
        var next = world.Date.AddMonths(1);
        while (world.Date < next) world = engine.Advance(world, true);
        var regions = world.Regions.ToDictionary(r => r.Id);
        foreach (var id in new[] { "USA", "CZE", "UGA", "CHN", "PLW" })
        {
            var report = world.Countries.Single(c => c.Id == id).EconomyReport!;
            var rows = Scenario.Countries.Single(c => c.Id == id).Regions.Select(r => regions[r.Id].Accounts!).ToArray();
            var jobs = rows.Sum(r => r.Production.Industry.Jobs + r.Production.Services.Jobs + r.DefensePersonnel);
            Assert.Equal(jobs, report.History[^1].EmployedPeople, 6);
            var hours = rows.Sum(r => r.Production.Industry.WorkedHours + r.Production.Services.WorkedHours);
            Assert.InRange(Math.Abs(report.Industries.Sum(b => b.WorkedHours) / hours - 1), 0, 1e-8);
            Assert.All(report.Industries, b => Assert.True(b.WorkedHours >= 0 && double.IsFinite(b.RealValuePerHour)));
            var shopping = rows.Sum(r => r.Expenditure.HouseholdConsumption);
            Assert.InRange(Math.Abs(report.Households.Groups.Sum(g => g.Expenses) / shopping - 1), 0, 1e-8);
            Assert.InRange(Math.Abs(rows.Sum(r => r.QuintileExpenses.Sum()) / shopping - 1), 0, 1e-8);
        }
    }
}
