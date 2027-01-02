using System.Collections.Immutable;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Theory]
    [InlineData("automatic", "CZE", "SVK")]
    [InlineData("manual", "CZE", "SVK")]
    [InlineData("objective", "SVK", "CZE")]
    [InlineData("urgent", "SVK", "CZE")]
    public void CabinetPeaceModeFollowsTheDeclarationAndCanBeRevised(string mode, string actor, string other)
    {
        var engine = new WorldEngine(Scenario);
        var (world, seat) = CabinetEntry(engine, February.Value, actor);
        var target = StateFrontier.Read(Scenario, world, actor).With(other)!.TerritorialTargets[0];
        var order = new PlayerOrder(Guid.NewGuid(), Guid.NewGuid(), actor, world.PlayerStates!.Find(actor)!.Office!.Leader.Mandate,
            "war", other, "territory", Confirm: true, Region: target, Seat: seat)
        {
            PeaceMode = mode, Limits = new("regional", 100, 50, 5, "defend")
            {
                Directive = new() { Home = 55, DelegatedDays = 91, First = new("support", 10, "recover") }
            }
        };
        Assert.Throws<InvalidOperationException>(() => engine.Govern(world,
            order with { Limits = new("regional", -1, 0, 0, "defend") }));
        Assert.Throws<InvalidOperationException>(() => engine.Govern(world, order with { PeaceMode = "force" }));
        Assert.Throws<InvalidOperationException>(() => engine.Govern(world, order with { Action = "audit", Target = null, Region = null, Option = null }));
        var filed = engine.Govern(world, order).World;
        Assert.Equal(mode, filed.PlayerStates!.Find(actor)!.Office!.Agenda.Single(m => m.Id == order.Id).PeaceMode);
        var first = engine.Advance(filed, true);
        var war = Assert.Single(first.Security!.Disputes, d => d.Opposes(actor, other));
        var cabinet = first.Countries.Single(c => c.Id == actor);
        var rival = first.Countries.Single(c => c.Id == other);
        Assert.Equal(mode, WarTermination.Mode(war, cabinet));
        Assert.Null(WarTermination.Mode(war, rival));
        Assert.Equal(mode, first.PlayerStates!.Find(actor)!.Office!.Minutes.Single(m => m.MotionId == order.Id && m.Result == "implemented").PeaceMode);
        var member = WarStrategyCalendar.Mandate(war.Chronicle!.Strategy, actor)!;
        Assert.Equal(order.Limits, member.Limits);
        Assert.Equal(mode == "urgent", member.OpenToPeace);
        Assert.Equal(target, member.Primary.Region);
        Assert.Null(WarStrategyCalendar.Mandate(war.Chronicle.Strategy, other)!.PeaceMode);
        var change = order with
        {
            Id = Guid.NewGuid(),
            Action = "peace",
            Option = "timing",
            Region = null,
            Target = war.Id,
            PeaceMode = mode == "urgent" ? "manual" : "urgent"
        };
        Assert.Throws<InvalidOperationException>(() => engine.Govern(first, change with { Confirm = false }));
        Assert.Throws<InvalidOperationException>(() => engine.Govern(first, change with { PeaceMode = mode }));
        var limitsOnly = engine.Govern(first, change with
        { PeaceMode = mode, Limits = new("objective", 50, 0, 3, "contain") }).World;
        var limited = engine.Advance(limitsOnly, true).Security!.Disputes.Single(w => w.Id == war.Id);
        Assert.Equal("contain", WarStrategyCalendar.Mandate(limited.Chronicle!.Strategy, actor)!.Limits?.Response);
        var pending = engine.Govern(first, change).World;
        var second = engine.Advance(pending, true);
        var changed = second.Security!.Disputes.Single(w => w.Id == war.Id);
        Assert.Equal(change.PeaceMode, WarTermination.Mode(changed, second.Countries.Single(c => c.Id == actor)));
        Assert.Null(changed.PeaceOn);
        Assert.False(changed.Chronicle!.Strategy!.Accepted);
        var repeated = war with { WarSince = war.WarSince!.Value.AddDays(-1) };
        var obsolete = engine.Advance(pending with
        {
            Security = pending.Security! with { Disputes = pending.Security.Disputes.Replace(war, repeated) }
        }, true);
        Assert.Contains(obsolete.PlayerStates!.Find(actor)!.Office!.Minutes, m => m.MotionId == change.Id && m.Result == "cancelled");
    }

    [Theory]
    [InlineData("CZE", "SVK")]
    [InlineData("SVK", "CZE")]
    public void CabinetStandingOrderNeverOverridesManualPeaceOrAChangeOfGovernment(string actor, string rival)
    {
        var world = February.Value;
        var government = world.Countries.Single(c => c.Id == actor) with { DeploymentMandate = "territorial" };
        var security = world.Security!;
        var force = security.Defense.Single(f => f.CountryId == actor);
        var war = new DisputeState("war", "", actor, rival, "", "", 0, 0, world.Date, null, null, "", [], Initiator: actor);
        var m = DelegateFor(actor, actor) with { Term = government.GovernmentTerm, Joined = world.Date,
            OpenToPeace = false, Limits = new("regional", 0, 0, 0, "defend")
            { Directive = new() { First = new("duration", 91, "talks") } } };
        var report = StaffReports.CloseMember(war, m, world.Date.AddDays(91));
        m = m with { Review = CampaignObservations.Close(war, m, report, government), Briefing = report };
        Assert.Equal("talks", m.Review.Current.Action);
        Assert.True(WarTermination.Resolve(m, war, security, government, force).OpenToPeace);
        Assert.False(WarTermination.Resolve(m with { PeaceMode = "manual" }, war, security, government, force).OpenToPeace);
        var expired = WarTermination.Resolve(m, war, security, government with { DeploymentMandate = null }, force);
        Assert.Null(expired.Limits);
        Assert.False(CampaignPolicy.Constrained(expired));
        Assert.False(expired.OpenToPeace);
    }

    [Fact]
    public void CabinetPeaceModeRequiresPossessionAndTheSameGovernment()
    {
        const string id = "CZE", target = "SK-TC";
        var world = February.Value;
        var date = world.Date;
        var cabinet = world.Countries.Single(c => c.Id == id) with { DeploymentMandate = "territorial" };
        var security = world.Security!;
        var force = security.Defense.Single(f => f.CountryId == id);
        var war = new DisputeState("war", "", "SVK", id, "", "", 0, 0, date, null, null, "", [], Initiator: id);
        var member = DelegateFor(id, id) with
        {
            Primary = new("Territorial control", target, 74, 100),
            PeaceMode = "objective",
            Term = cabinet.GovernmentTerm,
            OpenToPeace = true
        };
        var occupation = new RegionalOccupation(target, "SVK", id, war.Id, war.Id, "battle", date);
        WarMandate Review(WarMandate actor, SecurityState state) => WarTermination.Resolve(actor, war, state, cabinet, force);
        var held = security with { Occupations = [occupation] };
        Assert.False(Review(member, security).OpenToPeace);
        Assert.False(Review(member, held with { Occupations = [occupation with { WarId = "previous" }] }).OpenToPeace);
        Assert.False(Review(member, held with { Occupations = [occupation with { Disrupted = true }] }).OpenToPeace);
        Assert.True(Review(member, held).OpenToPeace);
        Assert.False(Review(member with { PeaceMode = "manual" }, held).OpenToPeace);
        Assert.True(Review(member with { PeaceMode = "urgent" }, security).OpenToPeace);
        Assert.Null(Review(member with { Term = cabinet.GovernmentTerm - 1 }, held).PeaceMode);
        Assert.Null(WarTermination.Resolve(member, war, held, cabinet with { DeploymentMandate = null }, force).PeaceMode);
        Assert.Null(WarTermination.Resolve(member, war, held, cabinet, force with { ActivePersonnel = 0 }).PeaceMode);
        var limited = member with { Primary = new("Limited action", null, 36, 99) };
        Assert.False(Review(limited, security).OpenToPeace);
        Assert.True(Review(limited with { Primary = limited.Primary with { Progress = 100 } }, security).OpenToPeace);
    }

    [Fact]
    public void CabinetPeaceModeNeverSignsForTheOtherCountry()
    {
        var date = February.Value.Date;
        var history = new ConflictHistory(date, date, "Ceasefire", 90, 50, 0, 2, 100, 100, 40, [], []);
        var war = new DisputeState("war", "", "B", "A", "", "", 0, 0, date, null, null, "", [], Initiator: "A", Chronicle: history);
        var a = DelegateFor("A", "A") with { PeaceMode = "urgent", Minimum = 30, Willingness = 100, OpenToPeace = true };
        var b = DelegateFor("B", "B") with { OpenToPeace = false };
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var draft = WarStrategyCalendar.Bargain(war, history, new(date, [a, b], []), date.AddDays(1), events);
        Assert.False(WarStrategyCalendar.Bargain(war, history, draft, date.AddDays(8), events).Accepted);
        var veto = draft with { Members = [a with { PeaceMode = "manual", OpenToPeace = false }, b with { OpenToPeace = true }] };
        Assert.False(WarStrategyCalendar.Bargain(war, history, veto, date.AddDays(8), events).Accepted);
        Assert.True(WarStrategyCalendar.Bargain(war, history, draft with { Members = [a, b with { OpenToPeace = true }] }, date.AddDays(8), events).Accepted);
    }
}
