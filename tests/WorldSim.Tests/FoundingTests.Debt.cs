using System.Text.Json;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class FoundingTests
{
    [Fact]
    public void InheritedDebtTranchesDoNotCountDollarLoansAndOfficialCreditTwice()
    {
        var world = Presidential.Value;
        var state = world.PlayerStates!.States[0];
        var parent = world.Countries.First(c => c.Id == state.Parent);
        var successor = world.Countries[^1];
        var profile = new OpeningIssues(.6, 0, 0, .1, null)
        {
            Creditors = [new("DEU", .4, .04), new("AUT", .2, .02)]
        };
        var child = successor with
        {
            Debt = 1000,
            Maturities = successor.Maturities! with { Official = new(0, 200, 400) },
            ForeignPrincipal = new("USD", 80, 5, 10, 0)
        };
        var ledger = SuccessionFinance.Open(parent, child, profile, 0)!;
        Assert.Equal(1000, ledger.Intergovernmental, 7);
        Assert.Equal(800, ledger.Claims.Sum(c => c.Balance * c.DollarFraction), 7);
        Assert.Equal(240, Assert.Single(ledger.Claims, c => c.Creditor == "DEU").Balance);
        Assert.Equal(.8, Assert.Single(ledger.Claims, c => c.Creditor == "DEU").CouponWeight, 7);
        Assert.Equal(50, Assert.Single(ledger.Claims, c => c.Group == "fund").Balance);
        var paid = child with
        {
            Debt = 924,
            ForeignPrincipal = child.ForeignPrincipal with { ExchangeRate = 11 },
            Budget = new(0, 0, 0, 12, 0, 100, 10, InterestPaid: 12) { BilateralInterest = 2, DebtRelief = 50 }
        };
        var closed = SuccessionFinance.Close(ledger, child, paid, world.Date, 0, 0, 0, 0);
        Assert.Equal(100, closed.Claims.Sum(c => c.PrincipalPaid), 7);
        Assert.Equal(12, closed.Claims.Sum(c => c.InterestPaid), 7);
        Assert.Equal(112, closed.Claims.Sum(c => c.ViaPredecessor), 7);
        Assert.Equal(50, closed.Claims.Sum(c => c.WrittenOff), 7);
        Assert.Equal(68, closed.Claims.Sum(c => c.Revaluation), 7);
        Assert.Equal(918, closed.Intergovernmental, 7);
        Assert.Same(closed, SuccessionFinance.Close(closed, child, paid, world.Date, 0, 0, 0, 0));
        Assert.All(closed.Claims, c => Assert.Equal(c.Original + c.Revaluation,
            c.PrincipalPaid + c.WrittenOff + c.Balance, 7));
    }

    [Fact]
    public void InheritedDebtBridgeUsesOnlyUnrestrictedCashAndClearsFromRealArrears()
    {
        var initial = Presidential.Value;
        var engine = new WorldEngine(Scenario.At(initial));
        var player = initial.PlayerStates!.States[0];
        var p = initial.Countries.First(c => c.Id == player.Parent);
        var opening = initial with
        {
            Countries = initial.Countries.Replace(p, p with
            {
                Budget = p.Budget! with { Cash = 35, StabilizationFund = 30, PaymentArrears = 0 }
            }).SetItem(initial.Countries.Length - 1, initial.Countries[^1] with
            {
                Debt = 100,
                Budget = new(0, 0, 0, 0, 0, 0, 0)
            }),
            PlayerStates = new([player with { DebtHandover = new([new("official", "AUT", 100, 100, 0, 1)]) }])
        };
        var child = opening.Countries[^1];
        var day = opening with
        {
            Date = opening.Date.AddMonths(1),
            Countries = opening.Countries.SetItem(opening.Countries.Length - 1, child with
            {
                Budget = new(0, 0, 0, 9, 0, 0, 0, PaymentArrears: 7, InterestPaid: 2)
            })
        };
        var delayed = engine.ServiceInheritedDebt(opening, day);
        var book = delayed.PlayerStates!.States[0].DebtHandover!;
        Assert.Equal(5, book.Advances, 7);
        Assert.Equal(2, book.Overdue, 7);
        Assert.Equal(30, delayed.Countries.Single(c => c.Id == p.Id).Budget!.Cash, 7);
        Assert.Equal(7, book.Claims[0].InterestPaid, 7);
        Assert.Equal(100, delayed.Countries[^1].Debt);
        Assert.Same(delayed, engine.ServiceInheritedDebt(opening, delayed));
        var restored = JsonSerializer.Deserialize<FoundingLedger>(JsonSerializer.Serialize(delayed.PlayerStates));
        var closed = engine.ServiceInheritedDebt(delayed, delayed with
        {
            Date = day.Date.AddMonths(1),
            PlayerStates = restored,
            Countries = delayed.Countries.SetItem(delayed.Countries.Length - 1, child)
        });
        var paid = closed.PlayerStates!.States[0].DebtHandover!;
        Assert.Equal(0, paid.Advances);
        Assert.Equal(0, paid.Overdue);
        Assert.Equal(9, paid.Claims[0].InterestPaid, 7);
        Assert.Equal(35, closed.Countries.Single(c => c.Id == p.Id).Budget!.Cash, 7);
    }

    [Fact]
    public void InheritedDebtRefusalDoesNotCancelRedemptionOrCreateASecondLoan()
    {
        var world = Presidential.Value;
        var engine = new WorldEngine(Scenario.At(world));
        var state = world.PlayerStates!.States[0];
        var home = world.Countries[^1];
        var debt = state.DebtHandover!;
        Assert.Equal(home.Debt, debt.Intergovernmental, 6);
        Assert.All(debt.Claims, line => Assert.Null(line.Consent));
        var day = world.Date.AddMonths(2);
        var troubled = world with
        {
            Date = day,
            Events = [],
            PlayerStates = new([state with { DebtHandover = debt with { Settled = day.AddDays(-1) } }]),
            Countries = world.Countries.SetItem(world.Countries.Length - 1,
                home with { Budget = home.Budget! with { PaymentArrears = 1 } })
        };
        var assessed = engine.ReviewPlayerStates(troubled);
        var rejected = assessed.PlayerStates!.States[0].DebtHandover!;
        Assert.All(rejected.Claims, line => Assert.False(line.Consent));
        Assert.Equal(home.Debt, assessed.Countries[^1].Debt);
        var payment = home with { Debt = home.Debt - 5, Budget = new(0, 0, 0, 1, 0, 5, 0, InterestPaid: 1) };
        var agreed = new DebtHandover([.. rejected.Claims.Select(c => c with { Consent = true })]);
        var end = day.AddDays(1);
        var direct = SuccessionFinance.Close(agreed, home, payment, end, 100, 0, 0, 0);
        var routed = SuccessionFinance.Close(rejected, home, payment, end, 100, 0, 0, 0);
        Assert.Equal(0, direct.Intergovernmental);
        Assert.Equal(payment.Debt, routed.Intergovernmental, 6);
        Assert.Equal(6, routed.Claims.Sum(x => x.ViaPredecessor), 7);
        Assert.Equal(0, direct.Claims.Sum(x => x.ViaPredecessor));
        Assert.Equal(direct.Claims.Sum(x => x.PrincipalPaid), routed.Claims.Sum(x => x.PrincipalPaid), 7);
    }
}
