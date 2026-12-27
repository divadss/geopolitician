using System.Collections.Immutable;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    private static ArmyFormation BridgeGroup(string mode, string region, int days, int people = 1000)
    {
        var key = mode == "airport" ? "air/" : "sea/";
        var lift = new OverseasLift(mode, "departure", 0, people, 0)
        { VoyageDays = days, LandingBattle = region };
        return new ArmyFormation(key + region, "origin", MilitaryBranch.Land, people,
            Mission: new(key + region, region, true, lift));
    }

    [Fact]
    public void ExpeditionReviewUtilityAircraftCannotAllFlyAsStrategicTransports()
    {
        var force = February.Value.Security!.Defense.Single(f => f.CountryId == "IND");
        var support = AirSupport.For(force, Scenario.Start, 50, 100, 0) with
        { Refuelling = 0, Strategic = false };
        static int Seats(int n, AirSupport air, double fuel) => TransportFleet.Estimate(n, air, fuel).Seats;
        var tactical = Seats(100, support, 1);
        Assert.InRange(tactical, 1, 1440);
        Assert.True(Seats(100, support with { Strategic = true }, 1) > tactical);
        Assert.True(Seats(100, support with { Refuelling = 80 }, 1) < tactical);
        Assert.True(Seats(100, support, .5) < tactical);
        Assert.Equal(0, Seats(100, support, 0));
        Assert.Equal(0, Seats(0, support, 1));
    }

    [Fact]
    public void ExpeditionReviewSharedTransportDependsOnTurnaroundAndEquipment()
    {
        var light = BridgeTransport.Load(GroundMobility.Infantry, 4, 0);
        var heavy = BridgeTransport.Load(GroundMobility.Mechanized, 4, 0);
        Assert.True(heavy > light);
        Assert.Equal(light, BridgeTransport.Load(GroundMobility.Infantry, 10, 6));
        var transport = new BridgeTransport(500, 3000);
        var opening = transport.Room(true, light);
        Assert.True(transport.Room(true, heavy) < opening);
        Assert.True(transport.Room(true, BridgeTransport.Load(null, 9, 0)) < opening);
        var sealift = transport.Room(false, heavy);
        transport.Reserve(BridgeGroup("airport", "one", 4));
        Assert.Equal(opening - 1000, transport.Room(true, light));
        Assert.Equal(sealift, transport.Room(false, heavy));
        transport.Book(true, 500);
        Assert.Equal(0, transport.Room(true, light));
    }

    [Fact]
    public void ExpeditionReviewMixedDepotNeverBorrowsAClosedAirRouteFromItsSeaConvoy()
    {
        var day = ShoreDay(0);
        var air = BridgeGroup("airport", "coast", 2);
        var sea = BridgeGroup("port", "coast", 8);
        ArmyFormation[] groups = [air, sea];
        var capacity = new BridgeTransport(0, 1000);
        foreach (var g in groups) capacity.Reserve(g);
        capacity.Limit(new() { ["coast"] = 40 }, new() { ["coast"] = 2000 }, groups.ToLookup(g => g.Mission!.RegionId));
        day.Bridges["IND"] = capacity;
        var pending = ImmutableArray.CreateBuilder<FreightShipment>();
        var incoming = CampaignFreight.Dispatch(day, "IND", groups, (0, 5, 0), new(10, 10, 10, 10), pending);
        Assert.Equal(0, incoming.Tons);
        var shipment = Assert.Single(pending);
        Assert.True(shipment.Sea);
        Assert.Equal(day.Date.AddDays(8), shipment.Due);
        Assert.Equal(20, shipment.Cargo.Tons);
        Assert.Equal(40, capacity.Unshipped + shipment.Cargo.Tons);
    }

    [Fact]
    public void ExpeditionReviewAClosedRoadStopsOnlyItsOwnColumnsReplacementCargo()
    {
        foreach (var mode in new[] { "port", "airport" })
        {
            var clear = BridgeGroup(mode, "coast", 8);
            var cut = BridgeGroup(mode, "coast", 9) with { Id = "detour" };
            ArmyFormation[] groups = [clear, cut];
            var expected = new BridgeTransport(2000, 2000);
            expected.Reserve(clear);
            for (int i = 0; i < 3; i++)
            {
                var day = ShoreDay(i);
                var transport = new BridgeTransport(2000, 2000);
                day.Bridges["IND"] = transport;
                transport.Reserve(clear, i == 1 ? null : clear.Mission!.Lift);
                transport.Reserve(cut, i == 2 ? cut.Mission!.Lift : null);
                transport.Limit(new() { ["coast"] = 40 }, new() { ["coast"] = 2000 },
                    groups.ToLookup(g => g.Mission!.RegionId));
                var pending = ImmutableArray.CreateBuilder<FreightShipment>();
                var incoming = CampaignFreight.Dispatch(day, "IND", groups, (0, 8, 0), new(10, 10, 10, 10), pending);
                Assert.Equal(0, incoming.Tons);
                Assert.Equal(40, transport.Unshipped + pending.Sum(s => s.Cargo.Tons), 8);
                if (i == 0)
                {
                    Assert.Equal(expected.AirReserved, transport.AirReserved);
                    Assert.Equal(expected.SeaReserved, transport.SeaReserved);
                    var cargo = Assert.Single(pending);
                    Assert.Equal(20, cargo.Cargo.Tons);
                    Assert.Equal(day.Date.AddDays(8), cargo.Due);
                }
                else if (i == 1)
                {
                    Assert.Empty(pending);
                    Assert.Equal(0, transport.AirReserved + transport.SeaReserved);
                }
                else
                {
                    Assert.Equal(0, transport.Unshipped);
                    Assert.Equal([day.Date.AddDays(8), day.Date.AddDays(9)], pending.Select(s => s.Due).ToArray());
                }
            }
        }
    }

    [Fact]
    public void ExpeditionReviewForeignFrontsShareOneSupplyFleetEvenAfterArrival()
    {
        var one = BridgeGroup("port", "one", 4);
        var two = BridgeGroup("port", "two", 9);
        ArmyFormation[] groups = [one, two];
        var capacity = new BridgeTransport(0, 280);
        foreach (var g in groups) capacity.Reserve(g);
        capacity.Limit(new() { ["one"] = 20, ["two"] = 20 }, new() { ["one"] = 1000, ["two"] = 1000 },
            groups.ToLookup(g => g.Mission!.RegionId));
        Assert.Equal(.5, capacity.Share(one), 8);
        Assert.Equal(.5, capacity.Share(two), 8);
        Assert.Equal(1, capacity.Share(one with { Mission = new("local", "one", true) }));
    }

    [Theory]
    [InlineData(0, 22, 45, true)]
    [InlineData(0, 29, 49, true, 95)]
    [InlineData(0, 29, 49, false, 95, 60)]
    [InlineData(8, 22, 45, false)]
    [InlineData(0, 10, 45, false)]
    [InlineData(0, 22, 15, false)]
    public void ExpeditionReviewLocalDefenceOutlastsAnUnpopularCabinetOnlyWithSupport(
        int elapsed, int popularity, int support, bool remains, int weariness = 0, int exhaustion = 10)
    {
        var world = February.Value;
        var date = world.Date;
        var initial = CampaignAfterBattle(date, false, 150);
        var h = initial.Chronicle!;
        var mandate = DelegateFor("IRN", "IRQ") with
        { Support = support, Exhaustion = exhaustion, Willingness = 90, EconomicStrain = 10 };
        var battle = initial.Battles.Single();
        var war = initial with
        {
            Partners = [new("IRN", "IRQ", "IRQ", initial.WarSince!.Value, "Agreement", true, Consent: 90)],
            Battles = [battle with
            {
                Administrator = "IRN", ClosedOn = null, Score = -5, LocalParties = new("IRN", "KWT"),
                Line = battle.Line! with { On = date.AddDays(-elapsed), Sectors = [new(1, 1, 0, 0) { Hours = 4 }] }
            }],
            Chronicle = h with { ConsentB = 90, Strategy = h.Strategy! with { Members = h.Strategy.Members.Add(mandate) } }
        };
        var countries = world.Countries.ToDictionary(c => c.Id);
        countries["IRN"] = countries["IRN"] with { GovernmentSupport = popularity };
        var forces = world.Security!.Defense.ToDictionary(f => f.CountryId, f => f with { Governance = null, Service = null });
        forces["IRN"] = forces["IRN"] with
        {
            Service = new(0, 0, 0, 0, 0, 0, 0, 0, weariness, 0, "Active", 0, 0, 30, 0, 0, 0, 1)
        };
        var next = CoalitionSettlement.Review(war, countries, forces, date, ImmutableArray.CreateBuilder<WorldEvent>());
        Assert.Equal(remains, next.Members().Any(p => p.CountryId == "IRN"));
    }
}
