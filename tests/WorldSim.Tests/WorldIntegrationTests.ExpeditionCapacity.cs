using System.Collections.Immutable;
using System.Text.Json;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void OverseasContestedQuayAndAlliedShoreBuildSeparateSupplyRoutes()
    {
        var world = February.Value;
        var calendar = new OverseasCalendar(Scenario);
        var main = new LandingSite("US-SC", true, null, 11);
        var other = new LandingSite("US-FL", false, null, 11);
        var today = Enumerable.Range(1, 90).Select(i => world.Date.AddDays(i)).First(date =>
            calendar.Conditions(main with { Harbour = false }, date, 0).Cargo > 0 &&
            calendar.Conditions(other, date, 0).Cargo > 0);
        var yesterday = today.AddDays(-1);
        var side = new FieldForce(900, 600, .8, .8, .8, .8, 0, .5, 0, 0, .5, .5, 0, 0, 0, 0, 2, 50, .5, 0, 0, 0, 0, 0, 0);
        BattleState Battle(string id, LandingSite site, FieldForce left) =>
            new(id, site.Region, "USA", yesterday, 0, 1, 0, 0, [0])
            { Line = new(yesterday, "Holding", 0, 10, 0, 0, 0, 0, left, side, [], 0, 0, 0) };
        var order = new ExpeditionCommand("B", new(other.Region), other, "second", 11);
        var campaign = new OverseasCampaign("one", "USA", ["A", "B"], [], [])
        {
            Theatre = new(main.Region),
            Site = main,
            LandingBattle = "first",
            Commands = [order]
        };
        OverseasCampaign Review(FieldForce partner) => calendar.Link(
            [new DisputeState("war", "", "A", "USA", "", "", 0, 0, yesterday, null, null, "",
                [Battle("first", main, side), Battle("second", other, partner)], Initiator: "A", Campaign: campaign)],
            world.Security!, today, ImmutableArray.CreateBuilder<WorldEvent>())[0].Campaign!;
        var result = Review(side);
        Assert.True(result.Site!.Harbour);
        Assert.Equal(12, result.Site.WorkDays);
        Assert.True(result.ForMember("B").Site!.Pier);
        Assert.False(Review(side with { Isolation = 1 }).ForMember("B").Site!.Pier);
    }

    [Fact]
    public void OverseasColumnsReuseBerthsOnceTheWholeLoadIsAfloat()
    {
        var ship = new OverseasLift("port", "berth", 50, 250, 22);
        ArmyFormation Unit(OverseasLift lift) => new("ship", "home", MilitaryBranch.Land, 200,
            Mission: new("joint", "shore", false, lift));
        Assert.False(OverseasCalendar.CanSail([Unit(ship with { Loaded = 249 })], 10));
        var columns = Enumerable.Range(0, 5).Select(i => Unit(ship) with { Id = i.ToString(System.Globalization.CultureInfo.InvariantCulture) }).ToArray();
        Assert.True(OverseasCalendar.CanSail(columns, 6));
        Assert.False(OverseasCalendar.CanSail(columns, 5));
        Assert.True(OverseasCalendar.CanSail([Unit(ship with { Remaining = 0 })], 1));
    }

    [Fact]
    public void OverseasAssaultNeedsLandingCraftBeforeChartersAndCountsReturningShips()
    {
        int Seats(int works, double escort = 1, double access = 0, int busy = 0) =>
            OverseasCalendar.AssaultLift(8, escort, 100000, 1, busy, works, access);
        var opening = Seats(0);
        Assert.True(opening > 0);
        Assert.Equal(opening, Seats(24, 0));
        Assert.InRange(Seats(6), opening + 1, Seats(12) - 1);
        Assert.Equal(opening - 1250, Seats(0, busy: 1250));
        Assert.Equal(0, Seats(0, busy: opening));
        Assert.Equal(0, Seats(12, access: -.5));
        Assert.Equal(0, OverseasCalendar.AssaultLift(0, 1, 100000, 1, 0, 24, 1));
        Assert.Equal(0, OverseasCalendar.AssaultLift(8, 1, 100000, 0, 0, 24, 1));
    }

    [Fact]
    public void FriendlyConvoysShareShippingWithoutReservingUnusedLandingCraft()
    {
        var pool = new OverseasCalendar.SealiftCapacity(8000, 100000, .8, 0, 0);
        Assert.Equal(86400, pool.Available);
        Assert.Equal(65000, pool.Book(65000, portTransfer: true));
        Assert.Equal(21400, pool.Available);
        Assert.Equal(0, pool.NavalUsed);
        Assert.Equal(18750, pool.FreeCharter, 6);
        Assert.Equal(0, pool.Book(1400, portTransfer: false));
        Assert.Equal(1400, pool.NavalUsed);
        Assert.Equal(15000, pool.Book(20000, portTransfer: true));
        Assert.Equal(6400, pool.NavalUsed);
        Assert.Equal(0, pool.FreeCharter);
        Assert.Equal(0, pool.Available);
        var naval = new OverseasCalendar.SealiftCapacity(6000, 0, 1, 1200, 0);
        Assert.Equal(0, naval.Book(4800, portTransfer: true));
        Assert.Equal(6000, naval.NavalUsed);
        Assert.Equal(0, naval.Available);
    }

    [Fact]
    public void CharterAllocationsSurviveReloadWithoutFreeingOlderNavalRotations()
    {
        var rotation = new ReturnLift("port", new(2000, 5, 1), 1100, 900, "departure");
        var old = JsonSerializer.Serialize(rotation);
        Assert.DoesNotContain(nameof(ReturnLift.CharteredSlots), old);
        var booked = rotation with { CharteredSlots = 1700 };
        var back = JsonSerializer.Deserialize<ReturnLift>(JsonSerializer.Serialize(booked))!;
        Assert.Equal(booked, back);
        var legacy = JsonSerializer.Deserialize<ReturnLift>(old)!;
        var day = new OverseasCalendar.SealiftCapacity(4000, 3000, 1,
            back.Seats + back.Freight + legacy.Seats + legacy.Freight, back.CharteredSlots + legacy.CharteredSlots);
        Assert.Equal(3000, day.Available);
        Assert.Equal(2300, day.NavalUsed);
        Assert.Equal(1300, day.FreeCharter);
        var closed = new OverseasCalendar.SealiftCapacity(4000, 3000, 0, 2000, 1700);
        Assert.Equal(0, closed.Available);
        Assert.Equal(0, closed.FreeCharter);
    }

    [Fact]
    public void OverseasSurveyedBeachesUseActualTonnageAndAllowDailyReinforcement()
    {
        int Room(int supported, int days = 0, double delivery = 1, double balance = 0) =>
            OverseasCalendar.ShoreCapacity(90000, days, delivery, balance, false, supported);
        Assert.True(Room(20000) > Room(3000));
        Assert.InRange(Room(20000), 1, Room(20000, 21) - 1);
        Assert.True(Room(20000, 21, .3) < Room(20000, 21));
        Assert.Equal(0, Room(20000, 21, 1, -.6));
        Assert.Equal(90000, Room(180000, 21));
        Assert.Equal(0, Room(0));
        Assert.True(OverseasCalendar.BeachWave(22000, 10000, 10000, 2000, 8, 0, 1) > 0);
        Assert.Equal(0, OverseasCalendar.BeachWave(22000, 10000, 10000, 2000, 8, 0, .3));
    }

    [Fact]
    public void OverseasSmallLandingCannotReserveADeepWaterPortThroughput()
    {
        var day = ShoreDay(0);
        var port = new CivilTerminal("test", "port", "port", "US-SC", 0, 0, new(0, 1, 1));
        var beach = port with { Id = "small", SmallLanding = true };
        Assert.InRange(day.Available(beach), 1, day.Available(port) - 1);
        foreach (var terminal in new[] { beach, port })
        {
            var capacity = day.Available(terminal);
            Assert.Equal(capacity, day.Load(terminal, int.MaxValue, "campaign"));
            Assert.Equal(0, day.Load(terminal, 10, "partner"));
        }
    }

    [Fact]
    public void OverseasAdvanceSupplyIsPaidOnceAndWaitsForItsOwnVoyageAndUnloading()
    {
        var day = ShoreDay(0);
        day.RegisterLanding("A", "operation", "US-SC", 100);
        var ship = new OverseasLift("port", "origin", 25, 125, 29)
        { VoyageDays = 29, LandingBattle = "front" };
        ArmyFormation Unit(OverseasLift lift) => new("column", "base", MilitaryBranch.Land, 100,
            Mission: new("operation", "US-SC", false, lift));
        Assert.Equal(0, CampaignFreight.AdvanceDays(Unit(ship with { Loaded = 124 })));
        Assert.Equal(0, CampaignFreight.AdvanceDays(Unit(ship with { Returning = true })));
        Assert.Equal(0, CampaignFreight.AdvanceDays(Unit(ship with { LandingBattle = null })));
        Assert.Equal(1, CampaignFreight.AdvanceDays(Unit(ship)));
        Assert.Equal(15, CampaignFreight.AdvanceDays(Unit(ship with { Remaining = 2 })));
        var queue = ImmutableArray.CreateBuilder<FreightShipment>();
        var demand = new FieldCargo(2, 1, 3, 1);
        var load = demand.Scale(3);
        var onboard = CampaignFreight.Dispatch(day, "A", [Unit(ship)],
            CampaignFreight.Voyage([Unit(ship)], 100), load, queue, demand);
        var follow = Assert.Single(queue);
        Assert.Equal(day.Date.AddDays(29), follow.Due);
        Assert.True(follow.Afloat(day.Date.AddDays(1)));
        Assert.Equal("origin", follow.Leg!.Terminal);
        Assert.Equal(load, onboard.Plus(follow.Cargo));
        Assert.Equal(0, CampaignFreight.Receive(ShoreDay(28), "A", queue, out _).Tons);
        var storm = ShoreDay(29);
        storm.RegisterLanding("A", "operation", "US-SC", 0);
        Assert.Equal(0, CampaignFreight.Receive(storm, "A", queue, out _).Tons);
        var calm = ShoreDay(30);
        calm.RegisterLanding("A", "operation", "US-SC", 100);
        Assert.Equal(demand, CampaignFreight.Receive(calm, "A", queue, out _));
        Assert.Empty(queue);
    }

    [Fact]
    public void OverseasBalanceSurvivesSavingAndUsesLocalControlWhenAvailable()
    {
        var operation = new OverseasCampaign("joint", "B", ["A"], [], []) { ExpeditionBalance = -.3 };
        var saved = JsonSerializer.Deserialize<OverseasCampaign>(JsonSerializer.Serialize(operation))!;
        Assert.Equal(-.3, saved.SeaBalance);
        Assert.Equal(.2, (saved with { Theatre = new("shore") { SeaBalance = .2 } }).SeaBalance);
    }

    [Fact]
    public void WarEffortBorderRaidEscalatesWithWiderMandateOrSeriousLosses()
    {
        WarMandate Side(string id, string goal) => DelegateFor(id, id) with
        { Entry = new(800000, 100, 100, 100, null, 0, 0), Primary = new(goal, null, 80, 0) };
        var a = Side("A", "Weaken opponent");
        var b = Side("B", "Defend territory");
        var council = new WarStrategy(Scenario.Start, [a, b], [], Character: WarCharacter.Border);
        Assert.Equal("Limited war", WarEffort.Classify(council, 60, 1, false));
        Assert.Equal("Major war", WarEffort.Classify(council, 60, 2, false));
        Assert.Equal("Major war", WarEffort.Classify(council with { Members = [a, b with { Threat = .5 }] }, 60, 1, false));
        Assert.Equal("Major war", WarEffort.Classify(council with { Members = [a with { Wounded = 9000 }, b] }, 60, 1, false));
        Assert.Equal("Major war", WarEffort.Classify(council with { Character = WarCharacter.Intervention }, 60, 1, false));
    }
}
