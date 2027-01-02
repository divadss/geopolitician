using System.Text.Json;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void ResidentLabourReconcilesPayrollWithClosingPopulation()
    {
        var payroll = new LabourMarket(300278.6785059373, 30027.86785059373, 100, .4, 20, 200,
            5000, .1, 0, 0, 0, 60, Mobility: new(280000, 0, 0, 0, 0, 0, 0, 0, 0));
        foreach (var population in new long[] { 0, 300000, 500000 })
        {
            var market = ResidentWorkforce.Split(payroll, population, 275487, .8, .5);
            var r = market.Residents!;
            Assert.Equal(Math.Min(population, payroll.Workforce), market.Workforce);
            Assert.Equal(population, r.Citizens + r.ContractWorkers + r.OtherResidents);
            Assert.InRange(r.CitizenWorkforce, 0, (double)r.Citizens);
            Assert.InRange(r.ForeignWorkforce, 0, (double)r.ContractWorkers + r.OtherResidents);
            Assert.Equal(market.Workforce, r.CitizenWorkforce + r.ForeignWorkforce, 6);
            Assert.Equal(market.Workforce * .1, r.CitizenUnemployed + r.ForeignUnemployed, 6);
            Assert.Equal(market.Workforce - market.Unemployed, r.PublicJobs + r.PrivateJobs, 6);
        }
    }

    [Fact]
    public void EconomicTransmissionUsesOnlyPriorTradingPartnersAndTheirExposure()
    {
        var world = February.Value;
        var c = world.Countries.First(z => z.EconomyReport?.External.ExportsUsd > 0);
        var r = c.EconomyReport!;
        var l = r.Links!;
        var j = world.Countries.IndexOf(world.Countries.First(z => z.Id != c.Id && z.EconomyReport != null));
        var partner = world.Countries[j];
        var p = partner.EconomyReport!;
        var exports = r.External.ExportsUsd;
        Transmission Run(double growth, bool connected)
        {
            var other = partner with { EconomyReport = p with { QuarterGrowth = growth } };
            var opening = world with { Countries = world.Countries.SetItem(j, other) };
            return EconomicLinksModel.Update(c, r, l, opening,
                connected ? new() { [j] = (exports, 0) } : new());
        }
        Assert.Equal(Run(0, false), Run(-.15, false));
        var normal = Run(0, true);
        var hit = Run(-.15, true);
        Assert.True(hit.PartnerGap > normal.PartnerGap);
        Assert.Equal(1, hit.Exposure);
        Assert.Equal(hit, JsonSerializer.Deserialize<Transmission>(JsonSerializer.Serialize(hit)));
    }

    [Fact]
    public void EconomicTransmissionDistinguishesDelayedConstructionAndForcedSales()
    {
        var healthy = February.Value.Countries[0].EconomyReport!.Links!.Cycle! with { ForcedSales = 0, CreditScar = 0 };
        var h = new HousingMarket(1000, 0, .04, 1, 1, .2, .5, "Balanced");
        HousingMarket Next(HousingMarket row, Transmission memory) =>
            MarketDynamics.Housing(row, 2400, 2400, 20, 100, .07, .9, .3, cycle: memory);
        var normal = Next(h, healthy);
        var frozen = Next(h, healthy with { CreditScar = 1, ForcedSales = .8 });
        Assert.True(frozen.Price < normal.Price);
        Assert.True(frozen.ForcedSales > 0);
        Assert.Equal(normal.Built, frozen.Built + frozen.Unfinished, 9);
        Assert.Equal(normal.Homes, frozen.Homes + frozen.Unfinished, 9);
        var recovery = Next(frozen, healthy);
        Assert.InRange(recovery.Unfinished, 0, .9 * frozen.Unfinished);
    }

    [Fact]
    public void EconomicTransmissionCreditLossOutlastsShockAndDampensInvestment()
    {
        var world = February.Value;
        var c = world.Countries[0];
        var r = c.EconomyReport!;
        var l = r.Links!;
        var bankRun = new FinancialCrisis(1, 0, 0, 1, 0, false, 0, 0, 0, 1, 0);
        var clean = r with { Crisis = null };
        var before = EconomicLinksModel.Update(c, clean, l, world, new());
        var hit = EconomicLinksModel.Update(c, clean with { Crisis = bankRun }, l, world, new());
        var repaired = c with { EconomyReport = clean with { Links = l with { Cycle = hit } } };
        var after = EconomicLinksModel.Update(repaired, clean, l, world, new());
        Assert.True(hit.Investment < before.Investment);
        Assert.True(after.CreditScar < hit.CreditScar && after.CreditScar > before.CreditScar);
    }

    [Fact]
    public void EconomicTransmissionPublicAndPrivateBalancesRemainSeparate()
    {
        foreach (var c in February.Value.Countries)
        {
            var r = c.EconomyReport!;
            var l = r.Links!;
            var m = Assert.IsType<Transmission>(l.Cycle);
            Assert.InRange(m.InsuranceCost, 0, l.Credit.Insured);
            Assert.InRange(m.InsuranceCost, 0, c.Banking?.Flows?.UnpaidWithdrawals ?? 0);
            Assert.Equal(r.External.ReservesUsd, l.Fx.LiquidUsd + l.Fx.PledgedUsd + l.Fx.FrozenUsd, 6);
            Assert.Equal(r.Finance.ConsumerLoans + r.Finance.Mortgages, r.Households.Groups.Sum(g => g.Debt), 5);
            Assert.All(r.Industries, b => Assert.True(b.Small >= 0 && b.Medium >= 0 && b.Large >= 0));
        }
    }
}
