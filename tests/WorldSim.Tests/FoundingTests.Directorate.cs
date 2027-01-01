using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class FoundingTests
{
    [Fact]
    public void DirectorateViolenceChangesThePlayersActualMandate()
    {
        var world = Presidential.Value;
        var engine = new WorldEngine(Scenario);
        var c = world.Countries[^1];
        var hurt = engine.OfficeIncident(world, c.Id, "executive", false);
        Assert.Equal("leave", Office(hurt).Leader.Status);
        Assert.Equal(world.Date.AddDays(60), Office(hurt).Leader.LeaveUntil);
        Assert.Throws<InvalidOperationException>(() => engine.Govern(hurt, Submit(world, "tax", value: 30)));
        var successor = engine.OfficeIncident(world, c.Id, "executive", true);
        Assert.Equal("deceased", Office(successor).Leader.Status);
        Assert.Equal(c.GovernmentTerm + 1, successor.Countries[^1].GovernmentTerm);
    }

    [Fact]
    public void DirectorateOrdersRespectAuthorityBudgetAndCaseClosure()
    {
        var world = Presidential.Value;
        var engine = new WorldEngine(Scenario);
        var plan = new IntelligencePolicy(Focus: "defence", Priorities: ["USA"], Share: false);
        var order = Submit(world, "intelligence", value: 10, confirm: true) with { Service = new(plan) };
        Assert.Throws<InvalidOperationException>(() => engine.Govern(world, order with { Confirm = false }));
        Assert.Throws<InvalidOperationException>(() => engine.Govern(world, order with { Action = "tax" }));
        Assert.Throws<InvalidOperationException>(() => engine.Govern(world, order with
        {
            Service = new(plan with { Priorities = [world.Countries[^1].Id] })
        }));
        var filed = engine.Govern(world, order).World;
        Assert.Null(filed.Countries[^1].Bureau?.Policy);
        var unfunded = Calendar(engine, filed, 8);
        Assert.Contains(Office(unfunded).Minutes, m => m.MotionId == order.Id && m.Reason == "funds");
        Assert.Equal(0, Office(unfunded).IntelligenceStaff);

        var settled = Until(engine, world, world.Date.AddMonths(1));
        var paidOrder = Submit(settled, "intelligence", value: 10, confirm: true) with { Service = new(plan) };
        var active = Calendar(engine, engine.Govern(settled, paidOrder).World, 8);
        var c = active.Countries[^1];
        Assert.True(c.Bureau?.Policy == plan, string.Join(", ", Office(active).Minutes
            .Where(m => m.MotionId == paidOrder.Id).Select(m => m.Result + "/" + m.Reason)));
        Assert.Equal(plan, c.Bureau?.Policy);
        Assert.True(Office(active).IntelligenceStaff > 0);
        Assert.Equal(10, c.Bureau!.Allocation);
        var file = WorldEngine.NewCase(active.Date, c.Id, "network", null, "USA", 70, false, 0);
        var reply = Submit(active, "intelligence", confirm: true) with { Service = new(Case: file.Id, Response: "seal") };
        WorldState WithCase(ServiceCase f) => active with
        {
            Countries = active.Countries.Replace(c, c with { Bureau = c.Bureau with { Cases = [f] } })
        };
        Assert.Throws<InvalidOperationException>(() => engine.Govern(WithCase(file), reply));
        var result = Calendar(engine, engine.Govern(WithCase(file with { Closed = active.Date }), reply).World, 8);
        Assert.Equal("seal", Assert.Single(result.Countries[^1].Bureau!.Cases).Response);
        Assert.Equal(Office(active).IntelligenceStaff, Office(result).IntelligenceStaff);
        Assert.Equal(plan, result.Countries[^1].Bureau!.Policy);
        Assert.Null(Bureau.Open(Dismiss(result).Countries[^1]).Policy);
    }
}
