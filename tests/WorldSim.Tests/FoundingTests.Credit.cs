using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class FoundingTests
{
    [Fact]
    public void BilateralClaimsCannotCreateInterestOrCollectPrincipalTwice()
    {
        var date = new DateOnly(2002, 1, 1);
        var claim = new StateCredit(120, 120);
        var partial = WorldEngine.ServiceCredit(claim, date, 20, 2, 10, true);
        Assert.Equal(90, partial.Outstanding);
        Assert.Equal(2, partial.Interest);
        Assert.True(partial.Overdue);
        Assert.Same(partial, WorldEngine.ServiceCredit(partial, date, 20, 2, 10, true));
        var paid = WorldEngine.ServiceCredit(partial, date.AddMonths(1), 100, 0, 0, true);
        Assert.Equal(0, paid.Outstanding);
        Assert.Equal(110, paid.Repaid);
        Assert.Equal(paid.Original, paid.Outstanding + paid.Repaid + paid.Relief);
        Assert.False(paid.Overdue);
        Assert.Same(paid, WorldEngine.ServiceCredit(paid, date.AddMonths(2), 90, 2, 0, true));
    }

    [Fact]
    public void TreatyNoteMaturesAtTheTwelfthCloseAndRoutesOnlyActualServiceToTheLender()
    {
        var engine = new WorldEngine(Scenario);
        var (world, player) = Found(engine, Prague);
        world = Until(engine, world, world.Date.AddMonths(1));
        var map = Scenario.At(world);
        var n = world.Countries.Length - 1;
        var borrower = world.Countries[n];
        var bank = world.Countries.First(c => c.Id == "USA");
        var amount = 100d;
        var old = BondMaturities.Reconcile(borrower.Maturities, borrower.EconomyReport!.Treasury)!;
        var funded = WorldEngine.DrawTreatyLoan(borrower, amount);
        Assert.Equal(borrower.Budget!.Cash + amount, funded.Budget!.Cash);
        Assert.Equal(borrower.Debt + amount, funded.Debt);
        Assert.Equal(old.ShortTerm[^1] + amount, funded.Maturities!.ShortTerm[^1]);
        Assert.Equal(old.Due, funded.Maturities.Due);
        Assert.Same(funded.Maturities, BondMaturities.Reconcile(funded.Maturities, funded.EconomyReport!.Treasury));
        var maturity = world.Date.AddYears(1);
        var agreement = new ForeignAgreement("loan", bank.Id, world.Date, maturity)
        {
            Credit = new(amount, amount)
        };
        var first = Treaties(world with { Countries = world.Countries.SetItem(n, funded) }, agreement);
        var closed = funded with
        {
            Debt = funded.Debt - 25,
            Budget = funded.Budget with
            {
                PrincipalRepaid = 25,
                Interest = 12,
                InterestPaid = 8,
                BilateralInterest = 3,
                DebtRelief = 0
            }
        };
        var latest = first with { Date = maturity, Countries = first.Countries.SetItem(n, closed) };
        var current = new WorldEngine(map);
        var serviced = current.ServiceTreatyLoans(first, latest);
        var report = serviced.PlayerStates!.States[0].Diplomacy!;
        var loan = Assert.Single(report.Treaties).Credit!;
        Assert.True(loan.Overdue);
        Assert.True(report.Active("loan", bank.Id, maturity));
        Assert.Equal(5 * amount / funded.Debt, loan.Interest, 9);
        Assert.InRange(loan.Repaid, 0, 25);
        Assert.Equal(loan.Interest, serviced.Countries[n].Budget!.TreatyInterest);
        Assert.Equal(closed.Budget.Cash, serviced.Countries[n].Budget!.Cash);
        var rate = first.Currencies.First(c => c.Id == player.Partition!.Currency).UnitsPerDollar;
        Assert.Equal((loan.Interest + loan.Repaid) / rate,
            serviced.Countries.First(c => c.Id == bank.Id).Budget!.Cash - bank.Budget!.Cash, 7);
        Assert.Same(serviced, current.ServiceTreatyLoans(first, serviced));
    }
}
