using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void FarmAreaUsesHectaresAndAttachesMissingCropSharesToTheLocalTerrain()
    {
        var world = February.Value;
        foreach (var (id, hectares) in new[] { ("MNE", 515000), ("SRB", 3537000), ("CZE", 4280000), ("PSX", 468210) })
        {
            var administration = Assert.Single(Scenario.Countries, c => c.Regions.Any(r => r.PopulationArea == id));
            var ids = administration.Regions.Where(r => r.PopulationArea == id).Select(r => r.Id).ToHashSet();
            var land = world.Regions.Where(r => ids.Contains(r.Id)).Select(r => r.RuralLand!.Land).ToArray();
            Assert.InRange(land.Sum(t => t.BaseFields + t.BasePasture) / hectares, .99, 1.01);
            Assert.True(land.Sum(t => t.BaseFields) > 0);
            Assert.True(land.Sum(t => t.BasePasture) > 0);
            Assert.All(land, t => Assert.True(t.Fields + t.Woods + t.Built + t.Pasture <= t.Area + .01));
            Assert.True(world.Countries.Single(c => c.Id == administration.Id).Primary!.Nitrogen.Demand > 0);
            if (id is "MNE" or "SRB")
                Assert.InRange(land.Sum(t => t.Fields * t.Irrigation) / land.Sum(t => t.BaseFields), .019, .0194);
        }
    }

    [Fact]
    public void FarmPlantingChangesAnnualCropsButKeepsOrchardsAndCannotUseLostFields()
    {
        var opening = February.Value.Regions.First(r => r.RuralLand != null).RuralLand!.Land;
        var land = opening with { Fields = 100, Permanent = 20, BaseFields = 100 };
        Assert.Equal(1, FoodMarket.SownArea(land, 1));
        Assert.Equal(.2, FoodMarket.SownArea(land, 0), 9);
        Assert.Equal(.6, FoodMarket.SownArea(land, .5), 9);
        Assert.Equal(1.4, FoodMarket.SownArea(land, 1.5), 9);
        Assert.Equal(2.15, FoodMarket.SownArea(land with { Fields = 150 }, 1.5), 9);
        Assert.Equal(1.5, FoodMarket.SownArea(land with { Fields = 150, Permanent = 150 }, 1.5), 9);
        Assert.Equal(.2, FoodMarket.SownArea(land with { Fields = 20 }, 1.5), 9);
        Assert.Equal(0, FoodMarket.SownArea(land with { Fields = 0, Permanent = 0 }, 1.5));
        Assert.Equal(0, FoodMarket.SownArea(land with { BaseFields = 0, Fields = 0, Permanent = 0 }, 1.5));
    }

    [Fact]
    public void FertiliserProductionRespondsToTheMarginAndCannotExceedPlantCapacity()
    {
        Assert.Equal(1, PrimarySector.AmmoniaUtilisation(1, 1));
        Assert.Equal(.78, PrimarySector.AmmoniaUtilisation(2, 1), 10);
        Assert.Equal(1, PrimarySector.AmmoniaUtilisation(2, 1.70), 10);
        Assert.Equal(1.05, PrimarySector.AmmoniaUtilisation(1, 3));
        Assert.Equal(.42, PrimarySector.AmmoniaUtilisation(5, .55));
    }

    [Theory]
    [InlineData("IS-8", "IS-0")]
    [InlineData("CZ-31", "CZ-10")]
    public void CommercialFoodOffersProtectHouseholdStoresWithoutDoublingTheSeasonalBuffer(string from, string to)
    {
        var world = February.Value;
        var source = world.Regions.Single(r => r.Id == from) with { RuralLand = null, Community = null };
        var sink = world.Regions.Single(r => r.Id == to) with { FoodStock = 0, RuralLand = null, Community = null };
        var accounts = source.Accounts!;
        double Sale(double pantry, bool continuous, int month = 6, double stock = 1.5)
        {
            var origin = source with
            {
                FoodStock = stock,
                Accounts = accounts with { Food = new FoodAccounts(1, 0, 0, 0, 1, stock, 1, null) { HouseholdStock = pantry } }
            };
            var model = new FoodMarketDefinition(1,
                [new StapleRegion(from, 1, 0, 7, stock) { ContinuousShare = continuous ? 1 : 0 }, new(to, 1, 0, 7, 0)],
                [new(from, to, 1)], null);
            var market = new FoodMarket(model, new Dictionary<string, int> { [from] = 0, [to] = 1 },
                Scenario.Start, new Dictionary<string, long> { [from] = 100, [to] = 100 });
            var close = market.Close(world with { Regions = [origin, sink] }, new(2000, month, 1), false,
                populationChanges: new Dictionary<string, long>());
            Assert.Equal(close.Supplies[0]!.Value.Exports, close.Supplies[1]!.Value.Imports, 10);
            return close.Market.Flows.Single().Delivered;
        }
        Assert.Equal(.5, Sale(0, true), 10);
        Assert.Equal(.15, Sale(.35, true), 10);
        Assert.Equal(.15, Sale(.35, false), 10);
        Assert.Equal(0, Sale(.35, true, stock: 1.2));
        Assert.Equal(.28, Sale(.35, false, 5, 2), 10);
    }

    [Theory]
    [InlineData("ZM-01")]
    [InlineData("CZ-31")]
    public void LowReservesChangeNextSowingButCannotIncreaseAnExistingHarvest(string id)
    {
        var world = February.Value;
        var field = world.Regions.Single(r => r.Id == id);
        var accounts = field.Accounts!;
        var farm = field.RuralLand!;
        var market = new FoodMarket(new(1, [new(id, 1, 12, 2, 0)], [], null),
            new Dictionary<string, int> { [id] = 0 }, Scenario.Start, new Dictionary<string, long> { [id] = 100 });
        FoodSupply Harvest(double stock, double plan, int year = 2001, int month = 2)
        {
            var r = field with
            {
                FoodStock = stock,
                Accounts = accounts with { Food = accounts.Food! with { Cultivation = plan, Demand = 1 } },
                RuralLand = farm with
                {
                    Land = farm.Land with { Permanent = 0, Fields = 150, BaseFields = 100 },
                    Farm = farm.Farm with { Crops = 1 }
                }
            };
            return market.Close(world with { Regions = [r] }, new(year, month, 1), false).Supplies[0]!.Value;
        }
        var poor = Harvest(0, 1.25);
        var full = Harvest(10, 1.25);
        Assert.Equal(1.25, poor.Cultivation);
        Assert.Equal(full.Harvest, poor.Harvest, 8);
        var seed = Harvest(0, 1.25, 2000, 11);
        Assert.True(seed.Cultivation > Harvest(10, 1.25, 2000, 11).Cultivation);
        var next = Harvest(0, seed.Cultivation);
        Assert.True(next.Harvest > poor.Harvest);
    }

    [Fact]
    public void FarmNitrogenOrdersTrackTheSownAreaInBothCountries()
    {
        var open = February.Value;
        var ids = Scenario.Countries.Where(c => c.Id is "CZE" or "DEU").SelectMany(c => c.Regions)
            .Select(r => r.Id).ToHashSet();
        WorldState Close(double plan)
        {
            var districts = open.Regions.Select(r => !ids.Contains(r.Id) || r.Accounts?.Food == null ? r : r with
            {
                Accounts = r.Accounts with { Food = r.Accounts.Food with { Cultivation = plan } },
                RuralLand = r.RuralLand! with { Land = r.RuralLand.Land with { Permanent = 0 } }
            });
            var world = open with { Regions = [.. districts], Date = new(2000, 2, 29) };
            return new WorldEngine(Scenario).Advance(world, true);
        }
        var normal = Close(1);
        var half = Close(.5);
        foreach (var id in new[] { "CZE", "DEU" })
        {
            var before = normal.Countries.Single(c => c.Id == id).Primary!.Nitrogen;
            var after = half.Countries.Single(c => c.Id == id).Primary!.Nitrogen;
            Assert.True(before.Demand > 0);
            Assert.Equal(.5 * before.Demand, after.Demand, 6);
            Assert.Equal(before.Produced, after.Produced, 6);
            var originalGrain = normal.Countries.Single(c => c.Id == id).Primary!.Feed;
            var reducedGrain = half.Countries.Single(c => c.Id == id).Primary!.Feed;
            Assert.True(originalGrain.Produced > 0);
            Assert.Equal(.5 * originalGrain.Produced, reducedGrain.Produced, 6);
            Assert.Equal(after.Opening + after.Produced + after.Imports - after.Used - after.Exports, after.Closing, 6);
        }
    }
}
