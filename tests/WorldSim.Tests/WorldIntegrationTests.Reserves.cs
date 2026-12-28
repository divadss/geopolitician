using System.Collections.Immutable;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Theory]
    [InlineData("CZE")]
    [InlineData("POL")]
    public void ResourceSavingRequiresAFullYearOfExtractionAndAuthorityToSpend(string id)
    {
        var c = February.Value.Countries.Single(c => c.Id == id);
        var book = c.PublicAccounts!;
        var month = book.Months[^1];
        var receipts = default(PublicReceipts) with { Income = 60, Dividends = 30, Extraction = 10 };
        var spending = month.Charges.Scale(90 / month.Charges.Spending) with { Revenue = receipts };
        var year = month with { Months = 12, Charges = spending, ResourceDividends = 10, Overdue = null };
        var date = book.Law.Start.AddYears(1);
        Assert.Null(ResourceFinance.Review(c, null, month, date, false));
        // Dividends of a non-extracting firm cannot make a state dependent on commodities.
        Assert.Null(ResourceFinance.Review(c, null, year with { ResourceDividends = 0 }, date, false));
        Assert.Null(ResourceFinance.Review(c, null, year with { Overdue = [1] }, date, false));
        Assert.Null(ResourceFinance.Review(c, null, year, date, true));
        Assert.Null(ResourceFinance.Review(c, null, year with
        {
            Charges = spending with { Revenue = receipts with { Income = 40, Grants = 20 } }
        }, date, false));

        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var weak = c with { Assembly = c.Assembly! with { Caretaker = true }, Politics = null };
        var rejected = BudgetProcess.Advance(weak, book with { ToDate = year }, date, false, null, events);
        Assert.Null(rejected.PublicAccounts!.Law.Reserve);
        var adopted = BudgetProcess.Advance(rejected with { Assembly = null }, rejected.PublicAccounts,
            date.AddMonths(1), false, null, events);
        var law = adopted.PublicAccounts!.Law;
        var reserve = Assert.IsType<ReservePolicy>(law.Reserve);
        Assert.Equal(date.Year, reserve.Established);
        Assert.Single(events, e => e.Type == "reserve_created");
        Assert.True(ResourceFinance.Saving(law, date.AddMonths(1), 20, 100) > 0);
        Assert.Equal(0, ResourceFinance.Saving(law with { Status = "Provisional" }, date.AddMonths(1), 20, 100));
        Assert.Equal(0, ResourceFinance.Saving(law with { EmergencyUntil = date.AddMonths(3) }, date.AddMonths(1), 20, 100));
        var inactive = ResourceFinance.Review(c, reserve, year with
        {
            Charges = spending with { Revenue = receipts with { Extraction = 0, Income = 70 } },
            ResourceDividends = 0
        }, date.AddYears(1), false);
        Assert.True(inactive!.Paused);
        Assert.Equal(0, ResourceFinance.Saving(law with { Reserve = inactive }, date.AddYears(1), 20, 100));
        Assert.Equal(reserve, ResourceFinance.Review(c, inactive, year, date.AddYears(2), false));
    }

    [Fact]
    public void AnOpeningPortfolioBelongsToTheTreasuryOnlyOnce()
    {
        var engine = new WorldEngine(Scenario);
        var start = engine.Create();
        foreach (var id in new[] { "NOR", "BWA", "KIR", "VEN", "PLW" })
        {
            var c = start.Countries.Single(x => x.Id == id);
            var expected = Scenario.Countries.Single(d => d.Id == id).Fiscal!.Treasury!.PortfolioUsd;
            Assert.True(expected > 0);
            Assert.Equal(expected, c.PublicAccounts!.OpeningPortfolioUsd);
            if (id == "BWA")
                Assert.Equal(EconomicHistory.Commerce(id)!.Reserves!.Value, c.InheritedReservesUsd!.Value + expected, 7);
            var closed = February.Value.Countries.Single(x => x.Id == id);
            Assert.Equal(0, closed.PublicAccounts!.OpeningPortfolioUsd);
            var period = closed.PublicAccounts.Months[^1];
            var fund = Assert.IsType<FundStatement>(period.Fund);
            Assert.Equal(expected, fund.OpeningUsd);
            Assert.Equal(fund.OpeningUsd + fund.ReturnUsd + fund.InvestmentUsd, fund.ClosingUsd, 7);
            Assert.Equal(fund.ClosingUsd, closed.Budget!.ForeignFundUsd);
            Assert.Equal(fund.Purchases - fund.Sales, closed.Budget.ForeignFundPurchase, 7);
            Assert.Equal(closed.Budget.StabilizationFund, fund.Cash);
            Assert.InRange(fund.Cash, 0, closed.Budget.Cash);
            Assert.InRange(period.ResourceDividends, 0, period.Charges.Revenue.Dividends);
        }
    }

    [Fact]
    public void WithdrawalsReduceArrearsBeforeBorrowingAndCannotExceedTheFundMandate()
    {
        var credit = new SovereignCredit(.05, .06, 3, 5);
        var prior = new BudgetAccounts(0, 0, 0, 0, 0, 0, 0, PaymentArrears: 5) { ForeignFundUsd = 100 };
        var blocked = ResourceFinance.Liquidate(100, 0, 15, 2, 0);
        Assert.Equal(0, blocked.Sale);
        var limited = ResourceFinance.Liquidate(100, .02, 15, 2, 0);
        Assert.Equal(4, limited.Sale);
        var remaining = Economy.SettleBudget(90, 100, 0, 0, 0, limited.Sale, 0, credit, 0);
        var closed = ResourceFinance.Invest(remaining, prior, limited, 0, .6, 2);
        Assert.Equal(8, closed.PaymentArrears);
        Assert.Equal(3, closed.NewBorrowing);
        Assert.Equal(98, closed.ForeignFundUsd);
        Assert.Equal(-10, closed.Balance);
        var full = ResourceFinance.Liquidate(100, .25, 15, 2, 0);
        Assert.Equal(15, full.Sale);
        var paid = Economy.SettleBudget(90, 100, 0, 0, 0, full.Sale, 0, credit, 0);
        Assert.Equal(0, paid.NewBorrowing);
        Assert.Equal(0, paid.PaymentArrears);
        Assert.Equal(0, paid.Cash);
    }

    [Fact]
    public void FundHistoryKeepsPortfolioFlowsAtTransactionRatesAndTransfersOutsideReturns()
    {
        var a = February.Value.Countries.Single(c => c.Id == "CZE").PublicAccounts!.Months[0] with
        {
            Fund = new(0, 100, 200, 230, 60, 0, 20, 10)
        };
        var b = a with { Fund = new(80, 60, 175, 166, 0, 20, -10, 1) };
        var annual = a.Append(b).Fund!;
        Assert.Equal(20, annual.CashTransferred);
        Assert.Equal(55, annual.TransferredUsd);
        Assert.Equal(10, annual.InvestmentUsd);
        Assert.Equal(11, annual.ReturnUsd);
        Assert.Equal(annual.OpeningUsd + annual.ReturnUsd + annual.InvestmentUsd - annual.TransferredUsd,
            annual.ClosingUsd);
        Assert.Equal(60, annual.Cash);
    }
}
