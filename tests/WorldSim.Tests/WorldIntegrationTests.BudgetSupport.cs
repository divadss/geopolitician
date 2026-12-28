using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Theory]
    [InlineData("MHL")]
    [InlineData("FSM")]
    public void NegotiationsHaveABoundedBridgeAndNeedBothGovernments(string id)
    {
        var world = February.Value;
        var donor = world.Countries.Single(c => c.Id == "USA") with { GovernmentSupport = 75, Assembly = null };
        var c = world.Countries.Single(x => x.Id == id);
        var book = c.PublicAccounts!;
        var pact = book.Compact!;
        Assert.Equal(24, pact.BridgeMonths);
        Assert.Equal("USA", pact.Donor);
        Assert.False(pact.Trust);
        var due = pact.Until;
        var end = due.AddMonths(pact.BridgeMonths);
        var strong = c with { Assembly = null, PublicAccounts = book with
        {
            Months = [.. Enumerable.Repeat(book.Months[0], 12)]
        } };
        Assert.Equal(pact, BudgetCooperation.Review(pact, donor, strong, due.AddMonths(-1), 50, false));
        var review = BudgetCooperation.Review(pact, donor, strong, due, -50, false);
        var bridge = BudgetCooperation.Invoice(review, due, false, 0);
        Assert.Equal("Negotiating", bridge.Phase);
        Assert.Equal(pact.Operating * pact.BridgeFactor / 12, bridge.Operating, 8);
        var suspended = BudgetCooperation.Invoice(review, due, true, 100);
        Assert.Equal("Suspended", suspended.Phase);
        Assert.Equal(0, suspended.Bill);
        Assert.Equal(bridge.Earmarked, suspended.Earmarked);
        Assert.Equal(0, BudgetCooperation.Invoice(pact, end, false, 100).Bill);
        Assert.Equal(0, BudgetCooperation.Invoice(pact, pact.Since.AddMonths(-1), false, 100).Bill);
        var endBlocked = BudgetCooperation.Review(pact, donor, strong, end, 50, true);
        Assert.True(endBlocked.Closed);
        Assert.Equal(0, BudgetCooperation.Invoice(endBlocked, end, false, 100).Bill);
        var weak = strong with { PublicAccounts = strong.PublicAccounts! with
        {
            Law = book.Law with { Status = "Provisional", ProvisionalMonths = 1 }
        } };
        Assert.True(BudgetCooperation.Review(pact, donor, weak, end, 50, false).Closed);
        var approved = BudgetCooperation.Review(pact, donor, strong, due.AddMonths(3), 50, false);
        Assert.True(approved.Trust);
        Assert.Equal(due.AddMonths(3), approved.Since);
        Assert.True(approved.Until > end);
        Assert.Equal(0, approved.BridgeMonths);
        Assert.Equal("In force", BudgetCooperation.Invoice(approved, end, false, 0).Phase);
    }

    [Fact]
    public void AClosedEndowmentKeepsItsAssetsWithoutBlockingLaterPartnerships()
    {
        var c = February.Value.Countries.Single(x => x.Id == "PLW");
        var book = c.PublicAccounts!;
        var terms = book.Compact!;
        Assert.True(book.Endowment);
        var expired = BudgetCooperation.SettleAgreement(book, terms with { Closed = true }, 50);
        Assert.Null(expired.Compact);
        Assert.True(expired.Endowment);
        var replacement = new BudgetCompact("NPL", terms.Until, terms.Until.AddYears(2), 3, 5, 0);
        var other = BudgetCooperation.SettleAgreement(expired, replacement, 45);
        Assert.Equal("NPL", other.Compact!.Donor);
        Assert.True(other.Endowment);
        Assert.False(BudgetCooperation.SettleAgreement(other, replacement, 0).Endowment);
        Assert.False(BudgetCooperation.SettleAgreement(book, terms with { Closed = true }, 0).Endowment);
    }

    [Fact]
    public void ALocalCurrencyPledgeSurvivesAChangeOfQuote()
    {
        var terms = February.Value.Countries.Single(x => x.Id == "BTN").PublicAccounts!.Compact!;
        var rate = terms.DonorBaseRate;
        Assert.True(rate > 1);
        var before = BudgetCooperation.Invoice(terms, Scenario.Start, false, 1000, rate);
        var later = BudgetCooperation.Invoice(terms, Scenario.Start.AddMonths(1), false, 1000, rate * 2);
        Assert.Equal(800d, before.Operating * 12 * rate, 6);
        Assert.Equal(1430.249, before.Projects * 12 * rate, 6);
        Assert.Equal(before.Bill, later.Bill * 2, 8);
        var tranche = BudgetCooperation.Invoice(terms, new(2000, 7, 1), false, 1000, rate);
        Assert.Equal(5000, (before.Projects + 4 * tranche.Projects) * 12 * rate, 5);
        var dollar = terms with { DonorBaseRate = 0 };
        Assert.Equal(BudgetCooperation.Invoice(dollar, Scenario.Start, false, 0, rate),
            BudgetCooperation.Invoice(dollar, Scenario.Start, false, 0, rate * 2));
    }

    [Fact]
    public void GrantFinanceOnlyReimbursesCompletedConstruction()
    {
        var c = February.Value.Countries.Single(x => x.Id == "PLW");
        var book = c.PublicAccounts!;
        var terms = book.Compact!;
        var first = BudgetCooperation.Invoice(terms, Scenario.Start, false, 0);
        Assert.Equal(0, first.Projects);
        Assert.Equal(0, first.Materials);
        var costs = BudgetCooperation.Invoice(terms, new(2004, 10, 1), false, .2);
        Assert.Equal(6.781 / 12, costs.Operating, 8);
        Assert.Equal(.16, costs.Projects, 8);
        Assert.Equal(.104, costs.Materials, 8);
        var half = BudgetCooperation.Fund(costs, .5);
        Assert.Equal(costs.Bill / 2, half.Bill, 8);
        var final = BudgetCooperation.Invoice(terms, new(2008, 10, 1), false, 1);
        Assert.Equal(2d / 12, final.Projects, 8);
        Assert.Equal(0, final.Materials);
        var month = book.Months[^1];
        var i = (int)BudgetChapter.Construction;
        var overdue = new double[Appropriation.Count];
        overdue[i] = month.Charges.Chapters[i].Capital;
        var pending = month with { Overdue = [.. overdue], OpeningOverdue = null };
        var late = c with { PublicAccounts = book with { Months = [pending] } };
        Assert.Equal(0, BudgetCooperation.ProjectPayments(late));
        var paid = pending with { OpeningOverdue = pending.Overdue, Overdue = null };
        var cleared = c with { PublicAccounts = book with { Months = [paid] } };
        Assert.Equal(2 * overdue[i], BudgetCooperation.ProjectPayments(cleared), 8);
    }

    [Theory]
    [InlineData("CZE", "NPL")]
    [InlineData("POL", "UGA")]
    public void EligibleAidCanMoveToANewGovernmentButMovesNoExistingTreaty(string donorId, string target)
    {
        var world = February.Value;
        var donor = world.Countries.Single(c => c.Id == donorId) with { Assembly = null };
        var original = world.Countries.Single(c => c.Id == target);
        var book = original.PublicAccounts!;
        var day = world.Date.AddYears(1);
        var law = book.Law with
        {
            Start = day, Decided = day, Status = "Enacted",
            Vote = new(day, "Executive", 1, 1, 1, [], true),
            Original = book.Law.Original with { Revenue = default(PublicReceipts) with { Grants = 30, Income = 70 } }
        };
        var state = original with { Id = "NEW", PublicAccounts = book with { Law = law, Compact = null }, Assembly = null };
        var programme = new DevelopmentProgram(state.Id, world.Date, "Healthcare", 0, 0, 0, 0, 1, 12, 0);
        var proposed = BudgetCooperation.Offer(donor, state, programme, day, 1, 100, 25);
        Assert.NotNull(proposed);
        Assert.Equal(10, proposed.Operating + proposed.Projects, 7);
        Assert.Equal(donorId, proposed.Donor);
        Assert.Null(BudgetCooperation.Offer(donor, state, programme, day, 1, 100, -1));
        Assert.Null(BudgetCooperation.Offer(donor, state, programme with { Months = 11 }, day, 1, 100, 25));
        Assert.Null(BudgetCooperation.Offer(donor, state with
        {
            PublicAccounts = state.PublicAccounts! with { Compact = proposed }
        }, programme, day, 1, 100, 25));
    }
}
