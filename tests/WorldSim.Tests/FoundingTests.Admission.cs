using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class FoundingTests
{
    [Theory]
    [InlineData(9, false, 10, 5, 4, true)]
    [InlineData(8, false, 10, 5, 0, false)]
    [InlineData(9, true, 10, 5, 0, false)]
    [InlineData(12, false, 9, 5, 0, false)]
    [InlineData(15, false, 0, 0, 10, false)]
    public void SeparateCouncilAndAssemblyApprovalIsRequired(int council, bool veto, int yes, int no, int abstain, bool admitted)
    {
        var votes = Enumerable.Range(0, 15).Select(i =>
            (i < council ? VoteChoice.For : VoteChoice.Against, "P" + i, veto ? i >= 10 : i < 5));
        var assembly = Enumerable.Repeat(VoteChoice.For, yes).Concat(Enumerable.Repeat(VoteChoice.Against, no))
            .Concat(Enumerable.Repeat(VoteChoice.Abstain, abstain));
        var result = WorldEngine.CountAdmission(new(2000, 2, 2), votes, assembly);
        Assert.Equal(admitted, result.Admitted);
        Assert.Equal(veto, !result.Vetoes.IsEmpty);
        Assert.Equal(veto || council < 9 ? 0 : yes, result.AssemblyYes);
    }

    [Fact]
    public void ALegalTransferBeforeIndependenceReleasesTheHoldAndTheRightToFound()
    {
        using var reg = new Registry();
        var account = reg.Account("founder");
        var request = reg.Proposal();
        var reservation = reg.Runner.ReserveState(account, request, []);
        var run = reg.Runner.Current;
        var state = run.World.PlayerStates!;
        var foreign = new WorldEngine(Scenario).ReviewPlayerStates(February.Value with
        {
            PlayerStates = state,
            Security = February.Value.Security! with
            {
                Administration = [new(Prague.Region, Prague.Parent, "AUT", "AUT", "treaty", request.Effective, "Peace", "AUT")]
            }
        });
        var claim = foreign.PlayerStates!.Find(reservation.StateId)!;
        Assert.Equal("Cancelled", claim.Status);
        Assert.NotEmpty(claim.Cancellation!);
        reg.Store.Commit(run with { World = foreign }, [], foreign.Events);
        Assert.Equal("Cancelled", reg.Store.Founding(account)!.Status);
        Assert.Equal(request.Credits, reg.Accounts.History(account)!.Account.Credits);
        Assert.Empty(reg.Store.Spending(account, 0));
        reg.Reopen();
        Assert.Equal("Cancelled", reg.Runner.ReserveState(account, request, []).Status);
        reg.Account("founder", 32);
        var route = reg.Runner.FoundingMarketFor(reg.Runner.Current, "DE-HH", []).Offer.Routes.First(r => r.Obstacle == null);
        Assert.Equal("Preparing", reg.Runner.ReserveState(account, reg.Proposal(new("DEU", "DE-HH", route.Id, "parliament",
            Prague.Name, Flag)), []).Status);
    }
}
