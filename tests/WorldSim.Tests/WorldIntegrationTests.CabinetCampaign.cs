using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Theory]
    [InlineData("CZE")]
    [InlineData("AUT")]
    public void RetrainingRunsFromTheOrderAndPreservesAnOperationInProgress(string id)
    {
        var engine = new WorldEngine(Scenario);
        var opening = SeatExecutive(engine, February.Value, id);
        var ordered = engine.Advance(Decide(engine, opening, id, "doctrine", "Light infantry"), true);
        var date = ordered.Date;
        var security = ordered.Security!;
        var force = security.Defense.Single(f => f.CountryId == id);
        Assert.Equal(date, force.Orders?.DoctrineOrderedOn);
        var prior = new CommandCycle(date.AddDays(-70), date, date.AddDays(-64), "axis", null,
            "Artillery support", .75, .8, .2, .4, false)
        { DoctrineSince = date.AddYears(-1) };
        FormationFront[] fronts = [new("axis", "region", id, .5, false, true)];
        var staff = force with { Command = prior, Readiness = 80, Sustainment = null };
        var firstReview = CampaignCommand.Review(staff, fronts, security, date, 1);
        Assert.Equal(prior.Doctrine, firstReview.Doctrine);

        var operation = firstReview with { From = date.AddDays(155), Until = date.AddDays(250), Execute = date.AddDays(160) };
        var trained = CampaignCommand.Review(staff with { Command = operation }, fronts, security, date.AddDays(203), 1);
        Assert.Equal("Light infantry", trained.Doctrine);
        Assert.Equal(date.AddDays(203), trained.DoctrineSince);
        Assert.Equal(operation.Axis, trained.Axis);
        Assert.Equal(operation.Execute, trained.Execute);
        Assert.Equal(operation.Until, trained.Until);
        var released = engine.Advance(Decide(engine, ordered, id, "doctrine", "automatic"), true);
        Assert.Null(released.Security!.Defense.Single(f => f.CountryId == id).Orders);
    }

    [Fact]
    public void WarOrdersAreScopedToActiveFightingAndOnlyAClosedFrontLosesItsPriority()
    {
        const string id = "CZE", other = "SVK";
        var engine = new WorldEngine(Scenario);
        var opening = SeatExecutive(engine, February.Value, id);
        var world = Decide(engine, opening, id, "war", "limited", target: other);
        for (var day = 0; day < 10; day++) world = engine.Advance(world, true);
        var state = world.PlayerStates!.Find(id)!;
        var partner = state.Diplomacy!.Positions.Single(p => p.Country == other);
        Assert.Equal("war", partner.Basis);
        Assert.DoesNotContain(state.Office!.Agenda, a => a.Action == "corridor" && a.Target == other);
        var rules = PlayerAuthority.Powers(world, state, world.Countries.First(c => c.Id == id), Scenario);
        var choice = rules.Single(r => r.Id == "front").Choices!.Value.First(c => c.Option == "priority");
        var seat = state.Seats!.Value.Single(s => s.Role == "executive");
        var order = new PlayerOrder(Guid.NewGuid(), Guid.NewGuid(), id, state.Office.Leader.Mandate, "front",
            choice.Target, choice.Option, Region: choice.Region, Confirm: true, Seat: seat.Id);
        world = engine.Govern(world, order).World;
        world = Decide(engine, world, id, "messaging", "propaganda", 80);
        world = Decide(engine, world, id, "warEconomy", "conversion", 85);
        world = engine.Advance(world, true);

        static DefenceOrders? Instructions(WorldState w) => w.Security!.Defense.First(f => f.CountryId == id).Orders;
        static DomesticOrders? Policy(WorldState w) => w.Countries.First(c => c.Id == id).Directives;
        var security = world.Security!;
        var war = security.Disputes.Single(w => w.Id == choice.Target);
        var front = war.Battles.First(b => b.RegionId == choice.Region && NationalDecisions.EligibleFront(b, id, world.Date));
        Assert.Equal(front.Id, Instructions(world)?.Front);
        Assert.Equal(80, Policy(world)?.Messaging);
        Assert.Equal(85, Policy(world)?.Conversion);

        WorldState Reconcile(DisputeState change) => engine.ReviewSeats(world with
        {
            Security = security with { Disputes = security.Disputes.Replace(war, change) }
        });
        var truce = front with { CeasefireUntil = world.Date.AddDays(10) };
        var paused = Reconcile(war with { Battles = war.Battles.Replace(front, truce) });
        Assert.False(NationalDecisions.EligibleFront(truce, id, world.Date));
        Assert.Equal(front.Id, Instructions(paused)?.Front);
        var closed = Reconcile(war with { Battles = war.Battles.Replace(front, front with { ClosedOn = world.Date }) });
        Assert.Null(Instructions(closed)?.Front);
        Assert.Equal(85, Policy(closed)?.Conversion);
        var peace = Reconcile(war with { PeaceOn = world.Date });
        Assert.Null(Instructions(peace));
        Assert.Null(Policy(peace)?.Conversion);
        Assert.Null(Policy(peace)?.Messaging);
    }
}
