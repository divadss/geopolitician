using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void ProductiveInvestmentNeedsInputsAndCountsVentureBackedInnovationOnlyOnce()
    {
        static double Return(string group, double investment = .25, double employment = .95, double inputs = 1,
            double power = 1, double skills = 1, double venture = 0) =>
            DevelopmentModel.InvestmentProductivity(group, 5000, investment, employment, inputs, power, skills, venture);

        var full = Return("advanced");
        Assert.True(full > 0);
        Assert.Equal(full - .003, Return("advanced", venture: .003), 10);
        Assert.Equal(0, Return("advanced", venture: .03));
        Assert.True(Return("industrializing") > full);
        Assert.Equal(0, Return("industrializing", power: 0));
        Assert.Equal(0, Return("industrializing", inputs: 0));
        Assert.Equal(0, Return("industrializing", employment: .7));
        Assert.Equal(0, Return("resources", investment: .12));
        Assert.Equal(0, Return("resources", skills: 0));
        Assert.True(Return("islands") < 0);
        Assert.True(Return("mixed") > Return("mixed", investment: .12));
    }

    [Fact]
    public void GrowthCannotFinanceUnlimitedSpendingOrOverrideDefault()
    {
        var c = February.Value.Countries.Single(x => x.Id == "IND");
        var report = c.EconomyReport! with { AnnualGrowth = .06, Inflation = .025 };
        var budget = new BudgetAccounts(250, 160, 90, 0, 0, 0, 0);
        double Goal(EconomicReport accounts, BudgetAccounts last, double stress = 0) =>
            FundingCycle.FundedBalance(-.012, .35, stress, accounts, last, 1000);

        var steady = Goal(report, budget);
        Assert.InRange(steady, -.035, -.012);
        Assert.True(Goal(report with { AnnualGrowth = -.03 }, budget) > steady);
        Assert.True(Goal(report, budget with { Revenue = 30 }) > steady);
        Assert.Equal(0, Goal(report, budget, 1));
        Assert.Equal(0, Goal(report, budget with { PaymentArrears = 1 }));
        Assert.Equal(0, Goal(report with { Treasury = report.Treasury with { Rating = "D" } }, budget));
        Assert.Equal(Goal(report with { Inflation = .04 }, budget), Goal(report with { Inflation = 3 }, budget));
    }

    [Fact]
    public void SupplementarySpendingRespondsToInvestmentOnlyWithFiscalSpace()
    {
        var c = February.Value.Countries.Single(x => x.Id == "IND");
        var plan = new FiscalPolicy(0, 1, 1, new(.05, .06, 65, 0));
        var last = new BudgetAccounts(160, 122, 48, 0, 0, 0, 0);
        double Share(double investment, double debt, double stress = 0) =>
            FiscalPolicy.Services(plan, c with
            {
                Budget = last,
                Progress = null,
                Development = c.Development! with { InvestmentShare = investment },
                EconomyReport = c.EconomyReport! with
                {
                    Treasury = c.EconomyReport.Treasury with { DebtRatio = debt },
                    Funding = new(0, stress, 0, 0)
                }
            }, 1000, 1000, 10).SupplementaryShare;

        Assert.True(Share(.28, .4) > Share(.12, .4));
        Assert.Equal(0, Share(.28, 1));
        Assert.Equal(0, Share(.28, .4, .9));
    }

    [Theory]
    [InlineData(0, 100)]
    [InlineData(100, 0)]
    public void ASharedCurrencyMemberSettlesBothWaysWithoutDefendingThePeg(double exports, double imports)
    {
        var country = February.Value.Countries.Single(c => c.Id == "LCA");
        var report = country.EconomyReport!;
        var settled = EconomicFinance.External(country with
        {
            EconomyReport = report with { External = report.External with { ReservesUsd = 50 } }
        }, 500, exports, imports, 0, 0, 0, 0, .02, .02, true, 1, commonCurrency: true, integration: 1);
        Assert.Equal(50, settled.ReservesUsd);
        Assert.Equal(0, settled.InterventionUsd);
        Assert.Equal(0, settled.BufferMonths);
        Assert.Equal(0, settled.CurrentUsd + settled.PortfolioUsd, 9);
        Assert.False(settled.FloatingAfterCrisis);
    }

    [Fact]
    public void CurrencyAccessionExchangesOnlyExcessLiquidityAndSettlesTheOffset()
    {
        var country = February.Value.Countries.Single(c => c.Id == "GRC");
        var old = country.EconomyReport!.External with
        {
            ReservesUsd = 400,
            InterventionUsd = 0,
            PortfolioUsd = 12,
            ImportsUsd = 10
        };
        var annual = country.Progress!.Review!.Period with { Months = 12, Imports = 1200 };
        var settled = EconomicFinance.JoinCurrencyArea(old, annual);
        Assert.Equal(150, settled.ReservesUsd, 8);
        Assert.Equal(old.ReservesUsd, settled.ReservesUsd + settled.InterventionUsd, 8);
        Assert.Equal(old.PortfolioUsd, settled.PortfolioUsd + settled.InterventionUsd, 8);
        Assert.Equal(old.ExchangePressure, settled.ExchangePressure);
        var low = old with { ReservesUsd = 100 };
        Assert.Equal(low, EconomicFinance.JoinCurrencyArea(low, annual));
        Assert.Equal(120, EconomicFinance.JoinCurrencyArea(old, null).ReservesUsd, 8);
    }

    [Fact]
    public void ReservePlanningUsesCompletedImportsButStillNeedsReceipts()
    {
        var country = February.Value.Countries.Single(c => c.Id == "UGA");
        var report = country.EconomyReport!;
        var progress = country.Progress!;
        var review = progress.Review!;
        ExternalAccounts Close(int months, double trade) => EconomicFinance.External(country with
        {
            Progress = progress with { Review = review with { Annual = review.Period with { Months = months, Imports = 2400 } } },
            EconomyReport = report with { External = report.External with { ImportsUsd = 30, ReservesUsd = 480, Credibility = 1 } },
            Banking = null,
            Budget = null
        }, 1000, trade, trade, 0, 0, 0, 0, .02, .02, false, 1, integration: 1);
        Assert.True(Close(12, 30).ReservesUsd > Close(11, 30).ReservesUsd);
        Assert.True(Close(12, 0).ReservesUsd <= 480);
    }
}
