using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Theory]
    [InlineData("EGY", 3291, 3291)]
    [InlineData("IRN", 7870, 16284)]
    [InlineData("IRQ", 3525, 4495.2)]
    [InlineData("CZE", 35, 3319)]
    [InlineData("SDN", 1863, 16350)]
    [InlineData("PSX", 20, 191.21)]
    [InlineData("TWN", 379, 851)]
    [InlineData("ZMB", 134, 2869.92)]
    [InlineData("TKM", 1850, 1624.26)]
    public void IrrigationRespectsOpeningEquipmentAndAvailableFields(string id, double equipped, double cropland)
    {
        var world = February.Value;
        var districts = Scenario.Countries.Single(c => c.Id == id).Regions.Select(r => r.Id).ToHashSet();
        var lands = world.Regions.Where(r => districts.Contains(r.Id)).Select(r => r.RuralLand!.Land).ToArray();
        Assert.All(lands, land => Assert.InRange(land.Irrigation, 0, 1));
        var fitted = lands.Sum(l => l.Irrigation * l.Fields);
        var target = lands.Sum(l => l.BaseFields) * Math.Min(1, equipped / cropland);
        // The first urban expansion may already have displaced a small area.
        Assert.InRange(fitted, target - lands.Sum(l => Math.Max(0, l.BaseFields - l.Fields)) - 1e-5, target + 1e-5);
    }

    [Fact]
    public void IrrigationExpansionRequiresEquipmentAndOnlyExposedFieldsCanLoseWater()
    {
        Assert.Equal(.2, IrrigationModel.AfterPlanting(20, 100));
        Assert.Equal(.1, IrrigationModel.AfterPlanting(20, 200));
        Assert.Equal(1, IrrigationModel.AfterPlanting(20, 10));
        Assert.Equal(0, IrrigationModel.AfterPlanting(20, 0));
        Assert.InRange(IrrigationModel.FarmWater("EGY")!.Value, .86, .87);
        var world = February.Value;
        var field = world.Regions.Single(r => r.Id == "IR-04");
        var district = field.RuralLand!;
        var month = new DateOnly(2001, 2, 1);
        var definition = new FoodMarketDefinition(1, [new(field.Id, 1, 12, 2, 0)], [], null);
        var market = new FoodMarket(definition, new Dictionary<string, int> { [field.Id] = 0 }, Scenario.Start);
        double Crops(double coverage, double shortage)
        {
            var community = field.Community!;
            var r = field with
            {
                Community = community with { Resilience = community.Resilience! with { IrrigationShortage = shortage } },
                RuralLand = district with { Land = district.Land with { Irrigation = coverage } }
            };
            Assert.Equal(coverage, IrrigationModel.Coverage(r, "IRN"));
            Assert.Equal(coverage, IrrigationModel.Coverage(r, "new-owner"));
            var supply = market.Close(world with { Regions = [r] }, month, false).Supplies[0]!.Value;
            return supply.Harvest - supply.Animals - supply.Fish;
        }
        var normal = Crops(0, 0);
        Assert.True(normal > 0);
        Assert.Equal(normal, Crops(0, 1), 9);
        Assert.Equal(normal * .92, Crops(.5, .5), 9);
        Assert.Equal(normal * .68, Crops(1, 1), 9);
    }

    [Fact]
    public void WaterStressReducesTheRegionalHarvestOnceAndIrrigationNeedsWater()
    {
        Assert.Equal(1, IrrigationModel.LocalHarvest(1, 0, 0, 0, 0, 0, 1));
        Assert.Equal(.915, IrrigationModel.LocalHarvest(1, 1, 0, 0, 0, 0, 1), 9);
        Assert.Equal(.85, IrrigationModel.LocalHarvest(1, 0, 0, 1, 1, 1, 1), 9);
        Assert.Equal(.85, IrrigationModel.LocalHarvest(1, 0, 0, 1, 1, 0, 0), 9);
        Assert.Equal(1, IrrigationModel.LocalHarvest(1, 0, 0, 1, 1, 0, 1));
        foreach (var id in new[] { "IR-04", "CZ-31" })
        {
            var r = February.Value.Regions.Single(x => x.Id == id);
            var c = r.Community!;
            var water = c.Resilience!;
            var drought = Math.Clamp((c.DroughtStress - .15) / .85, 0, 1);
            Assert.Equal(IrrigationModel.LocalHarvest(c.Rainfall, c.Stress, c.Warming, drought,
                r.RuralLand!.Land.Irrigation, water.IrrigationShortage, water.Groundwater), c.HarvestFactor, 9);
        }
    }

    [Fact]
    public void RiverDisputesUseExposedFarmsAndComparableRatesOnEachSide()
    {
        var world = February.Value;
        var owners = ArmyFormations.RegionOwners(Scenario);
        var calendar = new RegionalConflictCalendar(Scenario);
        var areas = ConflictArea.World2000.Where(a => a.Kind == "Water").ToArray();
        Assert.NotEmpty(areas);
        foreach (var area in areas)
        {
            Assert.Contains(area.Region, area.Basin);
            Assert.Equal(area.Basin.Length, area.Basin.Distinct().Count());
            Assert.Equal(new[] { area.First, area.Second }.Order(), area.Basin.Select(id => owners[id]).Distinct().Order());
        }

        var river = areas.Single(a => a.Region == "SY-RA");
        RegionState District(string id, double stress, double needs, double lost = .4)
        {
            var r = world.Regions.Single(x => x.Id == id);
            var farms = r.RuralLand!;
            var community = r.Community!;
            return r with
            {
                Community = community with
                {
                    DroughtStress = stress,
                    Resilience = community.Resilience! with { IrrigationShortage = 0 }
                },
                RuralLand = farms with { Land = farms.Land with { Fields = 10, FarmWaterStress = stress } },
                Accounts = r.Accounts! with
                {
                    StapleCoverage = .7,
                    Food = r.Accounts.Food! with { LastHarvestLoss = lost, Demand = needs }
                }
            };
        }
        var wet = District("SY-DY", 0, 40);
        var dry = District("SY-RA", .3, 10, .1);
        Assert.Equal(0, RegionalConflictCalendar.BasinPressure("SYR", wet));
        var exposed = RegionalConflictCalendar.BasinPressure("SYR", dry);
        Assert.True(exposed > 0);
        Assert.Equal(exposed, RegionalConflictCalendar.BasinPressure("SYR", District("SY-RA", .3, 400, .1)));
        Assert.True(exposed < RegionalConflictCalendar.BasinPressure("SYR", District("SY-RA", .3, 10)));
        var local = new[] { wet, dry, District("SY-DI", 1, 200) }.ToDictionary(r => r.Id);
        Assert.Equal(exposed / 2, calendar.WaterStress("SYR", river, local), 10);
        Assert.Equal(0, calendar.WaterStress("TUR", river, local));
        Assert.Equal(0, calendar.WaterStress("SYR", river, null));
    }

    [Fact]
    public void IrrigationOnlyAddsToBaselinePowerWhenDemandRisesAndBillsEachPumpOnce()
    {
        Assert.Equal(3.5, IrrigationModel.FarmPower(3.5, 100, 1.8, 1.8), 10);
        Assert.Equal(4.5, IrrigationModel.FarmPower(3.5, 100, 1.8, 2.8), 10);
        Assert.Equal(1.7, IrrigationModel.FarmPower(3.5, 100, 1.8, 0), 10);
        Assert.Equal(.7, IrrigationModel.FarmPower(3.5, 100, 10, 0), 10);
        Assert.Equal(.025, IrrigationModel.NetworkPower(1, .6, false), 10);
        Assert.Equal(.01, IrrigationModel.NetworkPower(1, .6, true), 10);
        Assert.Equal(0, IrrigationModel.NetworkPower(1, 1, true));
    }
}
