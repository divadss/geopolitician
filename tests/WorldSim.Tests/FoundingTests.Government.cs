using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class FoundingTests
{
    private static readonly Lazy<WorldState> Presidential = new(() =>
        Found(new(Scenario), Prague with { Route = "coup", Form = "personal" }).World);

    private static GovernmentOffice Office(WorldState world) => world.PlayerStates!.States[0].Office!;

    private static WorldState Calendar(WorldEngine engine, WorldState world, int days = 1) =>
        engine.ReviewPlayerStates(world with { Date = world.Date.AddDays(days), Events = [] });

    private static WorldState ChangeOffice(WorldState world, GovernmentOffice office)
        => world with { PlayerStates = new([world.PlayerStates!.States[0] with { Office = office }]) };

    private static WorldState Dismiss(WorldState world)
    {
        var c = world.Countries[^1];
        return world with { Countries = world.Countries.SetItem(world.Countries.Length - 1, c with { GovernmentTerm = c.GovernmentTerm + 1 }) };
    }

    private static PlayerOrder Submit(WorldState world, string action, string? target = null, string? option = null,
        int value = 0, bool confirm = false) => new(Guid.NewGuid(), Guid.NewGuid(), world.Countries[^1].Id,
        Office(world).Leader.Mandate, action, target, option, value, Confirm: confirm);

    [Fact]
    public void OfficePowersFollowTheCharterAndCannotBypassTheFirstElection()
    {
        var engine = new WorldEngine(Scenario);
        var (world, republic) = Found(engine, Prague);
        var powers = PlayerAuthority.Powers(world, republic, world.Countries[^1]);
        var revenue = Assert.Single(powers, p => p.Id == "tax");
        Assert.Equal(Power.Propose, revenue.Power);
        Assert.NotNull(revenue.Obstacle);
        Assert.Throws<InvalidOperationException>(() => engine.Govern(world, Submit(world, "tax", value: 32)));
        Assert.DoesNotContain(powers, p => p.Id == "succession");
        Assert.NotEmpty(Office(world).Goals);
        Assert.NotEmpty(Office(world).Interests);
        var executive = Presidential.Value;
        var direct = PlayerAuthority.Powers(executive, executive.PlayerStates!.States[0], executive.Countries[^1]);
        Assert.Equal(Power.Decide, Assert.Single(direct, p => p.Id == "tax").Power);
        Assert.Throws<InvalidOperationException>(() => engine.Govern(executive, Submit(executive, "resign")));
        Assert.Throws<InvalidOperationException>(() => engine.Govern(executive, Submit(executive, "tax", value: 82)));
        Assert.Throws<InvalidOperationException>(() => engine.Govern(executive, Submit(executive, "delegation") with
        {
            Policy = new(Borrowing: 101)
        }));
    }

    [Fact]
    public void DismissalCancelsPendingRequestsButPreservesEnactedStatutesAndClaims()
    {
        var engine = new WorldEngine(Scenario);
        var world = Presidential.Value;
        var order = Submit(world, "tax", value: 27);
        var proposed = engine.Govern(world, order);
        Assert.Equal("filed", proposed.Receipt.Result);
        Assert.Throws<InvalidOperationException>(() => engine.Govern(proposed.World, Submit(proposed.World, "tax", value: 9)));
        var dismissed = Calendar(engine, Dismiss(proposed.World));
        var left = Office(dismissed);
        Assert.Equal("opposition", left.Leader.Status);
        Assert.Contains(left.Minutes, m => m.Action == "tax" && m.Result == "cancelled" &&
            m.MotionId == order.Id && m.Bill == new FiscalTerms(27));
        Assert.Equal(world.Countries[^1].IncomeTaxRate, dismissed.Countries[^1].IncomeTaxRate);
        Assert.Null(dismissed.Countries[^1].DeploymentMandate);
        Assert.Throws<InvalidOperationException>(() => engine.Govern(dismissed, order));
        Assert.Throws<InvalidOperationException>(() => engine.Govern(dismissed, Submit(dismissed, "tax", value: 27)));
        Assert.True(dismissed.PlayerStates!.Protected(order.StateId));
        var enacted = Calendar(engine, proposed.World);
        Assert.Equal("enacted", Assert.Single(Office(enacted).Agenda, m => m.Action == "tax").Stage);
        var effective = Calendar(engine, Dismiss(enacted));
        Assert.Equal(.27, effective.Countries[^1].IncomeTaxRate);
        Assert.Empty(Office(effective).Agenda);
        Assert.Contains(Office(effective).Minutes, m => m.Action == "tax" && m.Result == "implemented");
        Assert.NotNull(Office(effective).Terms[^1].Closing);
        Assert.Single(effective.Events, e => e.Type == "government_decision");
    }

    [Fact]
    public void UnattendedCabinetHonoursStandingLimitsAndRecordsDefaults()
    {
        var engine = new WorldEngine(Scenario);
        var world = Presidential.Value;
        var today = Office(world);
        var petition = Assert.Single(today.Agenda);
        Assert.Equal("supplies", petition.Action);
        var declined = engine.Govern(world, Submit(world, "answer", "supplies", "unfunded")).World;
        Assert.Empty(Office(declined).Agenda);
        Assert.Equal("unfunded", Office(declined).Minutes[^1].Reason);
        Assert.Equal(world.Date.AddDays(WorldEngine.PersonalReview), petition.Review);
        var normal = Calendar(engine, world, WorldEngine.PersonalReview);
        Assert.Equal("delegated", Office(normal).Minutes[^1].Result);
        Assert.Equal("Emergency", Calendar(engine, normal).Countries[^1].CabinetPriority.ToString());
        var policy = new Delegation(3, 0, "Research", "guard", "hold", "trade", "advice");
        var revised = engine.Govern(world, Submit(world, "delegation") with { Policy = policy }).World;
        var effective = Calendar(engine, revised);
        Assert.Equal(policy, Office(effective).Policy);
        Assert.Equal("guard", effective.Countries[^1].DeploymentMandate);
        var absent = Calendar(engine, effective, WorldEngine.PersonalReview - 1);
        Assert.Equal("expired", Office(absent).Minutes[^1].Result);
        Assert.Empty(Office(absent).Agenda);
        var c = absent.Countries[^1];
        var plan = new FiscalPolicy(.2, 1, 1, new(.05, .06, 200, 0, 100));
        var guarded = WorldEngine.CabinetBudget(plan, c, Office(absent), world.Date);
        Assert.Equal(0, guarded.Credit!.Value.Limit);
        Assert.Equal(0, guarded.Credit!.Value.FundLimit);
        Assert.False(DeploymentAuthorization.Decide(c, null, world.Date, DeploymentMission.Expedition)!.Permitted);
        Assert.False(DeploymentAuthorization.Decide(c, null, world.Date, DeploymentMission.CollectiveDefence)!.Permitted);
        Assert.True(DeploymentAuthorization.Decide(c, null, world.Date, DeploymentMission.Defence)!.Permitted);
    }

    [Fact]
    public void AppropriationsMoveWithinThePassedEnvelopeAndRespectExecutionDelays()
    {
        var engine = new WorldEngine(Scenario);
        var world = Presidential.Value;
        var prior = world.Countries[^1].PublicAccounts!.Law.Current;
        var proposed = engine.Govern(world, Submit(world, "budget", "Construction", "Healthcare", 10));
        var enacted = Calendar(engine, proposed.World);
        Assert.Same(prior, enacted.Countries[^1].PublicAccounts!.Law.Current);
        var effective = Calendar(engine, enacted);
        var law = effective.Countries[^1].PublicAccounts!.Law;
        var moved = Assert.Single(Office(effective).Minutes, m => m.Action == "budget" && m.Result == "implemented");
        Assert.Equal("Construction", moved.Target);
        Assert.Equal(new FiscalTerms(10, "Healthcare"), moved.Bill);
        Assert.True(prior.Amount(BudgetChapter.Healthcare) > 0);
        Assert.Equal(.9 * prior.Amount(BudgetChapter.Healthcare), law.Current.Amount(BudgetChapter.Healthcare), 7);
        Assert.Equal(prior.Spending, law.Current.Spending, 6);
        Assert.Equal(law.Current.Amount(BudgetChapter.Construction) / law.ReferenceOutput, law.CapitalShare, 7);
        Assert.True(law.CapitalShare > world.Countries[^1].PublicAccounts!.Law.CapitalShare);
    }

    [Fact]
    public void IllnessDeathAndNewCareerRevokeTheMandateEvenWithoutElections()
    {
        var engine = new WorldEngine(Scenario);
        var world = Presidential.Value;
        var office = Office(world);
        var original = office.Leader;
        var ill = Calendar(engine, ChangeOffice(world, office with { Leader = original with { Health = 37 } }));
        Assert.Equal("leave", Office(ill).Leader.Status);
        Assert.Empty(PlayerAuthority.Powers(ill, ill.PlayerStates!.States[0], ill.Countries[^1]));
        var back = Calendar(engine, ChangeOffice(ill, Office(ill) with
        {
            Leader = Office(ill).Leader with { Health = 66, LeaveUntil = ill.Date }
        }));
        Assert.Equal("office", Office(back).Leader.Status);
        Assert.True(Office(back).Leader.Mandate > original.Mandate);
        var old = ChangeOffice(world, office with { Leader = original with { Born = world.Date.AddYears(-116) } });
        var dead = engine.ReviewPlayerStates(old with { Date = world.Date.AddMonths(1) });
        Assert.Equal("deceased", Office(dead).Leader.Status);
        Assert.Equal(world.Date.AddMonths(1), Office(dead).Leader.Dead);
        Assert.Throws<InvalidOperationException>(() => engine.Govern(dead, Submit(world, "delegation")));
        var start = Calendar(engine, engine.Govern(dead, Submit(dead, "career", confirm: true)).World);
        Assert.Equal(original.Generation + 1, Office(start).Leader.Generation);
        Assert.Equal("opposition", Office(start).Leader.Status);
        Assert.Single(start.PlayerStates!.States);
        Assert.Equal(dead.Constitution, start.Constitution);
    }
}
