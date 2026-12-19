using System.Collections.Immutable;
using System.Text.Json;
using WorldSim.Core;
using WorldSim.Data;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    private static IndustryBranch Branch(string name, double jobs, double orders, double profit = 10) =>
        new(name, 100, 50, jobs, 100, 0, orders, 1, profit, 0, .1, 10, 1, 1, 0, 0, 10);

    [Fact]
    public void CapitalWearAndNewInvestmentOnlyChangeTheAllocationOfInstalledStock()
    {
        ImmutableArray<IndustryBranch> old = [Branch("Electronics", 8, 90), Branch("Mining", 4, 105)];
        var loss = SectorNetwork.Capital(old, 150, [.5, .5], [1, 0], .01);
        var expansion = SectorNetwork.Capital(old, 230, [.5, .5], [1, 0], .01);
        Assert.Equal(150, loss.Sum(), 9);
        Assert.True(loss[0] < loss[1]);
        Assert.Equal(230, expansion.Sum(), 9);
        Assert.True(expansion[0] > expansion[1]);
        Assert.Equal(99.25, expansion[1], 9);
        Assert.Equal(0, SectorNetwork.Capital(old, 0, [.5, .5], null, .01).Sum());
    }

    [Fact]
    public void CompositionIsNormalizedAndMovesGraduallyWithActualEmploymentAndOutput()
    {
        var p = CalibrationParameters.Default;
        var farms = SectorNetwork.Close(null, [Branch("Agriculture", 100, 90)], .8, 1, .2, .4, p);
        var next = SectorNetwork.Close(farms, [Branch("Machinery", 100, 110)], .8, 1, .2, .4, p);
        Assert.Equal(1, farms.Mix.Farm);
        Assert.Equal(1, next.Mix.Industry + next.Mix.Farm, 10);
        Assert.Equal(1 / p.AdjustmentMonths, next.Mix.Industry, 10);
        Assert.True(next.InformalPressure > 0);
        Assert.Equal(0, next.Sectors[0].CashUsed);
        Assert.Equal(0, SectorNetwork.Close(null, [], 0, 0, 0, 1, p).OutputEffect);
    }

    [Fact]
    public void InputShortfallReducesUtilizationAndHiringWithoutDestroyingPotential()
    {
        var p = CalibrationParameters.Default;
        ImmutableArray<IndustryBranch> branches = [Branch("Machinery", 12, 118), Branch("Transport", 8, 98)];
        var full = SectorNetwork.Close(null, branches, 1, 1, .7, .1, p);
        var rationed = SectorNetwork.Close(null, branches, 0, 1, .7, .1, p);
        Assert.True(full.OutputEffect > rationed.OutputEffect);
        Assert.True(full.ExportQuality > rationed.ExportQuality);
        Assert.True(full.Sectors[0].Utilization > rationed.Sectors[0].Utilization);
        Assert.True(full.Sectors[0].Hiring > rationed.Sectors[0].Hiring);
        Assert.Equal(full.Sectors[0].Potential, rationed.Sectors[0].Potential);
        Assert.NotEqual(full.Sectors[0].Potential, full.Sectors[1].Potential);
    }

    [Fact]
    public void FirmsDrawOnlyPreviouslyRetainedRealEarnings()
    {
        var p = CalibrationParameters.Default;
        var gains = SectorNetwork.Close(null, [Branch("Finance", 10, 110, 30)], 1, 2, .5, 0, p);
        var losses = SectorNetwork.Close(gains, [Branch("Finance", 10, 50, -2)], 1, 4, .5, .1, p);
        var exhausted = SectorNetwork.Close(losses, [Branch("Finance", 10, 40, -100)], 1, 4, .5, .1, p);
        Assert.Equal(15 * p.CashRetention, gains.Sectors[0].CashSaved, 10);
        Assert.Equal(.5, losses.Sectors[0].CashUsed, 10);
        Assert.Equal(0, exhausted.Sectors[0].Cash);
        Assert.Equal(gains.Sectors[0].Cash, losses.Sectors[0].CashUsed + exhausted.Sectors[0].CashUsed, 10);
    }

    [Fact]
    public void CreditIsAnIdentifiedPartOfPortfolioAndAmortizesFromReceipts()
    {
        var member = PoolMember("UGA", 200, 300, 180);
        ExternalAccounts Settle(CountryState c, double exports) =>
            EconomicFinance.External(c, 1000, exports, 300, 0, 0, 0, 0, .02, .02, false, 1,
                integration: 1, calibratedMonth: new(2012, 1, 1), parameters: CalibrationParameters.Default);
        var issued = Settle(member, 180);
        Assert.True(issued.TradeCredit!.DrawUsd > 0);
        Assert.Equal(issued.TradeCredit.DrawUsd, issued.TradeCredit.OutstandingUsd);
        var repaid = Settle(member with { EconomyReport = member.EconomyReport! with { External = issued } }, 500);
        Assert.Equal(issued.TradeCredit.OutstandingUsd, repaid.TradeCredit!.RepaidUsd, 9);
        Assert.Equal(0, repaid.TradeCredit.OutstandingUsd);
        foreach (var fx in new[] { issued, repaid })
            Assert.Equal(0, fx.CurrentUsd + fx.PortfolioUsd + fx.InterventionUsd, 8);
    }

    [Theory]
    [InlineData("{\"Unknown\":1}")]
    [InlineData("{\"CreditShare\":0.2,\"CreditShare\":0.1}")]
    [InlineData("{\"CapitalWear\":0.9}")]
    [InlineData("{\"ImportResponse\":1e999}")]
    [InlineData("{\"ExportResponse\":\"1\"}")]
    public void RejectsUnknownAmbiguousAndUnsafeParameterValues(string content) =>
        Assert.Throws<InvalidDataException>(() => CalibrationParameters.Read(content));

    [Fact]
    public void RegistryMatchesEveryDefaultAndOverrideIsLocal()
    {
        var defaults = JsonSerializer.SerializeToElement(CalibrationParameters.Default);
        Assert.Equal(defaults.EnumerateObject().Count(), CalibrationParameters.Registry.Count);
        foreach (var (name, spec) in CalibrationParameters.Registry)
        {
            Assert.Equal(spec.Initial, defaults.GetProperty(name).GetDouble());
            Assert.InRange(spec.Initial, spec.Minimum, spec.Maximum);
        }
        var modified = CalibrationParameters.Read("{\"ImportResponse\":0}");
        Assert.Equal(0, modified.ImportResponse);
        Assert.True(CalibrationParameters.Default.ImportResponse > 0);
        Assert.Equal(CalibrationParameters.Default.CashRetention, modified.CashRetention);
    }

    [Fact]
    public void MonthlyCloseConservesOrdersAndRestoresSectorState()
    {
        var world = February.Value;
        var borrower = world.Countries.Single(c => c.Id == "UGA");
        var network = borrower.Progress!.Review!.Network!;
        var json = JsonSerializer.Serialize(network, ScenarioLoader.JsonOptions);
        var restored = JsonSerializer.Deserialize<ProductionNetwork>(json, ScenarioLoader.JsonOptions)!;
        Assert.Equal(network.Mix, restored.Mix);
        Assert.Equal(network.Sectors.ToArray(), restored.Sectors.ToArray());
        var orders = world.Countries.Select(c => c.EconomyReport?.External.Other).Where(x => x?.Orders != null).ToArray();
        Assert.True(orders.Length > 100);
        foreach (var x in orders)
        {
            var o = x!.Orders!;
            Assert.True(o.RequestedUsd >= o.FundedUsd && o.FundedUsd >= o.ApprovedUsd);
            Assert.True(o.ApprovedUsd + 1e-6 >= o.MatchedUsd && o.MatchedUsd + 1e-6 >= x.Purchases);
        }
    }
}
