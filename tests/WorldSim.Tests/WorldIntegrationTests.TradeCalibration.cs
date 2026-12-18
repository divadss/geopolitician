using System.Collections.Immutable;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void EuroParticipationRequiresConsentBeforeTheClockStartsAndAtConversion()
    {
        var world = February.Value;
        var index = world.Countries.IndexOf(world.Countries.Single(c => c.Id == "CZE"));
        var country = world.Countries[index];
        var life = country.Politics!;
        var report = country.EconomyReport!;
        var eu = world.Europe!;
        var admitted = new DateOnly(2005, 1, 1);
        var member = eu.Countries[country.Id] with
        {
            Stage = EuropeanStage.Member,
            Admitted = admitted,
            Alignment = 100
        };
        EuropeanParticipation Close(EuropeanParticipation row, DateOnly date, double mandate)
        {
            var parties = life.Parties.Select(p => p with { Program = p.Program with { Integration = mandate } });
            var current = country with
            {
                Politics = life with { Parties = [.. parties] },
                GovernmentSupport = 90,
                Budget = new(100, 100, 0, 0, 0, 0, 0),
                EconomyReport = report with
                {
                    Funding = null,
                    Crisis = null,
                    Inflation = .02,
                    Treasury = report.Treasury with { AnnualNominal = 1000, DebtRatio = .2 }
                }
            };
            var roster = eu.Countries.ToDictionary();
            roster[country.Id] = row;
            var state = world with { Countries = world.Countries.SetItem(index, current) };
            return EuropeanIntegration.Close(eu with { Countries = roster }, Scenario, state, date, null, null,
                ImmutableArray.CreateBuilder<WorldEvent>()).Countries[country.Id];
        }

        Assert.Null(Close(member, admitted.AddMonths(12), 90).Parity);
        Assert.Null(Close(member, admitted.AddMonths(24), 45).Parity);
        var started = Close(member, admitted.AddMonths(24), 90);
        Assert.Equal(1, started.ConvergenceMonths);
        Assert.NotNull(started.Parity);
        var ready = started with { ConvergenceMonths = 24 };
        var vote = admitted.AddYears(4);
        Assert.False(Close(ready, vote, 45).Euro);
        Assert.False(Close(ready with { Parity = started.Parity * 2 }, vote, 90).Euro);
        var converted = Close(ready, vote, 90);
        Assert.True(converted.Euro);
        Assert.Equal(vote, converted.EuroSince);
    }

    [Theory]
    [InlineData("industrializing")]
    [InlineData("agrarian")]
    [InlineData("mixed")]
    public void EstablishedTradeLeavesLessRoomForFurtherIntegration(string group)
    {
        var limited = EconomicFinance.NetworkDepth(group, .5, 1.5);
        var emerging = EconomicFinance.NetworkDepth(group, .5, .25);
        Assert.True(limited > 0 && limited < emerging);
        Assert.Equal(limited, EconomicFinance.NetworkDepth(group, .5, 4));
    }

    [Theory]
    [InlineData("BHS", 850)]
    [InlineData("USA", -850)]
    public void ProfitBookingCreatesAPrivateClaimWithoutSupplyingCentralBankReserves(string id, double booking)
    {
        var country = February.Value.Countries.Single(c => c.Id == id);
        var report = country.EconomyReport!;
        var opening = country with
        {
            EconomyReport = report with { External = report.External with { ReservesUsd = 100, Credibility = 1 } },
            Budget = null,
            Banking = null
        };
        ExternalAccounts Settle(double profit) => EconomicFinance.External(opening, 1000, 0, 10, profit, 0, 0, 0,
            .02, .02, true, 1, integration: 1, bookedProfit: profit);

        var ordinary = Settle(0);
        var booked = Settle(booking);
        Assert.Equal(ordinary.CurrentUsd + booking, booked.CurrentUsd, 9);
        Assert.Equal(ordinary.PortfolioUsd - booking, booked.PortfolioUsd, 9);
        Assert.Equal(ordinary.ExchangePressure, booked.ExchangePressure);
        Assert.Equal(ordinary.InterventionUsd, booked.InterventionUsd);
        Assert.Equal(ordinary.ReservesUsd, booked.ReservesUsd);
        Assert.Equal(0, booked.CurrentUsd + booked.PortfolioUsd + booked.InterventionUsd, 9);
    }

    [Fact]
    public void SurplusReservesChangePortfoliosWithoutMovingTheExchangeRate()
    {
        var country = February.Value.Countries.Single(c => c.Id == "UGA");
        var report = country.EconomyReport!;
        var progress = country.Progress!;
        var review = progress.Review!;
        ExternalAccounts Settle(int months, bool common = false, double integration = 1) => EconomicFinance.External(country with
        {
            Budget = null,
            Banking = null,
            Progress = progress with
            {
                Course = null,
                Review = review with { Annual = review.Period with { Months = months, Imports = 1200 } }
            },
            EconomyReport = report with
            {
                External = report.External with { ImportsUsd = 100, ReservesUsd = 1400, Credibility = 1 }
            }
        }, 1000, 100, 100, 0, 0, 0, 0, .02, .02, true, 1, commonCurrency: common, integration: integration);

        var ordinary = Settle(12, integration: 0);
        var invested = Settle(12);
        Assert.Equal(1400, ordinary.ReservesUsd, 9);
        Assert.Equal(1400, Settle(11).ReservesUsd, 9);
        Assert.Equal(1400, Settle(12, true).ReservesUsd, 9);
        Assert.InRange(invested.ReservesUsd, 700, 1399);
        Assert.Equal(1400, invested.ReservesUsd + invested.InterventionUsd, 9);
        Assert.Equal(0, invested.CurrentUsd + invested.PortfolioUsd + invested.InterventionUsd, 9);
        Assert.Equal(ordinary.ExchangePressure, invested.ExchangePressure, 10);
    }
}
