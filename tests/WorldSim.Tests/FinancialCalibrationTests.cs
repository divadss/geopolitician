using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed class FinancialCalibrationTests
{
    [Fact]
    public void DepositFundingSoftensChangesInThePolicyRate()
    {
        static double Offer(double deposits, double rate, bool calibrated)
        {
            var balance = new BankingBalance(50, 0, 40, 10, deposits, 80 - deposits, 20);
            var month = new DateOnly(2000, 1, 1);
            var model = new BankingModel(new("A", month, balance, .08, .08, .02, .4, .08, .1, 0, 0, 0), .04, calibrated);
            return model.Prepare(model.Open(), month, rate, 10, 0, 0).Terms(1, 1, 10).LendingRate;
        }

        Assert.Equal(.08, Offer(70, .04, true), 10);
        Assert.Equal(.10, Offer(70, .06, false), 10);
        Assert.InRange(Offer(70, .06, true), .09, .099);
        Assert.True(Offer(70, .06, true) < Offer(20, .06, true));
        Assert.True(Offer(70, .02, true) > Offer(20, .02, true));
    }

    [Fact]
    public void DollarUsersShareThePublishedPriceBasketWithABoundedCrisisResponse()
    {
        Assert.Equal(.02 / 12, MarketDynamics.ReferenceInflation(0, 0));
        Assert.Equal(0, MarketDynamics.ReferenceInflation(0, 100));
        var blended = MarketDynamics.ReferenceInflation(.02 * 75 + .04 * 25, 100);
        Assert.Equal(1.025, Math.Pow(1 + blended, 12), 10);
        Assert.Equal(1.10, Math.Pow(1 + MarketDynamics.ReferenceInflation(120, 100), 12), 10);
        Assert.Equal(.94, Math.Pow(1 + MarketDynamics.ReferenceInflation(-20, 100), 12), 10);
    }

    [Fact]
    public void InterestSpreadHasBoundedMonthlyEffectAndRespectsMarketAccess()
    {
        Assert.Equal(0, MarketDynamics.InterestRateEffect(0, 1));
        Assert.Equal(0, MarketDynamics.InterestRateEffect(.10, 0));
        Assert.Equal(-.001, MarketDynamics.InterestRateEffect(.04, 1), 12);
        Assert.Equal(.001, MarketDynamics.InterestRateEffect(-.04, 1), 12);
        Assert.Equal(-.0005, MarketDynamics.InterestRateEffect(.04, .5), 12);
        Assert.Equal(.003, MarketDynamics.InterestRateEffect(-.80, 1), 12);
        Assert.Equal(-.0015, MarketDynamics.InterestRateEffect(.80, .5), 12);
    }

    [Fact]
    public void ExchangeAdjustmentUsesOnlyRealDivergenceAndDoesNotEraseACrisis()
    {
        var foreign = Math.Pow(1.02, 10);
        Assert.Equal(0, MarketDynamics.ExchangeCorrection(2, 2 * foreign, 120));
        Assert.Equal(0, MarketDynamics.ExchangeCorrection(1.15, foreign, 120));
        Assert.Equal(0, MarketDynamics.ExchangeCorrection(1, 1.6, 120, 1.6));
        Assert.True(MarketDynamics.ExchangeCorrection(1, 1.6, 120, 1) > 0);
        Assert.True(MarketDynamics.ExchangeCorrection(1, 1, 120, 1.6) < 0);
        var depreciation = MarketDynamics.ExchangeCorrection(2, foreign, 120);
        var appreciation = MarketDynamics.ExchangeCorrection(.5, foreign, 120);
        Assert.InRange(depreciation, -.04, -.001);
        Assert.Equal(-depreciation, appreciation, 10);
        Assert.Equal(-.04, MarketDynamics.ExchangeCorrection(100, foreign, 120));
    }

    [Fact]
    public void PersistentInflationGapHasFiniteEffectAndRatesNormalizeAfterDisinflation()
    {
        static double Close(double rate, double inflation) =>
            MarketDynamics.PolicyRate(rate, .02, inflation, .75, 0);

        var rate = .0325;
        Assert.Equal(rate, Close(rate, .02), 10);
        for (var month = 0; month < 120; month++) rate = Close(rate, .06);
        Assert.InRange(rate, .0884, .0886);
        var firstCut = Close(rate, .02);
        Assert.InRange(firstCut, .0326, rate - .0001);
        for (var month = 0; month < 60; month++) rate = Close(rate, .02);
        Assert.InRange(rate, .0325, .033);
        Assert.Equal(0, Close(0, -.10));
    }

    [Fact]
    public void ASeasonalHarvestDoesNotChangeAnnualDebtAndLoanExposure()
    {
        var bank = new BankingState(default, new(600, 0, 0, 0, 500, 0, 100), 0, 0, 0, false, false);
        var country = new CountryState("A", 50, 0, 1, 0, 0, 0, 900, default, 0, Banking: bank);
        FundingConditions Close(double month, double annual) =>
            FundingCycle.Close(country, month, 0, true, 1, annualNominal: annual);
        var normal = Close(100, 1200);
        Assert.Equal(normal, Close(200, 1200));
        Assert.Equal(normal, Close(40, 1200));
        var recession = Close(100, 800);
        Assert.True(recession.Vulnerability > normal.Vulnerability);
        Assert.True(recession.Stress > normal.Stress);
    }
}
