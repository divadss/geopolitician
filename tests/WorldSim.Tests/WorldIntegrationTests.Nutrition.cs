using System.Text.Json;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    private static FoodAccounts Meals(double coverage) =>
        new(100, 0, 0, 0, coverage * 100, 0, 1, null);

    private static NutritionState Starve(int months, double health = .5, double censorship = 0)
    {
        NutritionState? state = null;
        for (var i = 0; i < months; i++)
            state = Nutrition.Step(state, Meals(0), 100000, health, censorship, censorship, .4, 0, 30);
        return state!;
    }

    [Fact]
    public void NutritionFamineNeedsSustainedDeprivationEvenWithoutWar()
    {
        Assert.Null(Nutrition.Step(null, Meals(1), 100000, 1, 0, 0, 0, 0, 30));
        var first = Starve(1);
        Assert.True(first.Stage < 5);
        Assert.Equal(0, first.DirectDeaths);
        var peak = Starve(6);
        Assert.Equal(5, peak.Stage);
        Assert.True(peak.DirectDeaths > 0 && peak.DiseaseDeaths > 0);
        Assert.True(peak.AidRequested && peak.ExportBan);
        Assert.True(Starve(6, .05).DiseaseDeaths > Starve(6, 1).DiseaseDeaths);
        var recovery = Nutrition.Step(peak, Meals(1), 100000, 1, 0, 0, 0, 0, 30)!;
        Assert.Equal(0, recovery.DirectDeaths);
        Assert.True(recovery.DiseaseDeaths > 0 && recovery.Wasting < peak.Wasting);
        Assert.False(recovery.ExportBan);
        for (var i = 0; i < 18; i++)
            recovery = Nutrition.Step(recovery, Meals(1), 100000, 1, 0, 0, 0, 0, 30)!;
        Assert.Equal(1, recovery.Stage);
        Assert.True(recovery.ChildhoodDamage > 0);
        Assert.Equal(peak.TotalDirectDeaths, recovery.TotalDirectDeaths);
        Assert.Equal(recovery, JsonSerializer.Deserialize<NutritionState>(JsonSerializer.Serialize(recovery)));
    }

    [Fact]
    public void NutritionPricesCanExcludeHouseholdsEvenWithFullStores()
    {
        var food = Meals(.8) with { ClosingStock = 300, Access = new(0, 0, 1, 1) };
        var unequal = Nutrition.Step(null, food, 900, .7, 0, 0, .8, 0, 31)!;
        var equal = Nutrition.Step(null, food with { Access = null }, 900, .7, 0, 0, 0, 0, 31)!;
        Assert.True(unequal.Deficit > equal.Deficit && unequal.InformalPremium > equal.InformalPremium);
        Assert.Equal(3, unequal.Stage);
    }

    [Fact]
    public void NutritionSuppressionCannotEraseDeathsAndPressureCanReopenAid()
    {
        var blocked = Starve(1, censorship: 1);
        Assert.True(blocked.AidBlocked && !blocked.AidRequested);
        var next = Starve(5, censorship: 1);
        Assert.True(next.ReportedStage < next.Stage && next.ExternalPressure > 0);
        Assert.True(next.AidRequested);
        Assert.Equal(Starve(5).TotalDirectDeaths, next.TotalDirectDeaths);
        Assert.Equal(Starve(5).TotalDiseaseDeaths, next.TotalDiseaseDeaths);
    }

    [Fact]
    public void NutritionRationsDoNotCreateFoodAndExportRestrictionsRespectDomesticRoutes()
    {
        var world = February.Value;
        var country = world.Countries.First(c => c.Access != null);
        var food = Meals(.4) with { Access = new(0, .4, .4, .4) };
        var rationed = country with { Access = country.Access! with { Rationing = .9 } };
        var (access, moved) = Nutrition.Distribute(food, rationed, 100000, 10000);
        Assert.True(moved > 0 && access!.Lower < .4);
        Assert.Equal(.4, .2 * access!.Lower + .6 * access.Middle + .2 * access.Upper, 9);
        var local = world.Regions[0];
        var crisis = local with { Accounts = local.Accounts! with { Food = food with { Nutrition = Starve(6) } } };
        var calm = local with { Accounts = local.Accounts! with { Food = Meals(1) } };
        Assert.Contains(0, FoodMarket.ExportBans([crisis, calm], [0, 0]));
        Assert.Empty(FoodMarket.ExportBans([calm, calm], [0, 1]));
        Assert.Equal(0, WorldEngine.ReliefReach(crisis, country, Starve(1, censorship: 1)));
        Assert.True(WorldEngine.ReliefReach(crisis, country, Starve(6)) > 0);
    }

    [Fact]
    public void NutritionEmergencyReleasesReachOnlyDomesticTownsAndRespectTheSharedStockAndRoadLimit()
    {
        var world = February.Value;
        var sample = world.Regions[0];
        RegionState Area(string id, double stock) => sample with
        {
            Id = id,
            FoodStock = stock,
            Accounts = sample.Accounts! with { Food = Meals(1) }
        };
        var index = new Dictionary<string, int> { ["depot"] = 0, ["city"] = 1, ["town"] = 2 };
        // All four units are protected by the seasonal reserve in normal trade.
        // The district can release one in an emergency, with no harvest or imports.
        var market = new FoodMarket(new(1, [new("depot", 1, 0, 12, 4), new("city", 1, 0, 12, 0),
            new("town", 1, 0, 12, 0)], [new("depot", "city", 2), new("depot", "town", 2)], null),
            index, Scenario.Start, index.Keys.ToDictionary(id => id, _ => 100L));
        FoodSettlement Settle(int[] owners, double stock = 4, double capacity = 2)
        {
            var state = world with { Regions = [Area("depot", stock), Area("city", 0), Area("town", 0)] };
            return market.Close(state, Scenario.Start, false, owners: owners, stapleCapacities: [capacity, 2],
                populationChanges: new Dictionary<string, long>());
        }
        foreach (var owner in new[] { 0, 1 })
        {
            var shared = Settle([owner, owner, owner]);
            Assert.All(shared.Market.Flows, f => Assert.Equal(.5, f.Delivered, 8));
            Assert.Equal(1, shared.Supplies[0]!.Value.Exports, 8);
            var limited = Settle([owner, owner, 1 - owner], capacity: .3);
            Assert.Equal(.3, limited.Market.Flows[0].Delivered, 8);
            Assert.Equal(0, limited.Market.Flows[1].Delivered);
            Assert.All(Settle([owner, owner, owner], stock: 3).Market.Flows, f => Assert.Equal(0, f.Delivered));
        }
    }

    [Fact]
    public void NutritionFailedSeaDeliveryUsesSpareRoadSpaceBeforeBuildingOtherStocks()
    {
        var world = February.Value;
        var areas = world.Regions.Take(4).Select((r, i) => r with
        {
            FoodStock = i == 1 ? 0 : i == 3 ? 1 : 2,
            RuralLand = null,
            Accounts = null
        }).ToArray();
        var ids = areas.Select(r => r.Id).ToArray();
        var index = ids.Index().ToDictionary(v => v.Item, v => v.Index);
        var food = new FoodMarketDefinition(1,
            [.. areas.Select((r, i) => new StapleRegion(r.Id, 1, 0, i == 3 ? 12 : 2, r.FoodStock))],
            [new(ids[0], ids[1], 1, new("port", "pier")), new(ids[2], ids[1], 1), new(ids[2], ids[3], 1)], null);
        var terminals = new CivilTransportDefinition(
            [new("port", "Export", "port", ids[0], 0, 0, new(0, 0, 1)),
                new("pier", "Import", "port", ids[1], 0, 0, new(0, 0, .1))], [], null);
        var network = new CivilTransportNetwork(Scenario with { FoodMarket = food }, terminals);
        var market = new FoodMarket(food, index, Scenario.Start, ids.ToDictionary(id => id, _ => 100L));
        var delivery = market.Close(world with { Regions = [.. areas] }, Scenario.Start, false,
            network.Open(Scenario.Start, false), populationChanges: new Dictionary<string, long>());
        // The two suppliers split the first order. Only 0.1 of the 0.5
        // assigned to the ship can actually pass through the small pier.
        Assert.Equal(.1, delivery.Market.Flows[0].Delivered, 8);
        Assert.Equal(.9, delivery.Market.Flows[1].Delivered, 8);
        Assert.Equal(.1, delivery.Market.Flows[2].Delivered, 8);
        Assert.Equal(1, delivery.Supplies[1]!.Value.Imports, 8);
        Assert.Equal(1, delivery.Supplies[2]!.Value.Exports, 8);
    }

    [Fact]
    public void NutritionReserveOrdersRespectTheSameActiveSafeguardAsConsumptionOrders()
    {
        var index = new Dictionary<string, int> { ["store"] = 0, ["customer"] = 1 };
        var market = new FoodMarket(new(1, [new("store", 1, 0, 2, 1.6), new("customer", 1, 0, 12, 1)],
            [new("store", "customer", 1)], null), index, Scenario.Start, index.Keys.ToDictionary(id => id, _ => 100L));
        var world = February.Value;
        RegionState Area(string id, double stock) => world.Regions[0] with
        {
            Id = id,
            FoodStock = stock,
            RuralLand = null,
            Accounts = null
        };
        double Sale(int owner, int termOffset, int days, double stock = 1.6, double customer = 1)
        {
            var country = world.Countries[owner];
            var order = new DomesticOrders(country.GovernmentTerm + termOffset)
            {
                Safeguards = new(Food: world.Date.AddDays(days))
            };
            var state = world with
            {
                Countries = world.Countries.SetItem(owner, country with { Directives = order, LandPolicy = null, Primary = null }),
                Regions = [Area("store", stock), Area("customer", customer)]
            };
            var result = market.Close(state, Scenario.Start, false, owners: [owner, 1 - owner],
                populationChanges: new Dictionary<string, long>());
            return result.Market.Flows.Single().Delivered;
        }
        foreach (var owner in new[] { 0, 1 })
        {
            Assert.Equal(0, Sale(owner, 0, 1));
            Assert.Equal(.6, Sale(owner, 0, 0), 8);
            Assert.Equal(.6, Sale(owner, 1, 1), 8);
            Assert.Equal(.4, Sale(owner, 0, 1, 2.4), 8);
            Assert.Equal(.4, Sale(owner, 0, 1, 2.4, .8), 8);
        }
    }

    [Fact]
    public void NutritionDiscretionaryDonationsPauseDuringDomesticShortagesAndResumeAfterRecovery()
    {
        var donors = February.Value.Countries.Where(c => c.Institutions?.HasState == true && c.Development != null).Take(2).ToArray();
        Assert.Equal(2, donors.Length);
        foreach (var c in donors)
        {
            var development = c.Development!;
            CountryState WithGap(double gap) => c with
            {
                Development = development with { Observation = development.Observation with { Shortfall = gap } }
            };
            Assert.False(WorldEngine.CanDonateFood(WithGap(.10)));
            Assert.False(WorldEngine.CanDonateFood(WithGap(.55)));
            Assert.True(WorldEngine.CanDonateFood(WithGap(.02)));
        }
    }

    [Fact]
    public void NutritionExportBanReservesFoodForDomesticTradeAndLiftsOnRecovery()
    {
        var world = February.Value;
        var sample = world.Regions[0];
        RegionState Area(string id, double stock, NutritionState? n) => sample with
        {
            Id = id,
            FoodStock = stock,
            Accounts = sample.Accounts! with { Food = Meals(1) with { Nutrition = n } }
        };
        var market = new FoodMarket(new(1, [new("farm", 1, 0, 1, 10), new("city", 1, 0, 1, 0),
            new("abroad", 1, 0, 1, 0)], [new("farm", "city", 2), new("farm", "abroad", 2)], null),
            new Dictionary<string, int> { ["farm"] = 0, ["city"] = 1, ["abroad"] = 2 }, Scenario.Start);
        FoodSettlement Settle(NutritionState? nutrition)
        {
            var state = world with
            {
                Regions = [Area("farm", 10, null), Area("city", 0, nutrition), Area("abroad", 0, null)],
                FoodMarket = new(1, [new("farm", "city", 2, 1), new("farm", "abroad", 2, 1)])
            };
            return market.Close(state, Scenario.Start, false, owners: [0, 0, 1]);
        }
        var normal = Settle(null);
        var crisis = Settle(Starve(6));
        Assert.Equal(1, crisis.Market.Flows[0].Delivered, 8);
        Assert.Equal(0, crisis.Market.Flows[1].Capacity);
        Assert.True(crisis.Market.UnitPriceUsd > normal.Market.UnitPriceUsd);
        Assert.Equal(1, Settle(null).Market.Flows[1].Delivered, 8);
    }

    [Fact]
    public void NutritionMortalityIsSettledOnceInPeaceAndDoesNotBecomeAWarLoss()
    {
        var world = February.Value;
        var security = world.Security! with { CivilianImpacts = [], Disputes = [] };
        var calendar = new ConflictRecoveryCalendar(Scenario, Scenario.Security!);
        var nutrition = Starve(5);
        foreach (var country in new[] { "CZE", "GHA", "FJI" })
        {
            var id = Scenario.Countries.Single(c => c.Id == country).Regions.MaxBy(r => r.Population)!.Id;
            var region = world.Regions.Single(r => r.Id == id);
            RegionalVitalBalance Settle(NutritionState? state)
            {
                var place = region with { Accounts = region.Accounts! with { Food = Meals(0) with { Nutrition = state } } };
                var result = calendar.SettleVitalBalances(security, world.Date, world.Migration, world.Countries, localRegions: [place]);
                return result.VitalBalances!.Value.Single(b => b.RegionId == id);
            }
            var control = Settle(null);
            var affected = Settle(nutrition);
            Assert.Equal(nutrition.DirectDeaths + nutrition.DiseaseDeaths, affected.LastMonthDeaths - control.LastMonthDeaths);
            Assert.Equal(control.IndirectDeaths, affected.IndirectDeaths);
            Assert.True(affected.LastMonthBirths < control.LastMonthBirths);
        }
    }

    [Fact]
    public void NutritionMortalityReweightsAgeBandsWithoutChangingThePopulationTotal()
    {
        var population = new AgeStructure(30000, 60000, 10000, .6, .1, .3, 0, 0);
        var month = new CountryObservation(new(2000, 5, 1), "example", 99000, 1, 1, 1, 1, 1, 1, 1, 0, 1000, 0, 1);
        var risks = Enumerable.Repeat(1d, 18).ToArray();
        var normal = PopulationDynamics.Advance(month.CountryId, null, population, month, risks);
        var affected = PopulationDynamics.Advance(month.CountryId, null, population, month, risks, nutritionDeaths: 1000);
        Assert.Equal(month.Population, affected.Children + affected.WorkingAge + affected.Seniors);
        Assert.True(affected.Seniors < normal.Seniors);
        Assert.True(affected.Bands!.Value[0] < normal.Bands!.Value[0]);
        Assert.True(affected.YearCohorts!.Value[0] < normal.YearCohorts!.Value[0]);
    }
}
