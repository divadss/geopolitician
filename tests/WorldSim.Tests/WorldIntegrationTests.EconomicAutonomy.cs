using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void AutonomyCurrencyStressAndRecoveryDoNotDependOnIssuer()
    {
        var crisis = new FinancialCrisis(0, .8, .6, 2, .5, true, 0, 0, 0, 100, 0);
        Assert.InRange(EconomicFinance.OfficialWindow(crisis, .1, false), .03, .04);
        Assert.Equal(1, EconomicFinance.OfficialWindow(crisis, .1, true));
        Assert.Equal(1, EconomicFinance.OfficialWindow(crisis with
            { Hyperinflation = false, MonthlyInflation = 0, ParallelPremium = 0 }, .9, false));
        var state = February.Value.Countries.Single(c => c.Id == "JPN");
        var peer = state with { Id = "XYZ" };
        Assert.True(MatureEconomy.Applies(peer));
        var report = state.EconomyReport! with { Inflation = -.01 };
        Assert.Equal(MatureEconomy.Close(state, report, 0, 108, 108, true),
            MatureEconomy.Close(peer, report, 0, 108, 108, true));
        Assert.False(MatureEconomy.Close(peer, report, 0, 108, 108, false).Easing);
        var young = state.Development! with { Ages = state.Development!.Ages with { Seniors = 0 } };
        Assert.False(MatureEconomy.Applies(state with { Development = young, Banking = null }));
    }

    [Fact]
    public void AutonomyFinancialServicesNeedSolventBanksAndOpenMarkets()
    {
        var state = February.Value.Countries.First(c => c.Banking != null && c.EconomyReport != null);
        var report = state.EconomyReport!;
        var balance = new BankingBalance(100, 0, 50, 150, 150, 120, 30);
        var hub = state with
        {
            Banking = state.Banking! with { Balance = balance },
            EconomyReport = report with
            {
                Treasury = report.Treasury with { AnnualNominal = 100 },
                External = report.External with { Openness = .95, Credibility = .95, ExchangePressure = 0 },
                Finance = report.Finance with { RunShare = 0 }, Funding = null
            }
        };
        Assert.True(AlpineEconomy.Fees(hub) > 0);
        Assert.True(AlpineEconomy.Haven(hub) > 0);
        Assert.Equal(AlpineEconomy.Fees(hub), AlpineEconomy.Fees(hub with { Id = "XYZ" }));
        var failed = hub with { Banking = hub.Banking with { Balance = balance with { Equity = -1 } } };
        Assert.Equal(0, AlpineEconomy.Fees(failed));
        Assert.Equal(0, AlpineEconomy.Haven(failed));
        Assert.Equal(0, AlpineEconomy.Fees(hub with { EconomyReport = hub.EconomyReport with
            { External = hub.EconomyReport.External with { Openness = 0 } } }));
    }

    [Fact]
    public void AutonomyTransportAndDepletionAffectOnlyExposedProduction()
    {
        var poor = new RegionalTransport(10, 10, 5, 5, 0, null);
        var good = new RegionalTransport(90, 90, 80, 90, 0, null);
        Assert.True(FoodMarket.Delivery(poor, 0) < FoodMarket.Delivery(good, 0));
        Assert.True(FoodMarket.Delivery(good, 1) < FoodMarket.Delivery(good, 0));
        Assert.True(MaterialMarket.Corridor(poor, 0) < MaterialMarket.Corridor(good, 0));
        Assert.True(MaterialMarket.Corridor(good, 1) < MaterialMarket.Corridor(good, 0));
        var state = February.Value.Countries.First(c => c.Progress != null && c.Development?.Observation.NominalOutputUsd > 0);
        var exhausted = new MineralAccount("ore", 0, 0, 0, 100, 0, 0, 0, 0, 0, true, true, 1, 0)
            { Deposit = new(12000, 120000, Finite: true) };
        var producer = state with { Progress = state.Progress! with { Minerals = [exhausted] } };
        Assert.True(MaterialMarket.Mining(producer).Loss > 0);
        Assert.Equal(MaterialMarket.Mining(producer), MaterialMarket.Mining(producer with { Id = "XYZ" }));
        Assert.Equal(0, MaterialMarket.Mining(state with { Progress = state.Progress with { Minerals = [] } }).Loss);
    }

    [Fact]
    public void AutonomyRegionalAuthorityAndResidenceCanChange()
    {
        Assert.Equal(0, RegionalBalance.FiscalPower(10, 10, false));
        Assert.Equal(1, RegionalBalance.FiscalPower(10, 10, true));
        Assert.True(RegionalBalance.FiscalPower(60, 50, false) > 0);
        var state = February.Value.Countries.Single(c => c.Id == "CHN");
        Assert.True(DevelopmentPlanning.Registration(state with { Id = "XYZ" }));
        Assert.False(DevelopmentPlanning.Registration(state with { Access = state.CivicAccess! with { Residence = 0 } }));
    }

    [Fact]
    public void AutonomyRestrictionsCanBeLiftedOnlyByIssuerAndOnlyFromDecisionDate()
    {
        var security = February.Value.Security!;
        var date = February.Value.Date;
        Assert.False(TradeAccess.CanLift(security, "IRN", "USA", date));
        Assert.Same(security, TradeAccess.Lift(security, "IRN", "USA", date));
        Assert.True(TradeAccess.CanLift(security, "USA", "IRN", date));
        var open = TradeAccess.Lift(security, "USA", "IRN", date);
        Assert.False(TradeAccess.CanLift(open, "USA", "IRN", date));
        Assert.Equal(0, TradeAccess.Fraction("USA", "IRN", date.AddDays(-1), TradeSector.Energy, open));
        foreach (var sector in Enum.GetValues<TradeSector>())
        {
            Assert.Equal(1, TradeAccess.Fraction("IRN", "USA", date, sector, open));
            Assert.Equal(1, TradeAccess.Fraction("USA", "IRN", date, sector, open));
        }
    }
}
