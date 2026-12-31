using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void AdditionalServicesUseLastBudgetAndWithdrawWhenBillsAreOverdue()
    {
        var government = February.Value.Countries.Single(c => c.Id == "UGA");
        var budget = new BudgetAccounts(250, 160, 90, 0, 0, 0, 0);
        var report = government.EconomyReport!;
        var plan = new FiscalPolicy(0, 1, 1, new(.05, .06, 65, 0));
        FiscalPolicy Review(double years, double debt, BudgetAccounts last) => FiscalPolicy.Services(plan, government with
        {
            Budget = last,
            EconomyReport = report with { Treasury = report.Treasury with { DebtRatio = debt }, Funding = null }
        }, 1000, 1000, years);
        Assert.Equal(plan, Review(5, 0, budget));
        Assert.Equal(plan, Review(10, 1, budget));
        var funded = Review(10, .2, budget);
        Assert.InRange(funded.SupplementaryShare, .0001, .006);
        var unit = Economy.PublicServiceBudget(1000, report.History[^1].Prices);
        Assert.Equal(funded.SupplementaryShare * 1000, (funded.CivilFunding - plan.CivilFunding) * unit + funded.ExtraTransfers * 1000, 8);
        Assert.True(funded.ExtraTransfers > 0);
        // A price shock can raise the nominal appropriation without
        // multiplying the number of real public services overnight.
        var shock = FiscalPolicy.Services(plan with { Credit = new(.05, .06, 65e6, 0) }, government with
        {
            Budget = new BudgetAccounts(250e6, 160e6, 90e6, 0, 0, 0, 0),
            EconomyReport = report with
            {
                Treasury = report.Treasury with { DebtRatio = .2 },
                Funding = null,
                History = [report.History[^1] with { Prices = 1e6 }]
            }
        }, 1e9, 1000, 10);
        Assert.InRange(shock.CivilFunding, 1, 1.30);
        Assert.True(shock.ExtraTransfers > funded.ExtraTransfers);
        var stressed = Review(10, .2, budget with { SupplementaryShare = funded.SupplementaryShare, PaymentArrears = 10 });
        Assert.True(stressed.SupplementaryShare < funded.SupplementaryShare);
    }

    [Fact]
    public void PrecautionaryPurchasesRequireReceiptsAndSettleThroughTheFinancialAccount()
    {
        var country = February.Value.Countries.Single(c => c.Id == "UGA");
        var report = country.EconomyReport!;
        ExternalAccounts Settle(double trade, bool common = false, double integration = 0) => EconomicFinance.External(country with
        {
            Progress = null,
            Budget = null,
            Banking = null,
            // Isolate reserve purchases from capital flight and prior debt service.
            EconomyReport = report with
            {
                ExportCycle = null,
                External = report.External with { ReservesUsd = 5, Credibility = 1, TradeCredit = null }
            }
        }, 1000, trade, trade, 0, 0, 0, 0, .02, .02, false, 1, commonCurrency: common, integration: integration);
        Assert.Equal(5, Settle(0).ReservesUsd, 9);
        Assert.Equal(5, Settle(100, true).ReservesUsd, 9);
        Assert.Equal(5, Settle(0, integration: 1).ReservesUsd, 9);
        var purchase = Settle(100);
        var integrated = Settle(100, integration: 1);
        Assert.True(integrated.ReservesUsd > purchase.ReservesUsd);
        Assert.Equal(5, integrated.ReservesUsd + integrated.InterventionUsd, 9);
        Assert.Equal(0, integrated.PortfolioUsd + integrated.InterventionUsd, 9);
        Assert.InRange(purchase.ReservesUsd, 5.01, 17);
        Assert.Equal(5, purchase.ReservesUsd + purchase.InterventionUsd, 9);
        Assert.Equal(0, purchase.PortfolioUsd + purchase.InterventionUsd, 9);
    }

    [Fact]
    public void FailedPegDoesNotCompoundTheSameLiquidityShockIndefinitely()
    {
        var pressure = MarketDynamics.CurrencyRun(.24, 0, 100, 0);
        Assert.InRange(pressure, .01, .08);
        Assert.Equal(0, MarketDynamics.CurrencyRun(.24, 100, 100, 0));
        Assert.Equal(0, MarketDynamics.CurrencyRun(.24, 0, 0, 0));
        Assert.Equal(0, MarketDynamics.CurrencyRun(.24, 0, 100, MarketDynamics.ExchangeCorrection(3, 1, 0)));
        Assert.True(MarketDynamics.CurrencyRun(.24, 0, 100, -.01) < pressure);
    }

    [Fact]
    public void FamilyTransitionIsGradualAndNeedsEvidenceOfSurvival()
    {
        var baseline = new HistoricalYearCalibration(2000, .023, .008);
        double Change(double years) => PopulationDynamics.FamilyTransition(baseline, .7, years);
        Assert.Equal(0, Change(5));
        Assert.InRange(Change(10), 0.01, Change(18) - .01);
        Assert.Equal(Change(18), Change(100));
        Assert.Equal(0, PopulationDynamics.FamilyTransition(null, .7, 18));
        Assert.Equal(0, PopulationDynamics.FamilyTransition(baseline with { DeathRate = .016 }, .7, 18));
        Assert.Equal(0, PopulationDynamics.FamilyTransition(baseline with { BirthRate = .009 }, .7, 18));
    }
}
