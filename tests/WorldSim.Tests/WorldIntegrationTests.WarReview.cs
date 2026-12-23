using System.Collections.Immutable;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Theory]
    [InlineData(StrikeTarget.Port, false)]
    [InlineData(StrikeTarget.Airfield, false)]
    [InlineData(StrikeTarget.Pier, true)]
    public void CapturedBaseIsNoLongerAnEnemyTargetButLandingPiersRemainExposed(StrikeTarget target, bool valid)
    {
        var report = new AirContact("war", "KWT", target, "KW-JA", null, new(2000, 1, 1), .9, "radar");
        Assert.True(AirCampaignCalendar.ValidBase(report, "KWT"));
        Assert.Equal(valid, AirCampaignCalendar.ValidBase(report, "IRQ"));
    }

    [Fact]
    public void ExpeditionNeedsRangeAndScreenEvenWithManyPatrolBoats()
    {
        var world = February.Value;
        var navy = NavalCapabilities.Read(Scenario.Security!, world.Security!.Defense.Single(f => f.CountryId == "USA"), world.Date);
        var patrol = navy with { Patrol = 800, Replenishment = 0, Frigates = 0, Destroyers = 0, Cruisers = 0 };
        var coastal = OverseasCalendar.Projection.For(patrol, null, 1);
        Assert.True(coastal.Capacity(300, 0) > 0);
        Assert.Equal(0, coastal.Capacity(8500, 0));
        Assert.Equal(0, coastal.Capacity(300, -.5));
        var one = OverseasCalendar.Projection.For(navy, null, 1);
        var two = OverseasCalendar.Projection.For(navy, null, 2);
        Assert.True(one.Capacity(2000, 0) > two.Capacity(2000, 0));
        Assert.True(two.Capacity(2000, 0) > 0);
        Assert.Equal(0, (one with { Escort = 0 }).Capacity(2000, 0));
        Assert.True(one.Capacity(3000, 0) < one.Capacity(2000, 0));
    }

    [Fact]
    public void OccupationNeedsTroopsOnSiteAndLosesControlWithoutThem()
    {
        var world = February.Value;
        var area = Scenario.Countries.SelectMany(c => c.Regions).Single(r => r.Id == "MNP");
        var force = world.Security!.Defense.Single(f => f.CountryId == "IND");
        var line = new ArmyFormation("deployed", "IN-WB", MilitaryBranch.Land, 450,
            Mission: new("dispatch", area.Id, false, new OverseasLift("port", "quay", 0, 450, 0) { LandingBattle = "beach" }));
        int Here(ArmyFormation group) => OccupationSecurity.Present(force with
        { Composition = force.Composition! with { Formations = [group] } }, area.Id);
        Assert.Equal(450, Here(line));
        Assert.Equal(0, Here(line with { Mission = line.Mission! with { Lift = line.Mission.Lift! with { Returning = true } } }));
        Assert.True(OccupationSecurity.Required(area, .8) > OccupationSecurity.Required(area, .1));
        var loss = 0d;
        for (var i = 0; i < 40; i++) loss = OccupationSecurity.Erosion(loss, 0, 0);
        Assert.Equal(1, loss);
        Assert.True(OccupationSecurity.Erosion(.4, 1, .2) < .4);
        var groups = ImmutableArray.CreateBuilder<ArmyFormation>();
        groups.Add(line);
        var claim = new ConflictRecoveryCalendar.CrewClaim("war", "IND", MilitaryBranch.Land, 2, .2, area.Id,
            Cause: "occupation", Formation: line.Id);
        Assert.Equal(2, ConflictRecoveryCalendar.RemoveCrew(groups, claim));
        Assert.Equal(448, groups.Single().Personnel);
    }

    [Fact]
    public void NewMandateDoesNotInheritEarlierVictoriesAndIslandLossIsProportional()
    {
        var mandate = new WarObjective("Limited action", null, 40, 0)
        { StartDays = 480, StartWeakening = 10, StartControl = 70 };
        Assert.Equal(0, WarStrategyCalendar.LimitedProgress(480, 10, 70, mandate));
        Assert.Equal(6, WarStrategyCalendar.LimitedProgress(483, 10, 70, mandate));
        Assert.True(WarStrategyCalendar.Importance(.001, .001, 0, false, true) < .002);
        Assert.True(WarStrategyCalendar.Importance(.1, .2, .1, true, false) >
            WarStrategyCalendar.Importance(.1, .2, .1, false, false));
        Assert.Contains("US-DC", Scenario.CapitalRegions!);
        Assert.Contains("CZ-10", Scenario.CapitalRegions!);
    }

    [Fact]
    public void EmptyOccupiedRegionReturnsToTheSovereignDuringWar()
    {
        var world = February.Value;
        var war = CampaignAfterBattle(world.Date, true, 60);
        var region = Scenario.Countries.SelectMany(c => c.Regions).Single(r => r.Id == "KW-JA");
        var zone = new RegionalOccupation(region.Id, "KWT", "IRQ", war.Id, war.Id, "sector", world.Date);
        var sim = new TerritorialControl(new Dictionary<string, string> { [region.Id] = "KWT" },
            new Dictionary<string, DisputeDefinition>(), new Dictionary<string, RegionDefinition> { [region.Id] = region });
        var state = world.Security! with { Disputes = [war], Occupations = [zone], ContestedControl = null };
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        for (var day = 1; day <= 40; day++)
            state = sim.Advance(state, world.Date.AddDays(day), events);
        Assert.Empty(state.Occupations ?? []);
        var battle = war.Battles.Single() with { Line = null };
        double Control(SecurityState current, string side) => WarStrategyCalendar.CurrentControl(
            battle, war, current, world.Date.AddDays(40), side, "KWT");
        Assert.Equal(100, Control(state with { Occupations = [zone] }, "IRQ"));
        Assert.Equal(0, Control(state, "IRQ"));
        Assert.Equal(100, Control(state, "KWT"));
        Assert.Single(events, e => e.Type == "region_liberated");
    }

    [Fact]
    public void TradeRestrictionsIncludePartnersAndEndWithTheirDeparture()
    {
        var world = February.Value;
        var partner = new WarPartner("BRA", "IRQ", "IRQ", world.Date, "Agreement", true);
        var war = CampaignAfterBattle(world.Date, true, 60) with { Partners = [partner] };
        MaritimeTrade Trade(WarPartner p) => new(Scenario, world with
        {
            Security = world.Security! with { Disputes = [war with { Partners = [p] }] }
        }, world.Date, new Dictionary<string, Shipyard>(), _ => 1);
        var active = Trade(partner);
        Assert.Equal(0, active.Industry("BRA", "KWT", 1).Delivered);
        Assert.Equal(0, new MaritimeTrade(active).Industry("KWT", "BRA", 1).Delivered);
        Assert.True(active.Industry("BRA", "IRQ", 1).Delivered > 0);
        Assert.True(Trade(partner with { LeftOn = world.Date }).Industry("BRA", "KWT", 1).Delivered > 0);
    }
}
