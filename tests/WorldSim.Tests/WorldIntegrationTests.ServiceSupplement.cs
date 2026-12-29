using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Theory]
    [InlineData("UGA")]
    [InlineData("POL")]
    public void ServiceSupplementCoversVotedShortfallsWithoutSpendingTheSameMoneyTwice(string id)
    {
        var c = RegimeCountry(id);
        var report = c.EconomyReport!;
        var book = c.PublicAccounts!;
        var plan = new FiscalPolicy(0, .8, 1, new(.05, .06, 65, 0), ExtraTransfers: .04);
        var last = new BudgetAccounts(250, 160, 90, 0, 0, 0, 0) { SupplementaryShare = .05 };
        var unit = Economy.PublicServiceBudget(1000, report.History[^1].Prices);
        var law = book.Law with
        {
            Status = "Enacted",
            ProvisionalMonths = 0,
            ReferenceOutput = 12000,
            ServiceShare = (plan.CivilFunding * unit + 20) / 1000
        };
        FiscalPolicy Review(FiscalMandate statute, bool caretaker = false, double unpaid = 0) =>
            FiscalPolicy.Services(plan, c with
            {
                Assembly = c.Assembly! with { Caretaker = caretaker },
                Budget = last with { PaymentArrears = unpaid },
                PublicAccounts = book with { Law = statute },
                EconomyReport = report with { Treasury = report.Treasury with { DebtRatio = .2 }, Funding = null }
            }, 1000, 1000, 10);

        var full = law with { ServiceShare = 0 };
        var backfilled = Review(law);
        var ordinary = Review(full);
        Assert.True(backfilled.CivilFunding > ordinary.CivilFunding);
        Assert.True(backfilled.ExtraTransfers < ordinary.ExtraTransfers);
        Assert.Equal(ordinary.SupplementaryShare, backfilled.SupplementaryShare);
        Assert.Equal(ordinary, Review(law with { Status = "Provisional", ProvisionalMonths = 1 }));
        Assert.Equal(ordinary, Review(law, caretaker: true));
        Assert.Equal(Review(full, unpaid: 10), Review(law, unpaid: 10));
        foreach (var closing in new[] { ordinary, backfilled, Review(law with { ServiceShare = .85 }) })
        {
            Assert.InRange(closing.CivilFunding, plan.CivilFunding, 1.30 * plan.CivilFunding);
            Assert.True(closing.ExtraTransfers >= plan.ExtraTransfers);
            Assert.Equal(1000 * closing.SupplementaryShare, (closing.CivilFunding - plan.CivilFunding) * unit +
                (closing.ExtraTransfers - plan.ExtraTransfers) * 1000, 8);
        }
    }
}
