using WorldSim.Application;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class FoundingTests
{
    [Fact]
    public void IdentityReviewDoesNotTransferTheStateOrInvalidateItsOfficeAndCanBeAppealed()
    {
        using var reg = new Registry();
        var owner = reg.Account("founder");
        var reporter = reg.Account("viewer", 1);
        var moderator = reg.Account("reviewer", 1);
        var claim = reg.Runner.ReserveState(owner, reg.Proposal(), []);
        var id = claim.StateId;
        var branch = claim.Order.Branch;
        var report = new IdentityReport(branch, id, "name", "offensive");
        Assert.Throws<InvalidOperationException>(() => reg.Runner.ReportIdentity(reporter, report));
        reg.Runner.Execute(new(Guid.NewGuid(), "pause", null));
        reg.Runner.Execute(new(Guid.NewGuid(), "month", null));
        reg.Runner.Execute(new(Guid.NewGuid(), "step", null));
        var original = reg.Runner.Current;
        Assert.Throws<InvalidOperationException>(() => reg.Runner.ReportIdentity(reporter, report with { Subject = "office" }));
        Assert.Throws<InvalidOperationException>(() => reg.Runner.ReportIdentity(reporter, report with { Reason = "appeal" }));
        reg.Runner.ReportIdentity(reporter, report);
        reg.Runner.ReportIdentity(reporter, report);
        var issue = Assert.Single(reg.Store.Reports(branch));
        Assert.Same(original, reg.Runner.Current);
        Assert.Empty(reg.Store.Reports(Guid.NewGuid()));
        var review = new IdentityReview(branch, issue.Ticket, "hide");
        Assert.Throws<InvalidOperationException>(() => reg.Runner.ReviewIdentity(moderator, review with { Decision = "restore" }));
        reg.Runner.ReviewIdentity(moderator, review);
        Assert.Throws<InvalidOperationException>(() => reg.Runner.ReviewIdentity(moderator, review));
        var hidden = reg.Runner.Current.World;
        Assert.Equal(id, hidden.Constitution!.Order!.Status(id)!.Name);
        var player = hidden.PlayerStates!.Find(id)!;
        Assert.True(player.NameHidden);
        Assert.False(player.FlagHidden);
        Assert.Equal(id, Scenario.At(hidden).Countries.Single(x => x.Id == id).Name);
        Assert.DoesNotContain(Prague.Name, reg.Runner.Event(id + "/founding")!.Title, StringComparison.Ordinal);
        Assert.Same(original.World.PlayerStates!.Find(id)!.Office, player.Office);
        Assert.True(PlayerProtection.National(hidden, id));
        reg.Runner.ReportIdentity(reporter, report with { Subject = "flag", Reason = "impersonation" });
        var flag = Assert.Single(reg.Store.Reports(branch));
        reg.Runner.ReviewIdentity(moderator, new(branch, flag.Ticket, "hide"));
        reg.Reopen();
        var saved = reg.Runner.Current.World.PlayerStates!.Find(id)!;
        Assert.True(saved.NameHidden && saved.FlagHidden);
        Assert.NotEqual(Prague.Flag, saved.Flag);
        var held = Assert.Single(((IFoundingStore)reg.Store).HeldIdentities(branch));
        Assert.Equal(Prague.Flag.Symbol, held.Symbol);
        Assert.Equal(StateIdentity.Key(Prague.Name), held.NameKey);
        var other = reg.Runner.FoundingMarketFor(reg.Runner.Current, "DE-HH", []);
        var route = other.Offer.Routes.First(r => r.Obstacle == null);
        var copy = Prague with { Parent = "DEU", Region = "DE-HH", Route = route.Id, Name = "Hanzovní země" };
        var error = Assert.Throws<InvalidOperationException>(() => other.Quote(copy, 1));
        Assert.Contains("vlajku", error.Message, StringComparison.Ordinal);
        var different = copy with { Flag = Flag with { First = "BEBE6A" } };
        Assert.Equal(different.Name, other.Quote(different, 1).Draft.Name);
        Assert.Throws<InvalidOperationException>(() => other.Quote(different with { Name = Prague.Name }, 1));
        Assert.Empty(reg.Store.Reports(branch));
        var appeal = report with { Reason = "appeal" };
        Assert.Throws<InvalidOperationException>(() => reg.Runner.ReportIdentity(reporter, appeal));
        foreach (var field in new[] { "name", "flag" })
        {
            reg.Runner.ReportIdentity(owner, appeal with { Subject = field });
            var reconsider = Assert.Single(reg.Store.Reports(branch));
            reg.Runner.ReviewIdentity(moderator, new(branch, reconsider.Ticket, "restore"));
        }
        reg.Runner.Execute(new(Guid.NewGuid(), "step", null));
        var restored = reg.Runner.Current.World;
        Assert.Equal(Prague.Name, restored.PlayerStates!.Find(id)!.Name);
        Assert.Equal(Prague.Flag.Symbol, restored.Constitution!.Order!.Status(id)!.Flag);
        Assert.Single(reg.Accounts.History(owner)!.Payments);
        Assert.Equal(owner, reg.Account("founder"));
        Assert.NotNull(reg.Runner.Government(owner).Today);
        reg.Runner.ReportIdentity(reporter, report);
        var final = Assert.Single(reg.Store.Reports(branch));
        reg.Runner.ReviewIdentity(moderator, new(branch, final.Ticket, "dismiss"));
        reg.Runner.ReportIdentity(reporter, report);
        Assert.Empty(reg.Store.Reports(branch));
    }
}
