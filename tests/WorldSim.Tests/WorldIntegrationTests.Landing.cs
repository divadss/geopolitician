using System.Collections.Immutable;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void OverseasCoastalGeographySeparatesOceanShoreFromBerthsAndInlandWater()
    {
        var grid = Scenario.Security!.FormationNetwork!;
        var shores = grid.LandingCoasts!;
        Assert.True(shores.Count > 1300);
        Assert.Contains("US-SC", grid.LandingRegions());
        Assert.DoesNotContain("US-SC", grid.OceanPorts());
        Assert.DoesNotContain("US-MI", grid.LandingRegions());
        Assert.DoesNotContain("KZ-MAN", grid.LandingRegions());
        Assert.DoesNotContain("RU-DA", grid.LandingRegions());
        Assert.DoesNotContain(Scenario.Countries.Single(c => c.Id == "CZE").Regions, r => shores.ContainsKey(r.Id));
        Assert.True(shores["RU-PRI"].Steep > shores["US-FL"].Steep);
        var calendar = new OverseasCalendar(Scenario);
        var date = Scenario.Start;
        var site = new LandingSite("US-SC", false, null);
        var sequence = Enumerable.Range(0, 60).Select(i => calendar.Conditions(site, date.AddDays(i), 0)).ToArray();
        Assert.True(sequence.Max(d => d.Waves) > sequence.Min(d => d.Waves) + 1);
        Assert.Equal(sequence[8], new OverseasCalendar(Scenario).Conditions(site, date.AddDays(8), 0));
    }

    [Fact]
    public void OverseasPierRequiresSuppliedWorkAndSurfRestrictsLandingAndCargo()
    {
        var site = new LandingSite("coast", false, null);
        var coast = new LandingCoast(200, 0, 0, .2);
        var calm = OverseasCalendar.Handling(coast, 0, site, .5, 0);
        var cliff = OverseasCalendar.Handling(coast with { Steep = 1 }, .8, site, .5, 0);
        var shelf = OverseasCalendar.Handling(coast with { Shoal = 1 }, 0, site, .5, 0);
        var rough = OverseasCalendar.Handling(coast, 0, site, 4, 0);
        var port = OverseasCalendar.Handling(coast, 0, site with { Harbour = true }, .5, 0);
        Assert.True(calm.People > cliff.People && calm.Exposure < cliff.Exposure);
        Assert.True(shelf.Cargo < calm.Cargo && calm.Cargo < port.Cargo);
        Assert.True(calm.People < port.People);
        Assert.Equal(0, rough.People);
        Assert.Equal(0, rough.Cargo);
        Assert.Equal(site, OverseasCalendar.Develop(site, calm, false, 0));
        Assert.Equal(site, OverseasCalendar.Develop(site, rough, true, 0));
        for (var i = 0; i < 11; i++) site = OverseasCalendar.Develop(site, calm, true, 0);
        Assert.False(site.Pier);
        site = OverseasCalendar.Develop(site, calm, true, 0);
        Assert.True(site.Pier);
        var improved = OverseasCalendar.Handling(coast, 0, site, .5, 0);
        Assert.True(improved.People > calm.People && improved.Cargo > calm.Cargo && improved.Delivery > calm.Delivery);
        Assert.False(OverseasCalendar.Develop(site, rough, true, -.6).Pier);
        var beach = OverseasCalendar.LandingCost(calm, false, 0, true);
        Assert.True(OverseasCalendar.LandingCost(port, true, 0, false) < beach);
        Assert.True(OverseasCalendar.LandingCost(port, true, 20000, false) > beach);
    }

    [Fact]
    public void OverseasLandingSharesBerthsDelaysHeavyEquipmentAndExposesOnlyNewArrivals()
    {
        var world = February.Value;
        MovementDay Day(int offset) => new(Scenario, world.Security!, world.Countries.ToDictionary(c => c.Id),
            world.Date.AddDays(offset), null, null);
        var site = new LandingSite("US-SC", false, null);
        var conditions = new OverseasCalendar.Surf(1, .6, 250, 50, .5, .9);
        var day = Day(0);
        Assert.Equal(200, day.Unload(site.Region, false, 200, conditions.People));
        Assert.Equal(50, day.Unload(site.Region, false, 200, conditions.People));
        var lift = new OverseasLift("port", "origin", 100, 300, 0) { LandingBattle = "test" };
        var first = OverseasCalendar.UnloadCargo(lift, site, conditions, day);
        var second = OverseasCalendar.UnloadCargo(lift, site, conditions, day);
        Assert.Equal(50, first.Landing!.CargoPending);
        Assert.Equal(100, second.Landing!.CargoPending);
        Assert.True(first.Arrived && !first.Equipped);
        var unit = new ArmyFormation("column", "origin", MilitaryBranch.Land, 200,
            Mission: new("war", site.Region, false, first));
        Assert.Equal(0, FieldOperations.EquipmentShare([unit], 200));
        Assert.Equal(.5, CampaignFreight.ShoreDelivery([unit]));
        Assert.True(ConflictRecoveryCalendar.LandingExposure([unit], "test", world.Date, 200) > 1);
        Assert.Equal(1, ConflictRecoveryCalendar.LandingExposure([unit], "other", world.Date, 200));
        Assert.Equal(1, ConflictRecoveryCalendar.LandingExposure([unit], "test", world.Date.AddDays(3), 200));
        Assert.True(OverseasCalendar.UnloadCargo(first, site, conditions, Day(1)).Equipped);
    }

    [Fact]
    public void OverseasAssaultCanReachANonPortAndMarchOnlyAfterSecuringTheBeach()
    {
        const string shore = "US-SC";
        var network = Scenario.Security!.FormationNetwork!;
        var scenario = Scenario with
        {
            EventSeed = 17,
            Security = Scenario.Security with
            {
                FormationNetwork = network with
                {
                    LandingCoasts = ImmutableDictionary<string, LandingCoast>.Empty.Add(shore, network.LandingCoasts![shore])
                }
            }
        };
        Assert.DoesNotContain(scenario.CivilTransport!.Terminals, t => t.RegionId == shore && t.Mode == "port");
        var engine = new WorldEngine(scenario);
        var world = engine.Declare(engine.Create(), "RUS", "USA", null);
        DisputeState War() => WorldEngine.Pair(scenario, world.Security!, "RUS", "USA")!;
        var initial = War();
        var joined = initial with { Partners = [new("CHN", "RUS", "RUS", world.Date, "Diplomatic agreement", true)] };
        world = world with
        {
            Security = IntelligenceCalendar.OnDeclaration(world.Security! with
            { Disputes = world.Security.Disputes.Replace(initial, joined) }, world.Date)
        };
        for (var i = 0; i < 180; i++)
        {
            world = engine.Advance(world, true);
            var war = War();
            if (war.Campaign is not { LandingBattle: { } key, Site: { } site } campaign) continue;
            var state = world.Security!;
            var force = state.Defense.Single(f => f.CountryId == "RUS");
            var roster = ArmyFormations.For(force.Composition!);
            if (roster.Where(g => g.Mission?.Lift is { Equipped: true } l && l.LandingBattle == key)
                .Sum(g => g.Personnel) < 500) continue;
            Assert.Equal(shore, site.Region);
            Assert.False(site.Harbour);
            Assert.NotNull(site.PortObjective);
            Assert.Contains(roster, g => g.Mission?.Lift is { Landing: not null, ReceivingTerminal: null });
            Assert.True(engine.CanRestore(world));
            var battle = war.Battles.Single(b => b.Id == key);
            var secured = war with
            {
                Battles = war.Battles.Replace(battle, battle with
                { Score = war.SideA == "RUS" ? 100 : -100, ClosedOn = world.Date })
            };
            var calendar = new OverseasCalendar(scenario);
            var events = ImmutableArray.CreateBuilder<WorldEvent>();
            var date = world.Date.AddDays(1);
            Assert.Same(secured, calendar.PortAdvance(secured, state, date, events, []));
            var held = state with { Occupations = [new(shore, "USA", "RUS", war.Id, war.ActiveWarId ?? war.Id, key, world.Date)] };
            var advance = calendar.PortAdvance(secured, held, date, events, []);
            var port = Assert.Single(advance.Battles, b => b.Id == advance.Campaign!.PortBattle);
            Assert.Equal(site.PortObjective, port.RegionId);
            Assert.Equal("USA", port.Administrator);
            Assert.Equal(0, port.Score);
            var administration = new RegionalOccupation(port.RegionId, "USA", "RUS", war.Id,
                war.ActiveWarId ?? war.Id, port.Id, date);
            bool CanUse(RegionalOccupation zone, int elapsed)
            {
                var control = held with { Occupations = [.. held.Occupations!.Value, zone] };
                var later = new MovementDay(scenario, control, world.Countries.ToDictionary(c => c.Id),
                    date.AddDays(elapsed), null, null);
                return calendar.Gateways("RUS", new("rear", shore, "RUS", .1, true, true), later)
                    .Any(g => g.Terminal.RegionId == port.RegionId && g.Terminal.Mode == "port");
            }
            Assert.False(CanUse(administration, 6));
            Assert.True(CanUse(administration, 7));
            Assert.False(CanUse(administration with { Disrupted = true }, 7));
            var day = new MovementDay(scenario, held, world.Countries.ToDictionary(c => c.Id), date, null, null);
            day.BeginMarches(world.Regions);
            var next = calendar.Move(force, [advance.Campaign!], day,
                scenario.Security.Defense.Single(d => d.CountryId == "RUS").Logistics, true, date, events,
                [new(port.Id, port.RegionId, "RUS", .2, true, true, Opponent: "USA")]);
            var moved = ArmyFormations.For(next.Composition!);
            Assert.Equal(roster.Sum(g => g.Personnel), moved.Sum(g => g.Personnel));
            Assert.Contains(moved, g => g.Mission?.Lift is { Arrived: false, Onward: { Length: > 0 } road } l &&
                l.LandingBattle == port.Id && road[0] == shore);
            Assert.Contains(moved, g => g.Mission?.Lift?.LandingBattle == campaign.LandingBattle);
            return;
        }
        Assert.Fail("The non-port coast did not receive an equipped landing party.");
    }
}
