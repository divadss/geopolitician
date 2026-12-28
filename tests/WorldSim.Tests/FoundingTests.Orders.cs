using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class FoundingTests
{
    [Fact]
    public void GovernmentDecisionsRequireTheBoundAccountAndReplayOnceAcrossRestart()
    {
        using var reg = new Registry();
        var account = reg.Account("office-holder", 21);
        var stranger = reg.Account("another");
        var request = reg.Proposal(Prague with { Form = "personal", Route = "coup" });
        var reservation = reg.Runner.ReserveState(account, request, []);
        Assert.Null(reg.Runner.Government(account).Today);
        reg.Runner.Execute(new(Guid.NewGuid(), "pause", null));
        reg.Runner.Execute(new(Guid.NewGuid(), "month", null));
        reg.Runner.Execute(new(Guid.NewGuid(), "step", null));
        var (run, claim, today) = reg.Runner.Government(account);
        Assert.Equal(reservation.StateId, claim!.StateId);
        Assert.Equal(request.Effective, today!.On);
        Assert.Null(reg.Runner.Government(stranger).Claim);
        var order = Submit(run.World, "tax", value: 18) with { Branch = request.Branch };
        Assert.Throws<InvalidOperationException>(() => reg.Runner.Govern(stranger, order));
        Assert.Throws<InvalidOperationException>(() => reg.Runner.Govern(account, order with { Branch = Guid.NewGuid() }));
        Assert.Throws<InvalidOperationException>(() => reg.Runner.Govern(account, order with { Mandate = 12 }));
        Assert.Equal(run.World.Revision, reg.Runner.Current.World.Revision);
        var accepted = reg.Runner.Govern(account, order);
        Assert.Equal(accepted, reg.Runner.Govern(account, order));
        Assert.Equal(run.World.Revision + 1, reg.Runner.Current.World.Revision);
        reg.Reopen(true);
        Assert.Equal(accepted, reg.Runner.Govern(account, order));
        Assert.Throws<InvalidOperationException>(() => reg.Runner.Govern(account, order with { Value = 9 }));
        Assert.Single(Office(reg.Runner.Current.World).Agenda, m => m.Action == "tax");
        reg.Runner.Execute(new(Guid.NewGuid(), "step", null));
        reg.Runner.Execute(new(Guid.NewGuid(), "step", null));
        var next = reg.Runner.Current;
        Assert.Equal(.18, next.World.Countries[^1].IncomeTaxRate);
        var ack = Submit(next.World, "acknowledge") with { Branch = next.BranchId };
        reg.Runner.Govern(account, ack);
        Assert.Equal(next.World.Date, Office(reg.Runner.Current.World).Checkpoint!.On);
        Assert.Single(reg.Accounts.History(account)!.Payments);
    }
}
