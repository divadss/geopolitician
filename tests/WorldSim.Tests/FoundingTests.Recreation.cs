using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class FoundingTests
{
    [Fact]
    public void RecreationCabinetSetsIndependentRatesAndCanStopBothGrants()
    {
        var engine = new WorldEngine(Scenario);
        var world = Presidential.Value;
        var cmd = new CabinetCommand("recreation", Mode: "fixed", Amount: 2, Threshold: 1);
        Assert.Throws<InvalidOperationException>(() => Direct(engine, world, cmd with { Threshold = 6 }));
        Assert.Throws<InvalidOperationException>(() => Direct(engine, world, cmd with { Amount = -1 }));
        var revised = Direct(engine, world, cmd);
        Assert.Equal(new RecreationPolicy(2, 1), revised.Countries[^1].PublicAffairs!.Grants);
        Assert.Equal(world.Countries[^1].Budget, revised.Countries[^1].Budget);
        Assert.Throws<InvalidOperationException>(() => Direct(engine, revised, cmd));
        var stopped = Direct(engine, revised, cmd with { Amount = 0, Threshold = 0 });
        Assert.Equal(new RecreationPolicy(0, 0), stopped.Countries[^1].PublicAffairs!.Grants);
        var auto = Direct(engine, stopped, new("recreation", Mode: "auto"));
        Assert.Null(auto.Countries[^1].PublicAffairs!.Grants);
    }

    [Fact]
    public void RecreationMonthlyCloseReconcilesGrantsWithLocalPayments()
    {
        var engine = new WorldEngine(Scenario);
        var world = February.Value;
        var month = world.Date.AddDays(1 - world.Date.Day);
        var c = world.Countries.Single(x => x.Id == "CZE");
        var revised = c with
        {
            Budget = c.Budget! with { Cash = c.Budget.StabilizationFund + c.Debt + 6 * c.Budget.Revenue },
            PublicAffairs = c.PublicAffairs! with { Grants = new(3, 1) }
        };
        var closed = Until(engine, world with { Countries = world.Countries.Replace(c, revised) }, month.AddMonths(1));
        var state = closed.Countries.Single(x => x.Id == c.Id);
        var report = Assert.IsType<RecreationReport>(state.PublicAffairs!.Recreation);
        Assert.Equal(month, report.Month);
        Assert.True(report.SportPaid > 0);
        Assert.Equal(3 * report.SportPaid, report.CulturePaid, 8);
        var areas = Scenario.Countries.Single(x => x.Id == c.Id).Regions.Select(d =>
            closed.Regions.Single(r => r.Id == d.Id).Recreation!).ToArray();
        Assert.Equal(report.CulturePaid, areas.Sum(a => a.CulturePaid), 8);
        Assert.Equal(report.SportPaid, areas.Sum(a => a.SportPaid), 8);
        Assert.True(areas.Max(a => a.Culture) > areas.Min(a => a.Culture));
        var last = state.PublicAccounts!.Months[^1];
        Assert.Equal(state.Budget!.Cash, last.Cash);
        Assert.Equal(state.Budget.PublicInvestment, last.Charges.Amount(BudgetChapter.Construction));
        Assert.True(state.Budget.PublicInvestment >= report.CulturePaid + report.SportPaid);
        Assert.True(last.MatchesBalance(state.Budget.Balance));
        Assert.Contains(closed.Countries, x => x.Id != c.Id && x.PublicAffairs?.Recreation?.SportPaid > 0);
    }

    [Theory]
    [InlineData("BRA")]
    [InlineData("JPN")]
    public void RecreationIsCashLimitedAndBenefitsAccumulateOnlyWhenFunded(string id)
    {
        var world = February.Value;
        var engine = new WorldEngine(Scenario);
        var c = world.Countries.Single(x => x.Id == id);
        var index = world.Countries.IndexOf(c);
        var available = .00001;
        var month = world.Date.AddDays(1 - world.Date.Day);
        var presence = DisplacementLedger.PresenceChanges(world.Security, world.Migration);
        var areas = world.Regions.ToBuilder();
        var state = c with
        {
            Assembly = null,
            Budget = c.Budget! with { PaymentArrears = 0, StabilizationFund = 1, Cash = 1 + available },
            PublicAffairs = c.PublicAffairs! with { Grants = new(1, 2) }
        };
        var limited = engine.SettleRecreation(world, index, state, month, areas, presence);
        Assert.Equal(1, limited.Budget!.Cash, 9);
        var report = limited.PublicAffairs!.Recreation!;
        Assert.Equal(available / 3, report.CulturePaid, 9);
        Assert.Equal(2 * available / 3, report.SportPaid, 9);
        Assert.Same(limited, engine.SettleRecreation(world, index, limited, month, areas, presence));
        var blocked = state with { Budget = state.Budget! with { PaymentArrears = 1 } };
        var paused = engine.SettleRecreation(world, index, blocked, month, world.Regions.ToBuilder(), presence);
        Assert.Equal(blocked.Budget, paused.Budget);
        Assert.Equal(0, paused.PublicAffairs!.Recreation!.CulturePaid);
        Assert.Equal(0, paused.PublicAffairs.Recreation.SportPaid);

        RecreationReport AfterFiveYears(int culture, int sport)
        {
            var history = world.Regions.ToBuilder();
            var step = state with { PublicAffairs = state.PublicAffairs! with { Grants = new(culture, sport) } };
            for (int i = 0; i < 60; i++)
            {
                step = step with { Budget = state.Budget! with { Cash = 1e9 } };
                step = engine.SettleRecreation(world, index, step, month.AddMonths(i), history, presence);
            }
            return step.PublicAffairs!.Recreation!;
        }
        var zero = AfterFiveYears(0, 0);
        var arts = AfterFiveYears(4, 0);
        var clubs = AfterFiveYears(0, 4);
        Assert.True(arts.Culture > zero.Culture && arts.SoftPower > zero.SoftPower);
        Assert.Equal(zero.Participation, arts.Participation);
        Assert.True(clubs.Facilities > zero.Facilities && clubs.Participation > zero.Participation);
        Assert.True(clubs.SportStrength > zero.SportStrength);
        Assert.Equal(zero.Culture, clubs.Culture);
    }
}
