using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void EconomicLinksReconcileWithSettledMonthlyAccounts()
    {
        var world = February.Value;
        Assert.All(world.Countries, c =>
        {
            var r = Assert.IsType<EconomicReport>(c.EconomyReport);
            var l = Assert.IsType<EconomicLinks>(r.Links);
            Assert.Equal(15, l.Producers.Length);
            Assert.Equal(5, l.Baskets.Length);
            Assert.Equal(r.Month, Assert.Single(l.Series).Month);
            Assert.Empty(l.Growth);
            Assert.Equal(1, l.Fx.Weights.Sum(w => w.Invoices), 8);
            Assert.Equal(1, l.Fx.Weights.Sum(w => w.Reserves), 8);
            CloseEnough(l.Fx.ReceiptsUsd + r.External.InterventionUsd, l.Fx.PaymentsUsd);
            CloseEnough(l.Fx.LiquidUsd + l.Fx.FrozenUsd + l.Fx.PledgedUsd, r.External.ReservesUsd);
            CloseEnough(l.Producers.Sum(p => p.Receivable), l.Producers.Sum(p => p.Payable));
            CloseEnough(l.Producers.Sum(p => p.Loans), r.Finance.BusinessLoans);
            CloseEnough(l.Banks.Sum(b => b.InterbankDebt), l.Banks.Sum(b => b.InterbankAssets));
            CloseEnough(l.Banks.Sum(b => b.Mortgages), r.Finance.Mortgages);
            CloseEnough(l.Banks.Sum(b => b.Business), r.Finance.BusinessLoans);
            CloseEnough(l.Banks.Sum(b => b.Consumer), r.Finance.ConsumerLoans);
            CloseEnough(l.Baskets.Sum(b => b.Deposits + b.Securities), r.Households.Groups.Sum(g => g.Savings));
            CloseEnough(l.Trade.ItUsd + l.Trade.TransportUsd + l.Trade.FinanceUsd +
                l.Trade.LicencesUsd + l.Trade.InsuranceUsd, r.External.Other?.Services ?? 0);
            Assert.InRange(l.Trade.ReExportUsd, 0, Math.Min(r.External.ExportsUsd, r.External.ImportsUsd));
            Assert.All(l.Producers, p =>
            {
                CloseEnough(p.Orders, p.Delivered + p.Backlog);
                Assert.InRange(p.Used, 0, p.Operable);
                Assert.InRange(p.Operable, 0, p.Installed);
                Assert.InRange(p.ImportShare, 0, 1);
            });
        });
        static void CloseEnough(double a, double b) =>
            Assert.InRange(Math.Abs(a - b), 0, 1e-8 * Math.Max(1, Math.Abs(a)));
    }

    [Fact]
    public void EconomicLinksCarryForwardAndRespondToTradeAndBankStress()
    {
        var opening = February.Value;
        var engine = new WorldEngine(Scenario);
        var world = opening;
        while (world.Date.Month == 2) world = engine.Advance(world, true);
        Assert.All(world.Countries, c =>
        {
            var l = c.EconomyReport!.Links!;
            Assert.Equal(2, l.Series.Count);
            Assert.Equal(l.Series[1].Output / l.Series[0].Output - 1, l.Growth.Sum(g => g.Points), 8);
            Assert.Equal(l.Series[0].Month.AddMonths(1), l.Series[1].Month);
        });
        foreach (var country in world.Countries.Where(c => c.Id is "USA" or "THA"))
        {
            var r = country.EconomyReport!;
            var previous = opening.Countries.Single(x => x.Id == country.Id);
            var shocked = r with
            {
                External = r.External with { ExchangePressure = .25, Openness = .05, Other = new(0, 0, 0, 0, 0) { InputCoverage = 0 } },
                Finance = r.Finance with { ForeignRisk = 1 }
            };
            var link = EconomicLinksModel.Close(previous, shocked, r.Links!.Fx.Quote,
                r.Links.Fx.Weights, [], opening, world.Security, 0, 0).Links!;
            Assert.True(link.Fx.Shortage > r.Links.Fx.Shortage);
            Assert.True(link.Bottleneck > r.Links.Bottleneck);
            Assert.True(link.Banks[^1].ParentStress >= r.Links.Banks[^1].ParentStress);
        }
        Assert.True(EconomicLinksModel.Suppliers(1, 25, .3, 1.4) < EconomicLinksModel.Suppliers(500, 85, 1, .8));
    }

    [Fact]
    public void EconomicStructureUsesTwoObservedYearsAndRespondsToCurrentOutput()
    {
        foreach (var country in February.Value.Countries.Where(c => c.Id is "USA" or "THA"))
        {
            var report = country.EconomyReport!;
            var links = report.Links!;
            var population = country.Development!.Observation.Population;
            CountryState History(int months, double perCapita)
            {
                var observations = Enumerable.Range(0, months).Select(i => links.Series[0] with
                {
                    Month = links.Series[0].Month.AddMonths(i),
                    Output = perCapita * population / 12e6
                });
                return country with { EconomyReport = report with { Links = links with { Series = [.. observations] } } };
            }

            Assert.Equal(0, EconomicLinksModel.Structure(History(23, 1000)).Weight);
            var early = EconomicLinksModel.Structure(History(24, 1000));
            var developing = EconomicLinksModel.Structure(History(84, 1000));
            var established = EconomicLinksModel.Structure(History(84, 30000));
            Assert.True(early.Weight > 0 && early.Weight < developing.Weight);
            Assert.Equal(1, developing.Weight, 8);
            Assert.True(developing.CatchUp > established.CatchUp);
            Assert.True(developing.Established < established.Established);
        }
    }
}
