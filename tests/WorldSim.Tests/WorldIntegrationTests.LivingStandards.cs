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
            var hours = rows.Sum(r => r.Production.Industry.WorkedHours + r.Production.Services.WorkedHours);
            Assert.InRange(Math.Abs(report.Industries.Sum(b => b.WorkedHours) / hours - 1), 0, 1e-8);
            Assert.All(report.Industries, b => Assert.True(b.WorkedHours >= 0 && double.IsFinite(b.RealValuePerHour)));
            var shopping = rows.Sum(r => r.Expenditure.HouseholdConsumption);
            Assert.InRange(Math.Abs(report.Households.Groups.Sum(g => g.Expenses) / shopping - 1), 0, 1e-8);
            Assert.InRange(Math.Abs(rows.Sum(r => r.QuintileExpenses.Sum()) / shopping - 1), 0, 1e-8);
        }
    }
}
