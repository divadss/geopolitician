using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class FoundingTests
{
    [Fact]
    public void RollingCalendarStartsAtConfirmationAndPreservesTheRequestOnRetryAndRestore()
    {
        using var reg = new Registry();
        var account = reg.Account("at-speed");
        var previous = reg.Proposal();
        reg.Runner.Execute(new(Guid.NewGuid(), "pause", null));
        reg.Runner.Execute(new(Guid.NewGuid(), "month", null));
        reg.Runner.Execute(new(Guid.NewGuid(), "play", null));
        var world = reg.Runner.Current.World;
        var date = FoundingCatalog.EffectiveOn(world.Date);
        Assert.True(date > previous.Effective);
        var order = previous with { FlexibleDate = true };
        foreach (var invalid in new[]
        {
            previous, order with { Credits = 25 }, order with { Effective = date.AddMonths(1) },
            order with { Effective = default }, order with { Settlement = "other" },
            order with { Draft = order.Draft with { Route = "coup" } }
        })
            Assert.Throws<InvalidOperationException>(() => reg.Runner.ReserveState(account, invalid, []));
        Assert.Same(world, reg.Runner.Current.World);
        var receipt = reg.Runner.ReserveState(account, order, []);
        Assert.Equal(order, receipt.Order);
        Assert.Equal(world.Date, receipt.Confirmed);
        Assert.Equal(date, receipt.Effective);
        Assert.InRange(receipt.Effective.DayNumber - receipt.Confirmed.DayNumber, 8, 40);
        Assert.Equal(date, Assert.Single(reg.Runner.Current.World.PlayerStates!.States).Effective);
        reg.Reopen();
        Assert.Equal(receipt, reg.Runner.ReserveState(account, order, []));
        Assert.Equal(1000, reg.Accounts.History(account)!.Account.Reserved);
    }

    [Fact]
    public void FlexibleDatesCannotChangeBuyoutCompensationOrReserveAnOccupiedRegion()
    {
        var world = Start.Value;
        var country = world.Countries.First(c => c.Id == Prague.Parent);
        var parent = country with { Budget = new(0, 0, 0, 0, 0, 0, 100000) };
        var opening = world.Regions.First(r => r.Id == Prague.Region);
        var region = opening with { NominalOutput = 1200 };
        var vote = new StatusBallot(Prague.Region, parent.Id, Prague.Name, "local", null,
            world.Date, world.Date, "Ratified", null, false, [], [],
            new(world.Date, 100000, 0, 0, 63000, 20000, 800));
        var signed = world with
        {
            Countries = world.Countries.Replace(country, parent),
            Regions = world.Regions.Replace(opening, region),
            Constitution = new([], [], []) { Order = TerritorialOrder.Empty with { Ballots = [vote] } }
        };
        var quote = Market(signed).Quote(Prague with { Route = "buyout" }, 1);
        Assert.True(quote.Compensation > 0);
        var request = new FoundingOrder(Guid.NewGuid(), Guid.NewGuid(), quote.Draft, quote.Credits,
            quote.Version, quote.Effective, quote.Settlement, true);
        var later = signed with { Date = signed.Date.AddMonths(1) };
        var changed = later with { Regions = later.Regions.Replace(region, region with { NominalOutput = 2 * region.NominalOutput }) };
        var latest = Market(changed).Quote(quote.Draft, 1);
        Assert.Equal(quote.Credits, latest.Credits);
        Assert.Equal(2 * quote.Compensation, latest.Compensation);
        Assert.Throws<InvalidOperationException>(() => Market(changed).Reserve(request, "NEW"));
        var reserved = Market(later).Reserve(request, "NEW");
        Assert.Throws<InvalidOperationException>(() => Market(reserved).Reserve(request, "SECOND"));
        var occupied = later with
        {
            Security = later.Security! with
            {
                Administration = [new(Prague.Region, parent.Id, "AUT", "AUT", "occupation", later.Date, "Occupation", parent.Id)]
            }
        };
        Assert.Throws<InvalidOperationException>(() => Market(occupied).Reserve(request, "SECOND"));
    }
}
