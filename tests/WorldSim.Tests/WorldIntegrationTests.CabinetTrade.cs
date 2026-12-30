using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void CabinetRestrictionsBindBothTradingPartnersAndCannotBeLiftedByTheOtherSide()
    {
        const string home = "CZE", other = "DEU";
        var engine = new WorldEngine(Scenario);
        var basis = SeatExecutive(engine, SeatExecutive(engine, February.Value, home), other);
        var pair = BilateralDiplomacy.Key(home, other);
        WorldState Order(WorldState state, string issuer, string action) =>
            engine.Advance(Decide(engine, state, issuer, "treaty", action, target: issuer == home ? other : home), true);
        static ForeignPosition Contact(WorldState state, string id) =>
            state.PlayerStates!.Find(id)!.Diplomacy!.Positions.Single(p => p.Country == (id == home ? other : home));
        static bool Restricted(WorldState state, string kind, string key) =>
            TransitRoutes.Bilateral(state, kind)?.Contains(key) == true;
        static double Deliveries(WorldState state) => state.Countries.Single(c => c.Id == home).EconomyReport!
            .Suppliers.Where(s => s.Supplier == other).Sum(s => s.DeliveredUsd);

        var payments = Order(basis, home, "sanctions");
        Assert.Throws<InvalidOperationException>(() => Order(payments, home, "sanctions"));
        Assert.Throws<InvalidOperationException>(() => Order(payments, other, "lift"));
        var issuer = payments.PlayerStates!.Find(home)!;
        var treaty = issuer.Diplomacy!.Treaties.Single(t => t.Kind == "sanctions" && t.Partner == other);
        Assert.Equal(payments.Date.AddDays(180), treaty.Expires);
        var expiring = issuer with
        {
            Diplomacy = issuer.Diplomacy with
            {
                Treaties = issuer.Diplomacy.Treaties.Replace(treaty, treaty with { Expires = payments.Date.AddDays(1) })
            }
        };
        var lapsed = engine.Advance(payments with
        {
            PlayerStates = payments.PlayerStates with { States = payments.PlayerStates.States.Replace(issuer, expiring) }
        }, true);
        var blocked = Order(payments, other, "embargo");
        var financeReopened = Order(blocked, home, "lift");
        var restored = Order(financeReopened, other, "lift");
        foreach (var id in new[] { home, other })
        {
            Assert.True(Contact(basis, id).Settlement);
            Assert.False(Contact(payments, id).Settlement);
            Assert.False(Contact(payments, id).Credit);
            Assert.True(Contact(payments, id).Sanctions);
            Assert.False(Contact(lapsed, id).Sanctions);
            Assert.True(Contact(lapsed, id).Settlement);
            Assert.True(Contact(blocked, id).Embargo);
            Assert.False(Contact(restored, id).Embargo);
            Assert.True(Contact(payments, id).Embassy);
            Assert.False(Contact(blocked, id).Transit);
            Assert.True(Contact(financeReopened, id).Settlement);
            Assert.False(Contact(financeReopened, id).Transit);
            Assert.True(Contact(restored, id).Settlement);
            Assert.Equal(Contact(basis, id).Transit, Contact(restored, id).Transit);
        }
        Assert.True(Restricted(payments, "sanctions", pair));
        Assert.False(Restricted(financeReopened, "sanctions", pair));
        Assert.True(Restricted(financeReopened, "embargo", pair));
        Assert.False(Restricted(restored, "embargo", pair));

        // Compare actual fulfilled supply contracts after the same settlement.
        // Advance the clock before issuing the embargo to avoid tripling a month of daily ticks.
        var end = basis.Date.AddMonths(1);
        while (basis.Date.AddDays(2) < end) basis = engine.Advance(basis, true);
        var ordinary = engine.Advance(engine.Advance(basis, true), true);
        var limited = engine.Advance(Order(basis, home, "sanctions"), true);
        var halted = engine.Advance(Order(basis, home, "embargo"), true);
        Assert.True(Deliveries(ordinary) > 0);
        Assert.True(Deliveries(limited) < Deliveries(ordinary));
        Assert.Equal(0, Deliveries(halted));

        // Automatic arms purchases and joint financing must respect the same
        // restrictions as a direct equipment order, even with friendly ties.
        static DefenseIndustryMonth Industry(WorldState w, string id) =>
            w.Security!.Defense.Single(d => d.CountryId == id).Industry!;
        foreach (var (w, reason) in new[] { (limited, "Financial sanctions"), (halted, "Trade embargo") })
        {
            foreach (var id in new[] { home, other })
            {
                var industry = Industry(w, id);
                Assert.Contains(industry.Restrictions, r => r.Buyer == home && r.Seller == other && r.Reason == reason);
                Assert.DoesNotContain(industry.Deals, d => BilateralDiplomacy.Key(d.Buyer, d.Seller) == pair);
                Assert.False(industry.Program is { } p && BilateralDiplomacy.Key(p.First, p.Second) == pair);
            }
        }
    }

    [Theory]
    [InlineData("CZE", "war", "limited")]
    [InlineData("AUT", "treaty", "embargo")]
    public void AnObsoleteTransitRequestClosesBeforeDelegation(string id, string action, string option)
    {
        var engine = new WorldEngine(Scenario);
        var world = SeatExecutive(engine, February.Value, id);
        var state = world.PlayerStates!.Find(id)!;
        var office = state.Office! with { Goals = [], AuditDue = world.Date.AddMonths(3) };
        var requested = engine.ReviewPlayerStates(world with
        {
            Date = world.Date.AddDays(1),
            PlayerStates = new([state with { Office = office }])
        });
        var request = requested.PlayerStates!.Find(id)!.Office!.Agenda.Single(m => m.Action == "corridor");
        var passed = engine.Advance(Decide(engine, requested, id, action, option, target: request.Target), true);
        var cabinet = passed.PlayerStates!.Find(id)!;
        Assert.False(cabinet.Diplomacy!.Positions.Single(p => p.Country == request.Target).Transit);
        Assert.DoesNotContain(cabinet.Office!.Agenda, a => a.Action == "corridor");
        Assert.Contains(cabinet.Office.Minutes, m => m.Action == "corridor" && m.Target == request.Target &&
            m.Result == "cancelled" && m.Reason == (action == "war" ? "war" : "changed"));
        var later = engine.ReviewPlayerStates(passed with { Date = request.Review });
        Assert.DoesNotContain(later.PlayerStates!.Find(id)!.Office!.Agenda,
            m => m.Action == "treaty" && m.Option == "transit" && m.Target == request.Target);
    }

    [Fact]
    public void AnAgreementMustBeInForceToAffectTrade()
    {
        var date = new DateOnly(2000, 3, 1);
        var agreement = new ForeignAgreement("embargo", "AUT", date, date.AddDays(2));
        Assert.False(agreement.InForce(date.AddDays(-1)));
        Assert.True(agreement.InForce(date));
        Assert.False((agreement with { Suspended = true }).InForce(date));
        Assert.False((agreement with { Ended = date }).InForce(date));
        Assert.False(agreement.InForce(date.AddDays(2)));
    }
}
