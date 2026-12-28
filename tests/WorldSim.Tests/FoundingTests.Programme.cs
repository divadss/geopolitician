using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class FoundingTests
{
    [Fact]
    public void PledgeChangesKeepTheDeadlineAndDeliveryHistoryAndLoweringCostsTrust()
    {
        var engine = new WorldEngine(Scenario);
        var world = Presidential.Value;
        var office = Office(world);
        var food = office.Goals.First(g => g.Metric == "food");
        var prior = food with { Interruptions = 1, Routes = 2, Paid = 4, Delivered = 29 };
        world = ChangeOffice(world, office with { Goals = office.Goals.Replace(food, prior) });
        var lower = Submit(world, "pledge", "food", "amend", 90, true);
        Assert.Throws<InvalidOperationException>(() => engine.Govern(world, lower with { Confirm = false }));
        Assert.Throws<InvalidOperationException>(() => engine.Govern(world, lower with { Value = 50 }));
        Assert.Throws<InvalidOperationException>(() => engine.Govern(world, lower with { Option = "adopt", Value = 0 }));
        var approved = Calendar(engine, engine.Govern(world, lower).World);
        var after = Office(approved);
        var updated = Assert.Single(after.Goals, g => g.Metric == "food");
        Assert.Equal(prior.Target, updated.OriginalTarget);
        Assert.Equal(.9, updated.Target);
        Assert.Equal(prior.Deadline, updated.Deadline);
        Assert.Equal(prior.Interruptions, updated.Interruptions);
        Assert.Equal(prior.Delivered, updated.Delivered);
        Assert.Equal(prior.Paid, updated.Paid);
        Assert.Equal(prior.Routes, updated.Routes);
        Assert.Equal(1, after.Terms[^1].Broken);
        Assert.Equal(office.Leader.Capital - 4, after.Leader.Capital);
        Assert.True(approved.Countries[^1].GovernmentSupport < world.Countries[^1].GovernmentSupport);
        Assert.Contains(approved.Events, e => e.Type == "government_pledge");
        Assert.Throws<InvalidOperationException>(() => engine.Govern(approved, lower with { Id = Guid.NewGuid(), Value = 95 }));

        var newMandate = ChangeOffice(approved, after with { Leader = after.Leader with { Mandate = after.Leader.Mandate + 1 } });
        var accepted = engine.Govern(newMandate, Submit(newMandate, "pledge", "food", "adopt")).World;
        var retained = Calendar(engine, accepted);
        var adopted = Office(retained).Goals.First(g => g.Metric == "food");
        Assert.Equal(Office(newMandate).Leader.Mandate, adopted.Mandate);
        Assert.Equal(updated.OriginalTarget, adopted.OriginalTarget);
        Assert.Equal(updated.Delivered, adopted.Delivered);
        Assert.Equal("adopt", adopted.Decision);
    }

    [Fact]
    public void WithdrawingACommitmentIsFinalAndALateDecisionCannotRewriteANewYear()
    {
        var engine = new WorldEngine(Scenario);
        var world = Presidential.Value;
        var withdraw = Submit(world, "pledge", "power", "withdraw", confirm: true);
        var filing = engine.Govern(world, withdraw).World;
        var stopped = Calendar(engine, filing);
        var after = Office(stopped);
        Assert.Contains(after.Goals, g => g.Metric == "power" && g.Status == "withdrawn");
        Assert.Equal(1, after.Terms[^1].Broken);
        Assert.Throws<InvalidOperationException>(() => engine.Govern(stopped, withdraw with { Id = Guid.NewGuid() }));

        var office = Office(world);
        var close = office.NextReview!.Value;
        var expired = engine.ReviewPlayerStates(filing with { Date = close, Events = [] });
        Assert.Contains(Office(expired).Goals, g => g.Metric == "power" && g.Started == close && g.Status == "open");
        Assert.DoesNotContain(Office(expired).Goals, g => g.Status == "withdrawn");
        Assert.Contains(Office(expired).Minutes, m => m.Action == "pledge" && m.Result == "cancelled");
        Assert.Throws<InvalidOperationException>(() => engine.Govern(world with { Date = close.AddDays(-1) }, withdraw));
    }
}
