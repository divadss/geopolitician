using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void HardwareMixMatchesEveryOpeningInventoryAndCrew()
    {
        var world = new WorldEngine(Scenario).Create();
        var rules = Scenario.Security!;
        foreach (var country in Scenario.Countries)
        {
            var id = country.Id;
            var e = rules.EquipmentEstimates![id];
            var g = Assert.IsType<GroundMix>(e.Ground);
            var fleet = Assert.IsType<FleetMix>(e.Fleet);
            var state = world.Security!.Defense.FirstOrDefault(x => x.CountryId == id);
            var groups = EquipmentRoster.DetailedAt(rules, id, world.Date, state).SelectMany(x => x.Groups ?? []).ToArray();
            int Count(EquipmentType t) => groups.Where(x => x.Type == t).Sum(x => x.Count);
            Assert.Equal(g, new GroundMix(Count(EquipmentType.MainBattleTanks), Count(EquipmentType.LightTanks),
                Count(EquipmentType.InfantryFightingVehicles), Count(EquipmentType.ArmoredPersonnelCarriers),
                Count(EquipmentType.ArmoredReconnaissanceVehicles), Count(EquipmentType.TowedArtillery),
                Count(EquipmentType.SelfPropelledArtillery), Count(EquipmentType.RocketArtillery)));
            Assert.Equal(e.Warships, Count(EquipmentType.SurfaceCombatants) + Count(EquipmentType.AircraftCarriers));
            Assert.Equal(e.SurfaceFleet, e.Warships + Count(EquipmentType.PatrolAndSupportShips));
            Assert.Equal(e.Submarines, Count(EquipmentType.Submarines));
            if (e.SurfaceFleet + e.Submarines == 0) continue;
            Assert.NotNull(state);
            var f = Assert.IsType<FleetReadiness>(FleetReadiness.At(rules, state, world.Date));
            Assert.Equal(fleet, new FleetMix(f.Corvettes, f.Frigates, f.Destroyers, f.Cruisers, f.Patrol,
                f.Replenishment, f.Sweepers, f.Landing, f.Auxiliary, f.Diesel, f.NuclearAttack, f.Strategic,
                f.CoastalSubs, f.DeckCapacity, fleet.NuclearCarriers));
        }
    }

    [Fact]
    public void HardwareMixFollowsStockAcrossBordersAndKeepsRolesSeparate()
    {
        var rules = Scenario.Security!;
        var stocks = rules.EquipmentEstimates!.ToDictionary();
        stocks["CZE"] = stocks["USA"];
        stocks["USA"] = stocks["CZE"] with { Fleet = null };
        var changed = rules with { EquipmentEstimates = stocks };
        Assert.Equal(.75, CarrierCapability.For(changed, "CZE", 40).NuclearShare);
        Assert.Equal(0, CarrierCapability.For(changed, "USA", 90).NuclearShare);
        var survivors = stocks["CZE"].Fleet!.Available(58, 57, 25);
        Assert.Equal(58, survivors.Corvettes + survivors.Destroyers + survivors.Frigates + survivors.Cruisers);
        Assert.Equal(57, survivors.Landing + survivors.Auxiliary + survivors.Sweepers + survivors.Patrol + survivors.Replenishment);
        Assert.Equal((0, 0, 19, 6), (survivors.CoastalSubs, survivors.Diesel, survivors.NuclearAttack, survivors.Strategic));
        var patrol = stocks["TON"].Fleet!.Available(0, 3, 0);
        Assert.Equal(3, patrol.Patrol);
        Assert.Equal(0, patrol.Replenishment + patrol.Landing + patrol.Sweepers + patrol.Auxiliary);
    }

    [Fact]
    public void HardwareMixLandingShipsProvideLiftWithoutCreatingEscorts()
    {
        var world = new WorldEngine(Scenario).Create();
        var usa = world.Security!.Defense.Single(d => d.CountryId == "USA");
        var fleet = NavalCapabilities.Read(Scenario.Security!, usa, world.Date);
        var refit = fleet with { Auxiliary = fleet.Auxiliary + fleet.Landing, Landing = 0 };
        var first = OverseasCalendar.Projection.For(fleet, null, 1);
        var second = OverseasCalendar.Projection.For(refit, null, 1);
        Assert.True(first.Tons > second.Tons);
        Assert.Equal(first.Escort, second.Escort);
        Assert.Equal(fleet.Surface(true), refit.Surface(true));
        Assert.Equal(fleet.Surface(false), refit.Surface(false));
    }

    [Fact]
    public void HardwareMixSupportReflectsMechanisationAtEqualHeadcount()
    {
        var stock = Scenario.Security!.EquipmentEstimates!;
        var heavy = FieldOperations.SupportPool(50000, stock["CZE"]);
        var light = FieldOperations.SupportPool(50000, stock["NPL"]);
        Assert.True(heavy.Recovery > light.Recovery);
        Assert.True(heavy.Engineers > light.Engineers);
        Assert.True(heavy.Trucks > light.Trucks);
        Assert.True(heavy.MobileDefence > light.MobileDefence);
        Assert.Equal(0, FieldOperations.SupportPool(50000, stock["ISL"]).Recovery);
    }
}
