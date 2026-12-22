using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void CampaignConvoyUsesTheSameDetourForTimingAndInterception()
    {
        // The middle cell is the only connected passage between the coasts.
        var routes = new FormationRoutes(Scenario, new(
            [new("sea-a", "sea-b", true, true), new("sea-b", "sea-c", true, true)],
            SeaRegions: [new("sea-a", -10, 0, -11, -1, -9, 1),
                         new("sea-b", 0, 20, -1, 19, 1, 21),
                         new("sea-c", 10, 0, 9, -1, 11, 1)]));
        var distance = routes.SailingDistance("sea-a", "sea-c");
        Assert.Equal(2 * routes.Distance("sea-a", "sea-b"), distance, 6);
        Assert.True(distance > 2 * routes.Distance("sea-a", "sea-c"));
        Assert.InRange(routes.Distance("sea-b", new SeaPosition("sea-a", "sea-c", .5)), 0, .01);
        Assert.Equal(distance, routes.SailingDistance("sea-c", "sea-a"), 6);
        Assert.Equal(0, routes.Distance("sea-c", new SeaPosition("sea-a", "sea-c", 1)));
    }

    [Fact]
    public void CampaignAtlanticToPacificCannotCrossTheContinentalUnitedStates()
    {
        var routes = new FormationRoutes(Scenario, Scenario.Security!.FormationNetwork!);
        Assert.True(routes.SailingDistance("US-NY", "US-CA") > 1.6 * routes.Distance("US-NY", "US-CA"));
        Assert.InRange(routes.SailingDistance("US-NY", "US-CA"), 8000, 17000);
    }

    [Fact]
    public void CampaignConcentratedFireNeedsAmmunitionAndFiniteOpeningStocks()
    {
        var target = SuppliedLine();
        var battery = target with { Guns = 100 };
        double Risk(FieldForce attacker, int day, double hours = 10) =>
            CampaignModel.ConcentratedFire(attacker, target, day, .6, .2, hours);
        Assert.True(Risk(battery, 1) > Risk(battery, 12));
        Assert.InRange(Risk(battery, 1), 1, .035 * target.Engaged);
        Assert.Equal(0, Risk(battery with { Ammunition = .1 }, 1));
        Assert.Equal(0, Risk(battery with { Rest = 3 }, 1));
        Assert.Equal(0, Risk(battery, 1, 0));
        Assert.Equal(0, Risk(battery with { Guns = 0 }, 1));
        Assert.Equal(0, Risk(battery, 0));
    }

    [Fact]
    public void CampaignIslandEscortsRequireTwoLandedSeaBridgesAndNoOtherNavalEngagement()
    {
        var world = February.Value;
        var date = world.Date;
        var side = SuppliedLine();
        var line = new FieldFront(date, "Advance", 0, 20, 0, 1, .2, .5, side, side,
            [new ContactSector(.4, .4, .1, .1) { Hours = 8, EngagedA = 100, EngagedB = 100 }], 0, 0, 0)
            { IslandFront = true };
        var battle = new BattleState("beach", "FLK", "GBR", date, 0, 1, 0, 0, []) { Line = line };
        var war = new DisputeState("islands", "", "ARG", "GBR", "", "", 0, 0, date, null, null, "",
            [battle], Initiator: "ARG");
        var navies = world.Security!.Defense.ToDictionary(f => f.CountryId);
        DefenseState WithLift(string id, string mode, int days)
        {
            var f = navies[id];
            var unit = new ArmyFormation("deployed", "FLK", MilitaryBranch.Land, 1200,
                Mission: new("bridge", "FLK", false, new(mode, "home", 0, 1200, days) { LandingBattle = "beach" }));
            return f with { Composition = f.Composition! with { Formations = [.. ArmyFormations.For(f.Composition!), unit] } };
        }
        var attacker = WithLift("ARG", "port", 0);
        var defender = WithLift("GBR", "port", 0);
        DefenseState Force(string id) => id == "ARG" ? attacker : defender;
        var screen = ConflictRecoveryCalendar.IslandScreen(war, date, Force);
        Assert.NotNull(screen);
        Assert.Equal(2, screen.Engaged.Length);
        Assert.Null(ConflictRecoveryCalendar.IslandScreen(war with { Campaign = screen }, date, Force));
        Assert.Null(ConflictRecoveryCalendar.IslandScreen(war, date.AddDays(1), Force));
        Assert.Null(ConflictRecoveryCalendar.IslandScreen(war with
            { Battles = [battle with { Line = line with { Left = side with { Ships = 2 } } }] }, date, Force));
        defender = WithLift("GBR", "airport", 0);
        Assert.Null(ConflictRecoveryCalendar.IslandScreen(war, date, Force));
        defender = WithLift("GBR", "port", 3);
        Assert.Null(ConflictRecoveryCalendar.IslandScreen(war, date, Force));
    }
}
