using System.Collections.Immutable;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void WorldWarLogisticsDependOnTerrainAndAnOpenPort()
    {
        var remote = CampaignModel.TheatreScale(75000, 48000, 1, .6);
        var dense = CampaignModel.TheatreScale(8000000, 10000, 3, .9);
        Assert.True(remote < .5 && dense > 1);
        Assert.True(remote < CampaignModel.TheatreScale(75000, 48000, 3, 1));
        var island = RegionalOperations.StagingCapacity(150000, 550, true, 1);
        Assert.InRange(island, 10000, 30000);
        Assert.True(RegionalOperations.StagingCapacity(150000, 550, true, .5) < island);
        var opening = OverseasCalendar.ShoreCapacity(80000, 0, 1, 0, false);
        var established = OverseasCalendar.ShoreCapacity(80000, 90, 1, 0, false);
        Assert.InRange(opening, 500, established - 1);
        Assert.True(OverseasCalendar.ShoreCapacity(80000, 90, .5, -.2, false) < established);
        Assert.Equal(80000, OverseasCalendar.ShoreCapacity(80000, 90, 1, 0, true));
        Assert.False(WarStrategyCalendar.MaritimeObjective(1, 8, true, false, false));
        Assert.False(WarStrategyCalendar.MaritimeObjective(4, 8, true, true, false));
        Assert.True(WarStrategyCalendar.MaritimeObjective(4, 8, true, false, false));
    }

    [Fact]
    public void WorldWarSplittingAForceIntoAlliesDoesNotReduceItsExposure()
    {
        var force = SuppliedLine() with { Committed = 20000, Engaged = 15000 };
        var sector = new ContactSector(.4, .4, 0, 0) { Hours = 10, Intensity = .9, EngagedA = 15000, EngagedB = 15000 };
        var line = new FieldFront(Scenario.Start, "Holding", 0, 100, .8, 1, .2, .9, force, force, [sector], 0, .3, .4)
        { ConsecutiveContactDays = 24 };
        var member = new BattleParticipation("A", ConflictSide.A, 1, 60, 60, DeployedPersonnel: 20000);
        var whole = ConflictRecoveryCalendar.Exposure(line, member);
        Assert.True(whole > 0);
        Assert.Equal(whole, 10 * ConflictRecoveryCalendar.Exposure(line, member with { DeployedPersonnel = 2000 }), 7);
        Assert.True(ConflictImpacts.GroundPressure(line) >
            ConflictImpacts.GroundPressure(line with { Urban = .15, ConsecutiveContactDays = 1 }));
        Assert.Equal(0, ConflictImpacts.GroundPressure(line with { Phase = "Unopposed" }));
        Assert.Equal(0, ConflictImpacts.GroundPressure(line with { LimitedTheatre = true }));
    }

    [Fact]
    public void WorldWarAlliesShareOneStagingAreaAndRetainTheBalanceInReserve()
    {
        var world = February.Value;
        var date = world.Date;
        var prior = CampaignAfterBattle(date, false, 60);
        var war = prior with
        {
            Partners = [new("IRN", "IRQ", "IRQ", prior.WarSince!.Value, "Agreement", true)],
            Battles = [prior.Battles[0] with { ClosedOn = null, Score = 0 }]
        };
        var day = new MovementDay(Scenario, world.Security!, world.Countries.ToDictionary(c => c.Id), date, null, null);
        var operations = new RegionalOperations(Scenario);
        ForceBudget Budget() => new(0, 100, 0, 500000, [new("war", "Major", 500000, 500000, 0, [new("sector", 500000)], 0, null)]);
        var plans = new Dictionary<string, ForceBudget> { ["IRN"] = Budget(), ["IRQ"] = Budget(), ["KWT"] = Budget() };
        operations.Coordinate(plans, [war], day);
        int Assigned(string id) => Assert.Single(plans[id].Theatres).Allocated;
        Assert.InRange(Assigned("KWT"), 1, 499999);
        Assert.InRange(Assigned("KWT") - Assigned("IRN") - Assigned("IRQ"), 0, 1);
        Assert.All(plans, p => Assert.Equal(500100, p.Value.Strategic + Assigned(p.Key)));
    }

    [Fact]
    public void WorldWarAnAllyCanSeekCommonPeaceWithoutAbandoningTheCoalition()
    {
        var world = February.Value;
        var date = world.Date;
        var initial = CampaignAfterBattle(date, false, 380);
        var h = initial.Chronicle!;
        var mandate = DelegateFor("IRN", "IRQ") with { Exhaustion = 12, Willingness = 95 };
        var war = initial with
        {
            Partners = [new("IRN", "IRQ", "IRQ", initial.WarSince!.Value, "Agreement", true, Consent: 90)],
            Chronicle = h with { ConsentB = 90, Strategy = h.Strategy! with { Members = h.Strategy.Members.Add(mandate) } }
        };
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var governments = world.Countries.ToDictionary(c => c.Id);
        var forces = world.Security!.Defense.ToDictionary(f => f.CountryId, f => f with { Governance = null });
        DisputeState Review(double support)
        {
            governments["IRN"] = governments["IRN"] with { GovernmentSupport = support };
            return CoalitionSettlement.Review(war, governments, forces, date, events);
        }
        Assert.Single(Review(38).Members());
        Assert.Empty(Review(24).Members());
    }

    [Fact]
    public void WorldWarLocalOccupationBelongsToTheLocalWinnerAndEndsOnSeparatePeace()
    {
        var day = Scenario.Start;
        var side = SuppliedLine();
        var line = new FieldFront(day, "Consolidation", 0, 10, .1, 1, 0, 0, side, side, [new(1, 0, 0, 0)], 0, 0, 0);
        var battle = new BattleState("local", "R", "D", day.AddDays(-40), 100, 40, 0, 80, [100],
            ClosedOn: day, LocalParties: new("C", "D"))
        { Line = line };
        var war = new DisputeState("w", "war", "A", "B", "", "", 0, 0, day.AddDays(-60), null, null, "", [battle],
            Partners: [new("C", "A", "A", day.AddDays(-42), "Agreement", true), new("D", "B", "B", day.AddDays(-42), "Treaty", false)]);
        var sim = new TerritorialControl(new Dictionary<string, string> { ["R"] = "D" },
            new Dictionary<string, DisputeDefinition> { ["w"] = new("w", "war", "A", "B", "", "", 0, 0, null, []) });
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var next = sim.Advance(new SecurityState([], [war]), day.AddDays(1), events);
        var held = Assert.Single(next.Occupations ?? []);
        Assert.Equal("C", held.Controller);
        Assert.Equal("D", held.Sovereign);
        var members = war.Partners!.Value;
        var peace = war with { Partners = members.SetItem(0, members[0] with { LeftOn = day.AddDays(2) }) };
        next = sim.Advance(next with { Disputes = [peace] }, day.AddDays(2), events);
        Assert.Equal(day.AddDays(32), Assert.Single(next.Occupations ?? []).WithdrawalOn);
        Assert.Empty(sim.Advance(next, day.AddDays(32), events).Occupations ?? []);
    }
}
