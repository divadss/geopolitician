using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class FoundingTests
{
    private static LabourBranch Strikers(DateOnly on, string sector = "transport") =>
        new(sector, 12000, .45, 11, 84, 2, 4, 100, .15, Opened: on.AddDays(-55));

    private static CabinetCommand BargainingLimit(int value = 5) =>
        new("bargaining", "6", "leave", Threshold: 3, Priority: 2, Days: 365, Amount: value,
            Terms: new(Minimum: 2, Penalty: 4));

    [Fact]
    public void SocialCompactWagesArePhasedAndWorkersAndEmployersMustBothAgree()
    {
        var world = Presidential.Value;
        var c = world.Countries[^1];
        var on = world.Date;
        var workers = Strikers(on);
        var civil = Strikers(on, "public");
        Assert.False(IndustrialRelations.Agreement(c, workers, "raise", 1, 2, 10));
        Assert.False(IndustrialRelations.Agreement(c with { EconomyReport = null }, workers, "raise", 10, 1, 100));
        Assert.True(IndustrialRelations.Agreement(c, workers, "raise", 4, 2, 0));
        Assert.False(IndustrialRelations.Agreement(c, civil, "raise", 4, 2, 3));
        Assert.True(IndustrialRelations.Agreement(c, civil, "raise", 4, 2, 4));
        Assert.False(IndustrialRelations.Agreement(c, workers, "levy", 4, 2, 50));
        var deal = IndustrialRelations.Sign(workers, "raise", 6, 3, on, 1);
        Assert.Equal(0, deal.Contract!.MonthlyCeiling);
        Assert.Equal(.02, IndustrialRelations.Wage(deal, on), 7);
        Assert.Equal(.04, IndustrialRelations.Wage(deal, on.AddYears(1)), 7);
        Assert.Equal(.06, IndustrialRelations.Wage(deal, on.AddYears(2)), 7);
        Assert.Equal(0, IndustrialRelations.Wage(deal, on.AddYears(3)));
        Assert.Equal(5d / 240, IndustrialRelations.LostTime(IndustrialRelations.Sign(civil, "leave", 5, 1, on, 1), on));
        Assert.Equal(.03, IndustrialRelations.LostTime(IndustrialRelations.Sign(workers, "hours", 3, 1, on, 1), on));
    }

    [Fact]
    public void SocialCompactFreightAndGeneralStrikeDependOnTheActualParticipants()
    {
        var on = Presidential.Value.Date;
        foreach (var c in Presidential.Value.Countries.TakeLast(2))
        {
            var industry = Strikers(on, "industry");
            var workers = Strikers(on);
            var active = c with { PublicAffairs = new() { Reviewed = on, Unions = [industry] } };
            Assert.False(IndustrialRelations.General(active));
            Assert.Equal(0, IndustrialRelations.FreightLoss(active));
            var strike = c with { PublicAffairs = active.PublicAffairs with { Unions = [industry, workers] } };
            Assert.True(IndustrialRelations.General(strike));
            Assert.Equal(.15, IndustrialRelations.FreightLoss(strike));
            var signed = IndustrialRelations.Sign(workers, "raise", 3, 1, on, 2);
            var done = c with { PublicAffairs = active.PublicAffairs with { Unions = [industry, signed] } };
            Assert.False(IndustrialRelations.General(done));
            Assert.Equal(0, IndustrialRelations.FreightLoss(done));
        }
    }

    [Fact]
    public void SocialCompactCabinetRechecksTheMandateBeforeSigning()
    {
        var engine = new WorldEngine(Scenario);
        var world = Direct(engine, ParliamentOfHundred(engine), new("preset", "peace"));
        world = Direct(engine, world, new("ministry", Area: "interior", Mode: "rules"));
        world = Direct(engine, world, StrategyInstruction("strike"));
        var chief = Office(world);
        var c = world.Countries[^1];
        var issue = new CabinetDilemma(Guid.NewGuid(), "strike", "transport", world.Date.AddDays(-40),
            world.Date.AddDays(138), Urgency: 90, Level: 4);
        world = ChangeOffice(world with
        {
            Countries = world.Countries.Replace(c, c with
            { PublicAffairs = new() { Unions = [Strikers(world.Date)] } })
        }, chief with
        { Continuity = chief.Continuity! with { Dilemmas = [issue] } });
        Assert.Null(Office(Calendar(engine, world)).Continuity!.Dilemmas[0].Choice);
        Assert.Throws<InvalidOperationException>(() => Direct(engine, world, BargainingLimit(11)));
        var pending = Calendar(engine, Direct(engine, world, BargainingLimit()));
        var response = Office(pending).Continuity!.Dilemmas[0];
        Assert.Equal("concede", response.Choice);
        Assert.True(response.Delegated);
        Assert.Equal(2, response.Years);
        var revoked = Direct(engine, pending, new("bargaining", Mode: "off"));
        Assert.Null(Calendar(engine, revoked, 3).Countries[^1].PublicAffairs!.Unions[0].Contract);
        var settled = Calendar(engine, pending, 3);
        Assert.NotNull(settled.Countries[^1].PublicAffairs!.Unions[0].Contract);
        Assert.Equal(1, Assert.Single(Office(settled).Continuity!.Experience).Successes);
        Assert.True(Assert.Single(settled.Countries[^1].PublicAffairs!.Memory).Balance > 0);
    }

    [Fact]
    public void SocialCompactPrivateConcessionsRequireALiveBillAndCannotStack()
    {
        var engine = new WorldEngine(Scenario);
        var world = ParliamentOfHundred(engine);
        var office = Office(world);
        var id = Guid.NewGuid();
        var request = new CabinetCommand("backchannel", Partner: "Middle", Item: id, Area: "Healthcare");
        Assert.Throws<InvalidOperationException>(() => Direct(engine, world, request));
        world = ChangeOffice(world, office with
        {
            Agenda = [new(id, office.Leader.Mandate, "budget", "Economy", null, 2, false,
                world.Date, world.Date.AddDays(30), "filed", "chamber", "finance", 0)]
        });
        var signed = Direct(engine, world, request);
        Assert.Empty(signed.Events);
        Assert.Equal(office.Leader.Capital - 8, Office(signed).Leader.Capital);
        Assert.Null(Assert.Single(Office(signed).Continuity!.SideAgreements).Exposed);
        Assert.Throws<InvalidOperationException>(() => Direct(engine, signed, request));
        Assert.Throws<InvalidOperationException>(() => Direct(engine, signed, request with { Kind = "civic", Key = "concession" }));
    }

    [Theory]
    [InlineData(1, 2, "PS-B")]
    [InlineData(3, 3, "PS-A")]
    [InlineData(5, 5, "PS-A")]
    public void SocialCompactInvestmentCanBeCounteredButNeverSignedAutomatically(int offered, int expected, string proposer)
    {
        var engine = new WorldEngine(Scenario);
        var world = NeighbouringStates.Value;
        var c = world.Countries.First(x => x.Id == "PS-B");
        world = world with { Countries = world.Countries.Replace(c, c with { Budget = c.Budget! with { Cash = 1000000 } }) };
        world = Negotiate(engine, world, "PS-B", new("ministry", Area: "foreign", Mode: "auto"));
        world = Negotiate(engine, world, "PS-B", BargainingLimit());
        world = Negotiate(engine, world, "PS-A", new("accord", "investment", Partner: "PS-B", Amount: offered, Days: 6));
        var next = Calendar(engine, world);
        var a = Contract(next);
        Assert.Equal(a, Contract(next, "PS-B"));
        Assert.Equal("pending", a.Status);
        Assert.Equal(proposer, a.Proposer);
        Assert.Equal(expected, a.Scale);
        Assert.True(a.Due.DayNumber - a.Offered.DayNumber >= 138);
        Assert.Equal(a, Contract(Calendar(engine, next)));
        Assert.Equal(offered <= 4, next.PlayerStates!.Find("PS-B")!.Office!.Continuity!.Log.Any(e => e.Reason == "screen"));
    }

    [Fact]
    public void SocialCompactJointResearchNeedsConsentAndPaidContributions()
    {
        var engine = new WorldEngine(Scenario);
        var world = NeighbouringStates.Value;
        var payer = world.Countries.First(c => c.Id == "PS-A");
        world = world with { Countries = world.Countries.Replace(payer, payer with { Budget = payer.Budget! with { Cash = 1000000 } }) };
        world = Negotiate(engine, world, payer.Id, new("conference", "research", Partner: "PS-B", Message: "PS-B", Amount: 1, Days: 1));
        var motion = Assert.Single(world.PlayerStates!.Find(payer.Id)!.Conferences);
        Assert.True(motion.Due.DayNumber - world.Date.DayNumber >= 138);
        Assert.Equal(0, motion.Paid);
        var vote = Negotiate(engine, world, "PS-B", new("ballot", Mode: "yes", Item: motion.Id));
        var paid = Calendar(engine, vote, 7);
        Assert.True(Assert.Single(paid.PlayerStates!.Find(payer.Id)!.Conferences).Paid > 0);
        foreach (var c in paid.Countries.Where(c => motion.Members.Contains(c.Id)))
            Assert.True(c.PublicAffairs?.Research > 0);
    }

    [Fact]
    public void SocialCompactMonthlyClosePaysForScienceButNeverBuildsInALostDistrict()
    {
        var engine = new WorldEngine(Scenario);
        var world = February.Value;
        var due = world.Date.AddDays(1 - world.Date.Day).AddMonths(1);
        var eligible = world.Countries.Where(c => c.PublicAffairs is { Unions.Length: > 0 } && c.Budget != null)
            .OrderByDescending(c => c.Budget!.Revenue).Take(3);
        var applicants = eligible.Select(c => Scenario.Countries.Single(d => d.Id == c.Id)).ToArray();
        Assert.Equal(3, applicants.Length);
        for (int i = 0; i < applicants.Length; i++)
        {
            var c = world.Countries.Single(x => x.Id == applicants[i].Id);
            var project = new NationalInitiative("scienceCentre", applicants[i == 2 ? 0 : i].Regions[0].Id,
                world.Date, due, 24, .0001, "building", Completed: 23, Paid: .0023, Quality: 20);
            var state = c with
            {
                // The first budget close normally uses any surplus to retire debt. Isolate jurisdiction
                // from liquidity by endowing all three treasuries before the regular monthly settlement.
                Budget = c.Budget! with { Cash = c.Budget.StabilizationFund + c.Debt + 6 * c.Budget.Revenue },
                PublicAffairs = c.PublicAffairs! with { Initiative = project, Research = 0, Archive = [] }
            };
            world = world with { Countries = world.Countries.Replace(c, state) };
        }
        while (world.Date < due) world = engine.Advance(world, true);
        foreach (var bidder in applicants.Take(2))
        {
            var country = world.Countries.Single(c => c.Id == bidder.Id);
            var affairs = country.PublicAffairs!;
            var book = Assert.IsType<PublicAccounts>(country.PublicAccounts);
            var month = book.Months[^1];
            Assert.Null(book.BeforeTransfer);
            Assert.Equal(country.Budget!.Cash, month.Cash);
            Assert.Equal(country.Budget.PublicInvestment, month.Charges.Amount(BudgetChapter.Construction));
            Assert.True(month.MatchesBalance(country.Budget.Balance));
            Assert.Equal(month.Cash, book.ToDate!.Cash, 8);
            var capital = world.Regions.Single(r => r.Id == bidder.Regions[0].Id).Accounts!;
            Assert.Equal(.0001, capital.DirectInvestment, 8);
            Assert.True(capital.DirectCapital > 0);
            var finished = Assert.Single(affairs.Archive);
            Assert.Equal("completed", finished.Status);
            Assert.Equal(.0024, finished.Paid, 7);
            Assert.True(affairs.Research > 0);
            Assert.NotEmpty(affairs.Unions);
        }
        var invalid = world.Countries.Single(c => c.Id == applicants[2].Id).PublicAffairs!;
        var cancelled = Assert.Single(invalid.Archive);
        Assert.Equal("cancelled", cancelled.Status);
        Assert.Equal(.0023, cancelled.Paid);
        Assert.Equal(0, invalid.Research);
    }

    [Theory]
    [InlineData("games")]
    [InlineData("championship")]
    [InlineData("expo")]
    [InlineData("summit")]
    [InlineData("scienceCentre")]
    [InlineData("techPark")]
    public void SocialCompactVenuesAreLocalAndOnlyOneProposalIsOpen(string kind)
    {
        var engine = new WorldEngine(Scenario);
        var world = Presidential.Value;
        var cmd = new CabinetCommand("initiative", kind, Partner: "CZ-10", Amount: 2);
        Assert.Throws<InvalidOperationException>(() => Direct(engine, world, cmd with { Partner = "unknown" }));
        var applied = Direct(engine, world, cmd);
        var task = applied.Countries[^1].PublicAffairs!.Initiative!;
        Assert.Equal(kind, task.Kind);
        Assert.True(task.Instalment > 0);
        if (task.Status == "bid") Assert.True(task.Due.DayNumber - world.Date.DayNumber >= 138);
        Assert.Throws<InvalidOperationException>(() => Direct(engine, applied, cmd));
    }
}
