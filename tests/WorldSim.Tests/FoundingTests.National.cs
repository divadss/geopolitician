using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class FoundingTests
{
    private static SeatOrder Transition(Registry reg, string country)
    {
        var offer = GovernmentMarket.Offers(Scenario, reg.Runner.Current.World, reg.Runner.StateTariff, country).Single();
        var route = offer.Transitions.Single(r => r.Id == "coup");
        var target = route.Forms.Single(f => f.Id == "personal");
        return Choose(reg, "executive", country) with
        {
            NewForm = target.Id,
            Transition = route.Id,
            Credits = offer.Credits + route.Premium + target.Premium
        };
    }

    [Theory]
    [InlineData("AUT")]
    [InlineData("CZE")]
    public void NationalChangePreservesCountryAndChargesOnceThenAllowsDirectOrders(string id)
    {
        using var reg = new Registry();
        reg.Runner.Execute(new(Guid.NewGuid(), "pause", null));
        reg.Runner.Execute(new(Guid.NewGuid(), "month", null));
        reg.Runner.Execute(new(Guid.NewGuid(), "play", null));
        var account = reg.Account("government", 1);
        var other = reg.Account("minister", 1);
        var order = Transition(reg, id);
        reg.Accounts.SetCredits(account, other, 100, order.Credits + 50, DateTimeOffset.UtcNow);
        var before = reg.Runner.Current.World;
        CountryState Country() => reg.Runner.Current.World.Countries.Single(c => c.Id == id);
        PlayerState Player() => reg.Runner.Current.World.PlayerStates!.Find(id)!;
        var prior = Country();
        Assert.Throws<InvalidOperationException>(() => reg.Runner.Appoint(account, order with { Credits = order.Credits - 25 }));
        Assert.Throws<InvalidOperationException>(() => reg.Runner.Appoint(account, order with { Transition = null }));
        Assert.Throws<InvalidOperationException>(() => reg.Runner.Appoint(account, order with { Role = "Finance" }));
        Assert.Null(reg.Store.Career(account));
        var seat = reg.Runner.Appoint(account, order);
        Assert.Equal(before.Countries.Length, reg.Runner.Current.World.Countries.Length);
        Assert.Equal(prior.Budget, Country().Budget);
        Assert.Equal(prior.Debt, Country().Debt);
        Assert.Equal(before.Security!.Disputes, reg.Runner.Current.World.Security!.Disputes);
        Assert.Equal("personal", Player().Office!.Leader.Form);
        Assert.Equal("coup", Player().Transition!.Route);
        Assert.Equal("Personalist rule", Country().Institutions!.Government!.Authority);
        Assert.Equal(order.Term + 1, Country().GovernmentTerm);
        Assert.Empty(GovernmentMarket.Offers(Scenario, reg.Runner.Current.World, reg.Runner.StateTariff, id).Single().Transitions);
        reg.Reopen();
        Assert.Equal(seat, reg.Runner.Appoint(account, order));
        Assert.Equal(50, reg.Accounts.History(account)!.Account.Credits);
        Assert.Equal(seat.Seat, Assert.Single(Player().Seats!.Value).Id);
        var command = new PlayerOrder(Guid.NewGuid(), order.Branch, id, Player().Office!.Leader.Mandate,
            "mobilization", Option: "call", Value: 50, Seat: seat.Seat, Confirm: true);
        Assert.Throws<InvalidOperationException>(() => reg.Runner.Govern(account, command with { Confirm = false }));
        Assert.Throws<InvalidOperationException>(() => reg.Runner.Govern(account, command with { Value = 101 }));
        Assert.Equal("filed", reg.Runner.Govern(account, command).Result);
        reg.Reopen();
        reg.Runner.Execute(new(Guid.NewGuid(), "pause", null));
        reg.Runner.Execute(new(Guid.NewGuid(), "step", null));
        Assert.Equal(50, reg.Runner.Current.World.Security!.Defense.First(f => f.CountryId == id).Orders!.ReservePercent);
        reg.Runner.Execute(new(Guid.NewGuid(), "month", null));
        reg.Reopen();
        Assert.True(Player().Transition!.Reviews > 0);
        Assert.Equal("personal", Player().Office!.Leader.Form);
        Assert.Equal(seat.Seat.ToString(), reg.Store.Career(account)!.Seat);
        Assert.Single(reg.Accounts.History(account)!.Payments);
        reg.Runner.Execute(new(Guid.NewGuid(), "play", null));
        var release = command with { Id = Guid.NewGuid(), Value = 0, Option = "release" };
        Assert.Equal("filed", reg.Runner.Govern(account, release).Result);
        reg.Runner.Retire(account, new(order.Branch, id, seat.Seat.ToString()));
        Assert.DoesNotContain(Player().Office!.Agenda, a => a.Id == release.Id);
        Assert.Null(Country().DeploymentMandate);
        Assert.Null(reg.Runner.Current.World.Security!.Defense.First(f => f.CountryId == id).Orders);
        Assert.Throws<InvalidOperationException>(() => reg.Runner.Govern(account, release with { Id = Guid.NewGuid() }));
    }

    [Fact]
    public void NationalMilitaryRouteNeedsArmedForcesAndCannotReplacePlayers()
    {
        using var reg = new Registry();
        reg.Runner.Execute(new(Guid.NewGuid(), "pause", null));
        reg.Runner.Execute(new(Guid.NewGuid(), "month", null));
        reg.Runner.Execute(new(Guid.NewGuid(), "play", null));
        var world = reg.Runner.Current.World;
        var order = Transition(reg, "AUT");
        var force = world.Security!.Defense.Single(d => d.CountryId == "AUT");
        var unarmed = world with
        {
            Security = world.Security with
            { Defense = world.Security.Defense.Replace(force, force with { ActivePersonnel = 0 }) }
        };
        Assert.DoesNotContain(GovernmentMarket.Offers(Scenario, unarmed, reg.Runner.StateTariff, "AUT").Single().Transitions,
            r => r.Id == "coup");
        var finance = reg.Account("finance", 1);
        var leader = reg.Account("head", 1);
        var job = Choose(reg, "Finance");
        reg.Accounts.SetCredits(finance, leader, 100, job.Credits, DateTimeOffset.UtcNow);
        reg.Accounts.SetCredits(leader, finance, 100, order.Credits, DateTimeOffset.UtcNow);
        reg.Runner.Appoint(finance, job);
        Assert.Throws<InvalidOperationException>(() => reg.Runner.Appoint(leader, order));
        reg.Runner.Appoint(leader, Choose(reg, "executive"));
        var held = reg.Runner.Current.World;
        Assert.Null(held.PlayerStates!.Find("AUT")!.Transition);
        Assert.Equal(world.Countries.Single(c => c.Id == "AUT").Institutions, held.Countries.Single(c => c.Id == "AUT").Institutions);
        Assert.Equal(2, held.PlayerStates.Find("AUT")!.Seats!.Value.Length);
    }
}
