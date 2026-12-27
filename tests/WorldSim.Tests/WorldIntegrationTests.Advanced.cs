using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void AdvancedAccountsBalanceAndRedistributeOnce()
    {
        var world = February.Value;
        foreach (var country in world.Countries.Where(c => EconomicHistory.Advanced(c.Id) != null))
        {
            var report = country.EconomyReport!;
            var fx = report.External;
            Assert.Equal(0, fx.CurrentUsd + fx.InvestmentInUsd - fx.InvestmentOutUsd +
                fx.PortfolioUsd + fx.InterventionUsd + country.Progress!.Finance.NetBorrowingUsd, 6);
            Assert.InRange(report.Treasury.ForeignBidShare, .01, .7);
            Assert.InRange(report.Treasury.ForeignHeld, report.Treasury.ForeignCurrency, country.Debt);
            Assert.InRange(country.Progress.LifeExpectancy, EconomicHistory.Advanced(country.Id)!.Life - 2,
                EconomicHistory.Advanced(country.Id)!.Life + 2);
        }
        var us = world.Countries.Single(c => c.Id == "USA");
        Assert.Equal(0, us.EconomyReport!.Treasury.ForeignCurrency);
        Assert.True(us.EconomyReport.Treasury.ForeignHeld > 0);
        var ids = Scenario.Countries.Single(c => c.Id == "USA").Regions.Select(r => r.Id).ToHashSet();
        var regions = world.Regions.Where(r => ids.Contains(r.Id)).ToArray();
        Assert.Equal(0, regions.Sum(r => r.Community!.FederalTransfer), 6);
        Assert.Contains(regions, r => r.Community!.FederalTransfer > 0);
        Assert.Contains(regions, r => r.Community!.EmploymentShift < 0);
        Assert.True(regions.Sum(r => r.Accounts!.Production.RealElectricity) > 0);
        Assert.All(regions, r =>
        {
            Assert.Equal(0, r.Accounts!.StatisticalDiscrepancy, 6);
            Assert.InRange(r.Community!.LocalReceipts, 0, r.Community.LocalBudget);
            Assert.True(r.Accounts.HouseholdSavings >= 0);
        });
    }

    [Fact]
    public void ReserveDemandBuffersDeficitsButDoesNotGuaranteeFunding()
    {
        var us = February.Value.Countries.Single(c => c.Id == "USA");
        var stock = us.EconomyReport!.External.ReservesUsd;
        ExternalAccounts Close(CountryState country) => EconomicFinance.External(country, 800000, 90000,
            135000, 0, 0, 0, 0, .02, .02, false, 1);
        var dollar = Close(us);
        var smallerIssuer = Close(us with { Id = "CAN" });
        var distressed = Close(us with { Budget = us.Budget! with { PaymentArrears = 100 } });
        Assert.True(dollar.InterventionUsd < smallerIssuer.InterventionUsd);
        Assert.True(dollar.InterventionUsd < distressed.InterventionUsd);
        foreach (var fx in new[] { dollar, smallerIssuer, distressed })
        {
            Assert.Equal(stock, fx.ReservesUsd + fx.InterventionUsd, 6);
            Assert.Equal(0, fx.CurrentUsd + fx.PortfolioUsd + fx.InterventionUsd, 6);
        }
    }

    [Fact]
    public void MonetaryMandatesRespondDifferentlyAndCreditRepricesGradually()
    {
        var opening = new CurrencyState("USD", .05, 1);
        var fed = MarketDynamics.MonetaryPolicy(opening, .02, .02, .9, -.01, .02);
        var ecb = MarketDynamics.MonetaryPolicy(opening with { Id = "EUR" }, .02, .02, .9, -.01, .02);
        Assert.True(fed.Rate < ecb.Rate && ecb.Rate < opening.PolicyRate);
        Assert.Equal(opening.PolicyRate, fed.Lending);
        var next = MarketDynamics.MonetaryPolicy(opening with { PolicyRate = fed.Rate, TransmittedRate = fed.Lending },
            .02, .02, .9, -.01, .02);
        Assert.True(next.Lending > fed.Rate && next.Lending < fed.Lending);
    }

    [Fact]
    public void BothHousesMustOverrideVetoAndRestoreAppropriations()
    {
        var congress = February.Value.Countries.Single(c => c.Id == "USA").Politics!.Congress!;
        Assert.Equal("Vetoed", FederalPolitics.Assent(289, 435, 67, 100, true));
        Assert.Equal("Vetoed", FederalPolitics.Assent(290, 435, 66, 100, true));
        Assert.Equal("Veto overridden", FederalPolitics.Assent(290, 435, 67, 100, true));
        var interim = FederalPolitics.Budget(congress, 218, 435, 50, true, true);
        var closed = FederalPolitics.Budget(interim, 218, 435, 51, false, false);
        var restored = FederalPolitics.Budget(closed, 218, 435, 51, true, false);
        Assert.Equal("Continuing resolution", interim.Appropriations);
        Assert.Equal("Shutdown", closed.Appropriations);
        Assert.True(FederalPolitics.Funding(closed) < FederalPolitics.Funding(interim));
        Assert.Equal(2, closed.BudgetRounds);
        Assert.Equal(0, restored.BudgetRounds);
        Assert.Equal(1, FederalPolitics.Funding(restored));
    }

    [Theory]
    [InlineData(2000)]
    [InlineData(2004)]
    public void PresidentialPrimariesCountEachStateAndDistrictOncePerParty(int year)
    {
        var recorded = Scenario.Countries.Single(c => c.Id == "USA");
        var definition = PoliticalOpening.Prepare(recorded, Scenario.Start);
        var country = February.Value.Countries.Single(c => c.Id == "USA");
        var life = country.Politics!;
        var congress = life.Congress!;
        Assert.NotEmpty(congress.Primaries!);
        var original = congress with { Primaries = null, PrimaryMonth = null };
        var historical = FederalPolitics.Close(original, original, recorded, country, life.Parties, life.Regions,
            new(2000, 2, 1), 2000);
        Assert.Null(historical.Primaries);
        var next = year == 2000 ? country :
            country with { ExecutiveCycle = country.ExecutiveCycle! with { NextElection = new(2004, 11, 2) } };
        for (int month = 2; month <= 6; month++)
        {
            congress = FederalPolitics.Close(congress, congress, definition, next, life.Parties, life.Regions,
                new(year, month, 1), 2000);
            Assert.Same(congress, FederalPolitics.Close(congress, congress, definition, next, life.Parties, life.Regions,
                new(year, month, 6), 2000));
        }
        var fields = congress.Primaries!.GroupBy(c => c.Party).ToArray();
        Assert.Equal(life.Parties.Count(p => p.Admitted), fields.Length);
        Assert.All(fields, team =>
        {
            Assert.Equal(3, team.Select(p => p.Name).Distinct().Count());
            Assert.Equal(51, team.Sum(p => p.States));
            Assert.Equal(538, team.Sum(p => p.Delegates));
        });
    }
}
