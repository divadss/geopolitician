using System.Collections.Immutable;
using System.Text.Json;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    private static MovementDay ShoreDay(int offset, double damage = 0)
    {
        var world = February.Value;
        return new(Scenario, world.Security!, world.Countries.ToDictionary(c => c.Id),
            world.Date.AddDays(offset), null, new Dictionary<string, double> { ["US-SC"] = damage });
    }

    [Theory]
    [InlineData(2, 1429, 4378)]
    [InlineData(9, 9008, 5736)]
    [InlineData(21, 12808, 6891)]
    public void OverseasLargeShoreFollowsTheOrderOfMagnitudeOfTwoNormandyBeaches(int days, int omaha, int utah)
    {
        // Ruppenthal, vol. I, ch. X, table 7. Only the calm reference
        // profile is calibrated here, not the actual weather or the terrain.
        var site = new LandingSite("coast", false, null, days);
        var profile = OverseasCalendar.Handling(new(100, 0, 0, 0), 0, site, .5, 0);
        var tonnes = (omaha + utah) * .5 * 1.0160469088;
        Assert.InRange(profile.SupplyTons!.Value, .9 * tonnes, 1.1 * tonnes);
    }

    [Fact]
    public void OverseasReinforcementsRespectDailyDemandAndShareBeachCapacity()
    {
        var site = new LandingSite("US-SC", false, null, 18);
        var coast = new LandingCoast(100, 0, 0, 0);
        var normal = OverseasCalendar.Handling(coast, 0, site, 1, 0);
        var storm = OverseasCalendar.Handling(coast, 0, site, 5, 0);
        var port = OverseasCalendar.Handling(coast, 0, site with { Harbour = true }, 1, 0);
        var isolated = OverseasCalendar.Handling(coast with { Km = 12, Shoal = .8 }, .5, site, 1, 0);
        var heavy = new RegionalDeploymentSupply(site.Region, 1000, 1, 0, null)
        {
            Warehouse = CampaignModel.Consume(default, default, default, CampaignModel.Consumption(1000, 1, 1, 0),
                default, default, 0)
        };
        var baseline = OverseasCalendar.Supported(normal, 1, 1, null);
        Assert.True(baseline > OverseasCalendar.Supported(normal, 1, 1, heavy));
        Assert.True(baseline > OverseasCalendar.Supported(isolated, 1, 1, null));
        Assert.Equal(baseline / 2, OverseasCalendar.Supported(normal, 1, 2, null));
        Assert.Equal(baseline / 2, OverseasCalendar.Supported(normal, .5, 1, null));
        Assert.Equal(int.MaxValue, OverseasCalendar.Supported(port, 1, 1, null));
        Assert.Equal(0d, storm.SupplyTons);
        Assert.Equal(baseline, OverseasCalendar.Supported(storm, 1, 1, null));
    }

    [Fact]
    public void OverseasCoalitionQueuesOldestDueFirstWithoutLosingAnyCommodity()
    {
        var today = ShoreDay(0, .5);
        var later = ShoreDay(1);
        const string coast = "US-SC";
        today.RegisterLanding("A", "operation", coast, 20);
        today.RegisterLanding("B", "ally", coast, 20);
        var queue = ImmutableArray.CreateBuilder<FreightShipment>();
        queue.Add(new(today.Date, new(0, 0, 0, 10)) { Shore = coast });
        queue.Add(new(today.Date.AddDays(-1), new(1, 3, 1, 0)) { Shore = coast });
        queue.Add(new(later.Date, new(0, 0, 4, 0)) { Shore = coast });
        Assert.Equal(2, today.UnloadSupplies("B", coast, 2));
        var first = CampaignFreight.Receive(today, "A", queue, out var unloaded);
        Assert.Equal(8, unloaded);
        Assert.Equal(new FieldCargo(1, 3, 1, 3), first);
        Assert.Equal(today.Date, queue[0].Due);
        Assert.Equal(7, queue[0].Cargo.Tons);
        Assert.Equal(0, today.UnloadSupplies("A", coast, 10));
        var saved = JsonSerializer.Deserialize<ImmutableArray<FreightShipment>>(
            JsonSerializer.Serialize(queue.ToImmutable())).ToBuilder();
        Assert.Equal(coast, saved[0].Shore);
        Assert.Equal(0, CampaignFreight.Receive(later, "A", saved, out _).Tons);
        later.RegisterLanding("A", "operation", coast, 0);
        Assert.Equal(0, CampaignFreight.Receive(later, "A", saved, out _).Tons);
        var reopened = ShoreDay(2);
        reopened.RegisterLanding("A", "operation", coast, null);
        Assert.Equal(new FieldCargo(1, 3, 5, 10), first.Plus(CampaignFreight.Receive(reopened, "A", saved, out _)));
        Assert.Empty(saved);
    }

    [Fact]
    public void OverseasSupplyChargesOnceAndReleasesPaidFreightEvenWithoutFreshFunding()
    {
        const string coast = "US-SC";
        var army = February.Value.Security!.Defense.Single(f => f.CountryId == "CHN");
        var ship = new OverseasLift("port", "base", 0, 1000, 0)
        {
            LandingBattle = "attack",
            VoyageDays = 1,
            Landing = new(ShoreDay(0).Date, 0, 0, 1)
        };
        var unit = new ArmyFormation("deployed", "base", MilitaryBranch.Land, 1000,
            Mission: new("war", coast, false, ship));
        var force = army with { Composition = army.Composition! with { Formations = [unit] } };
        RegionalWarehouse Run(int offset, double tons, RegionalWarehouse? prior, double budget, out double spent)
        {
            var day = ShoreDay(offset);
            day.RegisterLanding("CHN", "war", coast, tons);
            var old = new Dictionary<string, RegionalDeploymentSupply>();
            if (prior != null) old[coast] = new(coast, 1000, 1, 0, null) { Warehouse = prior };
            return CampaignFreight.Supply(force, new() { [coast] = 1000 }, new[] { unit }.ToLookup(g => g.Mission!.RegionId),
                old, [], day, budget, _ => 1, out spent)[coast];
        }
        var departure = Run(0, 0, null, 100000, out var paid);
        var shipment = Assert.Single(departure.OnRoute);
        Assert.True(shipment.Cargo.Tons > 2);
        Assert.Equal(shipment.Cargo.Tons, paid * CampaignFreight.StandardLoad, 8);
        var storm = Run(1, 0, departure, 100000, out var repeated);
        Assert.Equal(0, repeated, 8);
        Assert.Equal(shipment, Assert.Single(storm.OnRoute));
        var partial = Run(2, 2, storm, 0, out var extra);
        Assert.Equal(0, extra);
        Assert.Equal(2, partial.ShoreTons, 8);
        Assert.Equal(shipment.Cargo.Tons, partial.Incoming.Tons + Assert.Single(partial.OnRoute).Cargo.Tons, 8);
        var final = Run(3, 100, partial, 0, out extra);
        Assert.Equal(0, extra);
        Assert.Equal(shipment.Cargo.Tons, final.Incoming.Tons + partial.Incoming.Tons, 8);
        Assert.Empty(final.OnRoute);
    }

    [Fact]
    public void OverseasMixedConvoysWaitForTheirOwnArrivalAndWeatherOnlyAtTheBeach()
    {
        var first = ShoreDay(0);
        const string coast = "US-SC";
        first.RegisterLanding("A", "war", coast, 100);
        var sea = new OverseasLift("port", "base", 0, 100, 0) { VoyageDays = 2, LandingBattle = "attack" };
        var air = sea with { Mode = "airport", VoyageDays = 1 };
        ArmyFormation Unit(string name, OverseasLift lift) => new(name, "base", MilitaryBranch.Land, 100,
            Mission: new("war", "inland", false, lift));
        ArmyFormation[] units = [Unit("sea", sea), Unit("air", air), Unit("aboard", sea with { Remaining = 2 })];
        var pending = ImmutableArray.CreateBuilder<FreightShipment>();
        var load = new FieldCargo(3, 3, 3, 3);
        var received = CampaignFreight.Dispatch(first, "A", units, CampaignFreight.Voyage(units, 300), load, pending);
        Assert.Equal(4, received.Tons, 8);
        Assert.Equal(0, CampaignFreight.Receive(first, "A", pending, out _).Tons);
        received = received.Plus(CampaignFreight.Receive(ShoreDay(1), "A", pending, out var beach));
        Assert.Equal(0, beach);
        Assert.Equal(8, received.Tons, 8);
        Assert.Equal(coast, Assert.Single(pending).Shore);
        var storm = ShoreDay(2);
        storm.RegisterLanding("A", "war", coast, 0);
        Assert.Equal(0, CampaignFreight.Receive(storm, "A", pending, out _).Tons);
        var calm = ShoreDay(3);
        calm.RegisterLanding("A", "war", coast, 10);
        Assert.Equal(load, received.Plus(CampaignFreight.Receive(calm, "A", pending, out _)));
        Assert.Empty(pending);
    }
}
