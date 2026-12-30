using System.Collections.Immutable;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void ProgrammeMonthsBeginWithTheFirstCloseInOfficeAndAreCountedOnce()
    {
        const string id = "CZE";
        var engine = new WorldEngine(Scenario);
        var seated = SeatExecutive(engine, February.Value, id);
        var home = Scenario.Countries.Single(c => c.Id == id).Regions;
        var ids = home.Select(r => r.Id).ToHashSet(StringComparer.Ordinal);
        var supplier = Scenario.Countries.Single(c => c.Id == "DEU").Regions[0].Id;
        var world = seated with
        {
            Regions = seated.Regions.Select(r => ids.Contains(r.Id) ? r with { EnergyCoverage = .6 } : r).ToImmutableArray(),
            FoodMarket = new(2, [new(supplier, home[0].Id, 5, 3), new(home[0].Id, home[1].Id, 7, 7)])
        };

        static void Check(WorldState result, int closes)
        {
            var goals = result.PlayerStates!.Find("CZE")!.Office!.Goals;
            var food = goals.Single(g => g.Metric == "food");
            Assert.Equal(3d * closes, food.Delivered);
            Assert.Equal(6d * closes, food.Paid);
            Assert.Equal(Math.Min(1, closes), food.Routes);
            Assert.Equal(closes, goals.Single(g => g.Metric == "power").Interruptions);
        }

        Assert.Equal(1, world.Date.Day);
        var firstReview = engine.ReviewPlayerStates(world with { Date = world.Date.AddDays(1) });
        Check(firstReview, 0);
        var close = engine.ReviewPlayerStates(firstReview with { Date = world.Date.AddMonths(1) });
        Check(close, 1);
        Check(engine.ReviewPlayerStates(close), 1);
        Check(engine.ReviewPlayerStates(close with { Date = close.Date.AddDays(1) }), 1);
        Check(engine.ReviewPlayerStates(firstReview with { Date = close.Date.AddDays(1) }), 1);
        Check(engine.ReviewPlayerStates(close with { Date = close.Date.AddMonths(1) }), 2);
    }

    [Theory]
    [InlineData("CZE")]
    [InlineData("AUT")]
    public void ReplacingAnOccupiedMinistryRequiresConsentAndEndsItsUnsignedBusiness(string id)
    {
        var engine = new WorldEngine(Scenario);
        var world = SeatExecutive(engine, February.Value, id);
        var country = world.Countries.Single(c => c.Id == id);
        var model = GovernmentMarket.Model(world, country, Scenario.Countries.Single(c => c.Id == id))!;
        var appointment = new SeatOrder(Guid.NewGuid(), Guid.NewGuid(), id, "Finance", country.GovernmentTerm, model.Id,
            GovernmentMarket.Party(country, "Finance"), 0, 1);
        var minister = Guid.NewGuid();
        world = engine.Appoint(world, new(appointment, minister, world.Date));
        var state = world.PlayerStates!.Find(id)!;
        var pm = state.Seats!.Value.Single(s => s.Role == "executive");
        var bill = new PlayerOrder(Guid.NewGuid(), appointment.Branch, id, state.Office!.Leader.Mandate, "tax", Value: 19, Seat: minister);
        world = engine.Govern(world, bill).World;
        Assert.Contains(world.PlayerStates!.Find(id)!.Office!.Agenda, a => a.Stage == "clearance" && a.Seat == minister);
        var party = country.Politics!.Parties.First(p => p.Admitted);
        var replace = new PlayerOrder(Guid.NewGuid(), appointment.Branch, id, bill.Mandate, "minister", "Finance", party.Id, Seat: pm.Id);
        Assert.Throws<InvalidOperationException>(() => engine.Govern(world, replace));
        world = engine.Govern(world, replace with { Confirm = true }).World;
        for (var i = 0; i < 10 && world.PlayerStates!.Find(id)!.Seats!.Value.Length > 1; i++)
            world = engine.Advance(world, true);
        var changed = world.PlayerStates!.Find(id)!;
        Assert.Equal(pm, Assert.Single(changed.Seats!.Value));
        Assert.DoesNotContain(changed.Office!.Agenda, a => a.Seat == minister);
        Assert.Contains(changed.Office.Minutes, m => m.Action == "tax" && m.Result == "cancelled" && m.Reason == "mandate");
        Assert.Throws<InvalidOperationException>(() => engine.Govern(world, bill with { Id = Guid.NewGuid() }));
    }

    [Theory]
    [InlineData("FJI")]
    [InlineData("AUT")]
    public void APartyShiftPreservesTheUnaffiliatedElectorateAndTheSignalAtTheNextSurvey(string id)
    {
        var engine = new WorldEngine(Scenario);
        var opening = February.Value;
        while (opening.Date.AddDays(1).Day > 1) opening = engine.Advance(opening, true);
        PoliticalLife Politics(WorldState world) => world.Countries.Single(c => c.Id == id).Politics!;
        var before = Politics(opening);
        var party = before.Parties.First();
        var basis = before.Parties.Sum(p => p.Base);
        var control = Politics(engine.Advance(opening, true)).Parties.Single(p => p.Id == party.Id);
        foreach (var direction in new[] { -1, 1 })
        {
            var order = new InterventionOrder(Guid.NewGuid(), Guid.NewGuid(), id, "party", 100, direction, 1, Party: party.Id);
            var paid = engine.Intervene(opening, order, new(true, 1, [])).World;
            var life = Politics(paid);
            Assert.Equal(100, life.Parties.Sum(p => p.Support), 7);
            Assert.Equal(basis, life.Parties.Sum(p => p.Base), 7);
            Assert.Equal(party.Base + direction * .05, life.Parties.Single(p => p.Id == party.Id).Base, 7);
            Assert.All(life.Regions, r => Assert.Equal(100, r.Support.Sum(), 7));
            var settled = Politics(engine.Advance(paid, true)).Parties.Single(p => p.Id == party.Id);
            Assert.True(direction * (settled.Support - control.Support) > 0);
        }
    }

    [Fact]
    public void ApprovedJobProgrammeRequiresPaidCoursesVacanciesAndASeparateHiringCycle()
    {
        const string id = "CZE";
        var engine = new WorldEngine(Scenario);
        var world = SeatExecutive(engine, February.Value, id);
        while (world.Date.Day < 20) world = engine.Advance(world, true);
        static CountryState Country(WorldState w) => w.Countries.Single(c => c.Id == id);
        static LabourMarket Jobs(WorldState w) => Country(w).EconomyReport!.Labour;
        var state = world.PlayerStates!.Find(id)!;
        var seat = state.Seats!.Value.Single(s => s.Role == "executive");
        var plan = new PlayerOrder(Guid.NewGuid(), Guid.NewGuid(), id, state.Office!.Leader.Mandate, "plan",
            "jobs", "Administration", 99, Confirm: true, Seat: seat.Id, Plan: new(12, 12));
        var training = engine.Govern(world, plan).World;
        var general = Decide(engine, world, id, "budget", "Administration", 12, "Economy");
        void Close()
        {
            var current = general.Date.Month;
            while (current == general.Date.Month)
            {
                general = engine.Advance(general, true);
                training = engine.Advance(training, true);
            }
        }
        Close();
        var goal = Assert.Single(training.PlayerStates!.Find(id)!.Office!.Goals, g => g.Metric == "jobs");
        var country = Country(training);
        var book = country.PublicAccounts!;
        var month = book.Months[^1];
        Assert.Equal(Country(general).PublicAccounts!.Law.Current.Spending, book.Law.Current.Spending, 6);
        Assert.Equal(0, Jobs(general).ProgrammeTraining);
        Assert.InRange(Jobs(training).ProgrammeTraining, 1, .25 * Jobs(world).Vacancies);
        Assert.Equal(Jobs(general).Unemployed, Jobs(training).Unemployed, 4);
        Assert.True(Jobs(training).Retrained > Jobs(general).Retrained);
        Assert.Equal(0, EnterpriseEconomy.ProgrammeTraining(country, goal, 100000, 5000, 0));
        Assert.Equal(0, EnterpriseEconomy.ProgrammeTraining(country, goal with { Status = "withdrawn" }, 100000, 5000, 1000));
        var pending = new double[Appropriation.Count];
        pending[(int)BudgetChapter.Economy] = month.Charges.Amount(BudgetChapter.Economy);
        var unpaid = country with
        {
            PublicAccounts = book with { Months = [month with { Overdue = [.. pending] }] }
        };
        Assert.Equal(0, EnterpriseEconomy.ProgrammeTraining(unpaid, goal, 100000, 5000, 1000));
        Close();
        Assert.True(Jobs(training).Unemployed < Jobs(general).Unemployed);
    }

    [Fact]
    public void ConsumptionTaxesChangePricesAndRealPurchasingPowerAtSettlement()
    {
        var engine = new WorldEngine(Scenario);
        var start = SeatExecutive(engine, February.Value, "CZE");
        while (start.Date.Day < 20) start = engine.Advance(start, true);
        var regions = Scenario.Countries.Single(c => c.Id == "CZE").Regions.Select(r => r.Id).ToHashSet();
        (double Price, double Power, double Approval, double Standard, PublicReceipts Receipts) Close(WorldState world)
        {
            while (world.Date.Month == 2) world = engine.Advance(world, true);
            var paid = world.Countries.Single(c => c.Id == "CZE");
            var basket = world.Regions.Where(r => regions.Contains(r.Id)).ToList();
            return (basket.Average(r => r.PriceIndex), basket.Average(r => r.PurchasingPower),
                paid.GovernmentSupport, paid.Society!.LivingStandard, paid.PublicAccounts!.Months[^1].Charges.Revenue);
        }
        var comparison = Close(start);
        var high = Close(Decide(engine, start, "CZE", "levy", "standard", 40));
        var low = Close(Decide(engine, start, "CZE", "levy", "excise", 0));
        Assert.True(high.Receipts.Standard > comparison.Receipts.Standard);
        Assert.True(high.Price > comparison.Price && high.Power < comparison.Power && high.Approval < comparison.Approval);
        Assert.True(high.Standard < comparison.Standard);
        Assert.True(low.Receipts.Excise < comparison.Receipts.Excise);
        Assert.True(low.Standard > comparison.Standard);
        Assert.True(low.Price < comparison.Price && low.Power > comparison.Power && low.Approval > comparison.Approval);
    }

    [Fact]
    public void BothSidesOfDefenceTransfersReachMilitaryAccountsWithoutDuplicatingAppropriations()
    {
        var engine = new WorldEngine(Scenario);
        var state = SeatExecutive(engine, February.Value, "AUT");
        while (state.Date.Day < 20) state = engine.Advance(state, true);
        static CountryState Government(WorldState world) => world.Countries.Single(c => c.Id == "AUT");
        static DefenseState Army(WorldState world) => world.Security!.Defense.Single(c => c.CountryId == "AUT");
        var basis = Government(state).PublicAccounts!.Law;
        var baseline = EquipmentMarket.AvailableBudget(Army(state), basis);
        var higher = Decide(engine, state, "AUT", "budget", "Education", 15, "Defence");
        var lower = Decide(engine, state, "AUT", "budget", "Defence", 15, "Education");
        while (state.Date.Month == 2)
        {
            state = engine.Advance(state, true);
            higher = engine.Advance(higher, true);
            lower = engine.Advance(lower, true);
        }
        foreach (var world in new[] { higher, lower })
        {
            var book = Government(world).PublicAccounts!;
            var law = book.Law;
            var sign = world == higher ? 1 : -1;
            var movement = law.Current.Amount(BudgetChapter.Defence) - basis.Current.Amount(BudgetChapter.Defence);
            Assert.Equal(basis.Current.Spending, law.Current.Spending, 6);
            Assert.Equal(movement, law.DefenceTransfer, 6);
            Assert.True(sign * (EquipmentMarket.AvailableBudget(Army(state), law) - baseline) > 0);
            var actual = book.Months[^1].Charges;
            var unchanged = Government(state).PublicAccounts!.Months[^1].Charges;
            Assert.True(sign * (actual.Amount(BudgetChapter.Defence) - unchanged.Amount(BudgetChapter.Defence)) > 0);
            Assert.True(sign * (actual.Amount(BudgetChapter.Education) - unchanged.Amount(BudgetChapter.Education)) < 0);
            Assert.True(sign * (Army(world).LastMonthlySpending - Army(state).LastMonthlySpending) > 0);
        }
    }
}
