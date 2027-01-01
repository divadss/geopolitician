using System.Text.Json;
using Microsoft.Data.Sqlite;
using WorldSim.Application;
using WorldSim.Core;
using WorldSim.Data;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed class FoodMarketTests : IDisposable
{
    [Fact]
    public void StorageConsumesOnlyOldSurplusAfterDistribution()
    {
        Assert.Equal(0, FoodMarket.StorageLoss(13, 1, 1));
        Assert.Equal(.04, FoodMarket.StorageLoss(23, 1, 1), 9);
        Assert.Equal(0, FoodMarket.StorageLoss(0, 1, 4));
        Assert.Equal(0, FoodMarket.StorageLoss(16, 0, 0));
    }

    [Fact]
    public void MoreIntensivePlantingCannotReplaceLostFields()
    {
        Assert.Equal(1, FoodMarket.SownArea(1, 1));
        Assert.Equal(0, FoodMarket.SownArea(0, 1.5));
        Assert.Equal(.5 * FoodMarket.SownArea(1, 1.2), FoodMarket.SownArea(.5, 1.2));
        Assert.True(FoodMarket.SownArea(1, 1.2) > 1);
        Assert.True(FoodMarket.SownArea(1, .95) < 1);
        Assert.Equal(2.25, FoodMarket.SownArea(1.5, 1.5));
        Assert.Equal(2.25, FoodMarket.SownArea(1.5, 3));
        Assert.Equal(.75, FoodMarket.SownArea(.5, 3));
    }

    [Fact]
    public void FreshFoodCanSpoilOnlyWhenTheWarehouseOverflows()
    {
        static double Loss(double remaining, double pantry, double quality) =>
            FoodMarket.WarehouseLoss(4, 10, 4, remaining, 10, quality, pantry);
        Assert.Equal(0, Loss(10, 0, 0));
        Assert.Equal(.09, Loss(20, 0, 1), 9);
        Assert.Equal(.09, Loss(20, 0, 0), 9);
        Assert.Equal(0, Loss(13, 3, 0));
        Assert.Equal(Loss(20, 3.5, 0), Loss(20, 10, 0));
    }

    private static readonly DateOnly SettlementDate = new(2000, 9, 1);
    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("worldsim-food-");

    [Fact]
    public void WorldAllocatesAnnualFoodSupplyToResidentsAndSettlesJanuaryInTheSameUnit()
    {
        var scenario = ScenarioLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "scenarios", "00-world.json"));
        var profiles = scenario.FoodMarket!.Regions.ToDictionary(item => item.RegionId);
        var engine = new WorldEngine(scenario);
        var beforeClose = Advance(engine, scenario.Start.AddMonths(1).AddDays(-1));
        var changes = DisplacementLedger.PresenceChanges(beforeClose.Security, beforeClose.Migration);
        var january = engine.Advance(beforeClose, true);
        var settled = january.Regions.ToDictionary(region => region.Id, region => region.Accounts!.Food!);

        Check("DEU", Math.Round(3335.58 * 83_512_000 * 366 / 3_500_000_000, 3));
        Check("POL", 13711.181);
        Check("IND", 259361.110);
        // UN Statistical Yearbook 51 covers nine gaps and supersedes eight three-year means.
        Check("BHR", 186.417);
        Check("BTN", 166.897);
        Check("COK", Math.Round(2729d * 18_000 * 366 / 3_500_000_000, 3));
        Check("GNQ", 122.670);
        Check("PLW", 6.028);
        Check("QAT", 264.394);
        Check("SGP", Math.Round(3569d * 4_027_887 * 366 / 3_500_000_000, 3));
        Check("TON", 27.465);
        Check("TUV", 2.729);
        Check("BDI", Math.Round(1715d * 6_470_194 * 366 / 3_500_000_000, 3));
        Check("COD", 8397.800);
        Check("COM", 105.727);
        Check("ERI", 360.687);
        Check("LBY", 1786.307);
        Check("PNG", 1269.209);
        Check("SYR", 5054.258);
        Check("SYC", 19.606);
        // Mainland, Hong Kong and Macao are combined once. Taiwan has its own balance.
        Check("CHN", 378212.725);
        Check("TWN", 7153.158);
        Check("SDN", 7888.217);
        Check("PSX", Math.Round(2186d * 2_922_153 * 366 / 3_500_000_000, 3));
        Check("SRB", Math.Round((2754d * 7_516_346 + 2611d * 604_950) * 366 / 3_500_000_000, 3));
        var fallback = scenario.Countries.Single(country => country.Id == "KOS");
        Assert.All(fallback.Regions, region => CloseEnough(region.Population / 40_000d, profiles[region.Id].MonthlyDemand));

        void Check(string id, double annual)
        {
            var regions = scenario.Countries.Single(country => country.Id == id).Regions;
            var population = regions.Sum(region => region.Population);
            CloseEnough(annual, regions.Sum(region => profiles[region.Id].MonthlyDemand) * 12);
            foreach (var region in regions)
            {
                var profile = profiles[region.Id];
                CloseEnough(annual / 12 * region.Population / population, profile.MonthlyDemand);
                var food = settled[region.Id];
                var present = Math.Max(1L, region.Population + changes.GetValueOrDefault(region.Id));
                CloseEnough(annual / 12 * present / population, food.Demand);
                CloseEnough(profile.OpeningStock + food.Harvest + food.Imports + food.AidReceived -
                    food.Consumed - food.Exports - food.AidSent - food.StorageLoss, food.ClosingStock);
            }
            var presentTotal = regions.Sum(region => Math.Max(1L, region.Population + changes.GetValueOrDefault(region.Id)));
            CloseEnough(annual / 12 * presentTotal / population, regions.Sum(region => settled[region.Id].Demand));
        }
    }

    [Fact]
    public void WorldReconcilesCalorieBasedProductionInTheOpeningHarvestOnly()
    {
        var scenario = ScenarioLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "scenarios", "00-world.json"));
        var market = scenario.FoodMarket!;
        var profiles = market.Regions.ToDictionary(item => item.RegionId);
        var engine = new WorldEngine(scenario with { ReferenceExperiment = true });
        var opening = engine.Create();
        var ratios = new Dictionary<string, double>
        {
            ["DEU"] = .96,
            ["ESP"] = .96,
            ["FRA"] = 1.32,
            ["JPN"] = .40,
            ["KOR"] = .51,
            ["NLD"] = .70,
            ["SGP"] = .10,
            ["USA"] = 1.25,
            ["CAN"] = 1.61,
            ["AUS"] = 2.80,
            ["CHE"] = .59,
            ["SWE"] = .89,
            ["ITA"] = .73,
            ["GBR"] = .74
        };
        var pilot = scenario.Countries.Where(country => ratios.ContainsKey(country.Id)).ToArray();
        var months = Enumerable.Range(1, 12);
        var harvests = new Dictionary<string, double>();
        foreach (var month in months)
        {
            var end = scenario.Start.AddMonths(month).AddDays(-1);
            var settled = engine.Advance(opening with { Date = end }, true);
            var foods = settled.Regions.Select(region => region.Accounts!.Food!).ToArray();
            var carry = settled.CivilTransport!.Maritime!.Afloat!.Value
                .Where(b => b.Order.Traffic == "food" && !b.Order.Relief).Sum(b => b.Quantity);
            CloseEnough(foods.Sum(item => item.Imports) + carry, foods.Sum(item => item.Exports));
            // Annual supply now includes production outside the main harvest.
            foreach (var region in settled.Regions)
                harvests[region.Id] = harvests.GetValueOrDefault(region.Id) + region.Accounts!.Food!.Harvest;
        }
        foreach (var country in pilot)
        {
            var regional = country.Regions.Select(region => profiles[region.Id]).ToArray();
            var total = regional.Sum(profile => profile.MonthlyDemand) * 12 * ratios[country.Id];
            CloseEnough(total, regional.Sum(profile => profile.AnnualHarvest));
            CloseEnough(total, regional.Sum(profile => harvests[profile.RegionId]));
            foreach (var month in months.Where(m => regional.Any(p => p.Fraction(m) > 0)))
            {
                var date = new DateOnly(2000, month, 1);
                Assert.Contains(new ObservedHarvest(country.Id, date), scenario.HarvestWeather!.ObservedHarvests!.Value);
                Assert.DoesNotContain(new ObservedHarvest(country.Id, date.AddYears(1)), scenario.HarvestWeather.ObservedHarvests.Value);
            }
        }
        var kosovo = scenario.Countries.Single(country => country.Id == "KOS");
        var demand = kosovo.Regions.Sum(region => region.Population) / 40_000d;
        var index = (204_563d + 245_257) / kosovo.Regions.Sum(region => region.Population) / .32;
        CloseEnough(demand * (12.35 + (index - 1) * 1.5), kosovo.Regions.Sum(region => profiles[region.Id].AnnualHarvest));
    }

    [Fact]
    public void SlovakDroughtReducesTheAugustHarvestAndSharesOneCause()
    {
        var scenario = ScenarioLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "scenarios", "00-world.json"));
        var live = new WorldEngine(scenario);
        var liveMonth = live.Advance(live.Create() with { Date = SettlementDate.AddDays(-1) }, true);
        Assert.DoesNotContain(liveMonth.Events, item => item.Type == "harvest_shortfall" && item.CountryId == "SVK");
        var engine = new WorldEngine(scenario with { ReferenceExperiment = true });
        var beforeClose = Advance(engine, SettlementDate.AddDays(-1));
        var baseline = engine.Advance(beforeClose, true, harvestShortfallEnabled: false);
        var observed = engine.Advance(beforeClose, true);
        var drought = Assert.Single(observed.Events, item => item.Type == "harvest_shortfall");
        Assert.Equal("SVK", drought.CountryId);
        Assert.Null(drought.RegionId);
        Assert.DoesNotContain(baseline.Events, item => item.Type == "harvest_shortfall");

        foreach (var region in scenario.Countries.Single(item => item.Id == "SVK").Regions)
        {
            var food = Food(observed, region.Id);
            var expected = scenario.FoodMarket!.Regions.Single(profile => profile.RegionId == region.Id).AnnualHarvest;
            Assert.Equal(expected, Food(baseline, region.Id).Harvest, 9);
            Assert.Equal(expected * (1 - 0.298), food.Harvest, 9);
            Assert.Equal(Region(beforeClose, region.Id).FoodStock + food.Harvest + food.Imports - food.Consumed - food.Exports,
                food.ClosingStock, 9);
            Assert.Equal(drought.Id, food.CauseId);
        }
        Assert.Equal(Region(baseline, "CZ-10").FoodStock, Region(observed, "CZ-10").FoodStock);
    }

    [Fact]
    public void ShortfallServesDomesticDemandBeforeDividingScarceExports()
    {
        using var store = Store();
        var runner = new WorldRunner(Scenario(), store, TimeProvider.System);
        var original = runner.Current;
        var (observed, baseline) = runner.CompareHarvest().Single(row => row.Observed.Date == SettlementDate);
        Assert.Same(original, runner.Current);

        var producer = Food(observed, "ARV-02");
        var lydia = Food(observed, "LYD-02");
        var vesper = Food(observed, "VES-02");
        CloseEnough(1.4, producer.Harvest);
        CloseEnough(1, producer.Consumed);
        CloseEnough(0.4, producer.Exports);
        CloseEnough(0.25, lydia.Imports);
        CloseEnough(0.15, vesper.Imports);
        CloseEnough(0, producer.ClosingStock);
        CloseEnough(0.75, lydia.UnmetDemand);
        CloseEnough(0.85, vesper.UnmetDemand);

        CloseEnough(1, Food(baseline, "LYD-02").Consumed);
        CloseEnough(0.6, Food(baseline, "VES-02").Consumed);
        CloseEnough(0.4, Food(baseline, "VES-02").UnmetDemand);
        Assert.True(observed.FoodMarket!.UnitPriceUsd > baseline.FoodMarket!.UnitPriceUsd);
        Assert.True(Region(observed, "LYD-02").PurchasingPower < Region(baseline, "LYD-02").PurchasingPower);
        Assert.True(producer.UnitPrice > lydia.UnitPrice);
    }

    [Fact]
    public void LocalScarcityRaisesRetailPricesWhileTradeUsesOneTransactionValue()
    {
        var fixture = Scenario();
        var scenario = fixture with { FoodMarket = fixture.FoodMarket! with { LocalPrices = true } };
        var state = Advance(new WorldEngine(scenario), SettlementDate);
        var exporter = Food(state, "ARV-02");
        var importer = Food(state, "VES-02");
        var exporterRate = state.Currencies.Single(item => item.Id == scenario.Countries.Single(country => country.Id == "ARV").CurrencyId);
        var importerRate = state.Currencies.Single(item => item.Id == scenario.Countries.Single(country => country.Id == "VES").CurrencyId);
        Assert.True(importer.UnitPrice / importerRate.UnitsPerDollar > exporter.UnitPrice / exporterRate.UnitsPerDollar);
        Assert.True(Region(state, "VES-02").Accounts!.Production.FoodDistribution > 0);
        foreach (var region in state.Regions)
            CloseEnough(0, region.Accounts!.StatisticalDiscrepancy);
    }

    [Fact]
    public void ReversingRoutesKeepsRegionalAllocationsAndPrice()
    {
        var scenario = Scenario();
        var market = scenario.FoodMarket!;
        var reversed = scenario with { FoodMarket = market with { Links = [.. market.Links.Reverse()] } };
        var first = Advance(new WorldEngine(scenario), SettlementDate);
        var second = Advance(new WorldEngine(reversed), SettlementDate);
        foreach (var profile in market.Regions)
        {
            CloseEnough(Food(first, profile.RegionId).Imports, Food(second, profile.RegionId).Imports);
            CloseEnough(Food(first, profile.RegionId).Exports, Food(second, profile.RegionId).Exports);
        }
        CloseEnough(first.FoodMarket!.UnitPriceUsd, second.FoodMarket!.UnitPriceUsd);
        Assert.Equal(first.FoodMarket.Flows.Length, second.FoodMarket.Flows.Length);
        CloseEnough(first.FoodMarket.Flows[0].Delivered, second.FoodMarket.Flows[1].Delivered);
    }

    [Fact]
    public void DoesNotAttributeAnUnchangedRouteBottleneckToTheHarvest()
    {
        var scenario = Scenario();
        var market = scenario.FoodMarket!;
        var shortfall = market.Shortfall! with { LostShare = 0.1 };
        var engine = new WorldEngine(scenario with { FoodMarket = market with { Shortfall = shortfall } });
        var settled = Advance(engine, SettlementDate);
        var vesper = Food(settled, "VES-02");
        CloseEnough(0.6, vesper.Imports);
        CloseEnough(0.4, vesper.UnmetDemand);
        Assert.Null(vesper.CauseId);
        Assert.DoesNotContain(settled.Events, item => item.Type == "food_import_shortage");
    }

    [Fact]
    public void BalancesStocksAndBooksTheSameValueAtBothEndsOfEachTrade()
    {
        var scenario = Scenario();
        var engine = new WorldEngine(scenario);
        var current = engine.Create();
        var market = scenario.FoodMarket!;
        var exchangeByRegion = scenario.Countries.SelectMany(country => country.Regions.Select(region =>
            (region.Id, country.CurrencyId))).ToDictionary(item => item.Id, item => item.CurrencyId, StringComparer.Ordinal);
        for (var month = 0; month < 24; month++)
        {
            var next = current;
            do next = engine.Advance(next, true);
            while (next.Date.Day != 1);

            double importsInDollars = 0, exportsInDollars = 0;
            foreach (var profile in market.Regions)
            {
                var region = Region(next, profile.RegionId);
                var food = region.Accounts!.Food!;
                CloseEnough(Region(current, profile.RegionId).FoodStock + food.Harvest + food.Imports,
                    food.Consumed + food.Exports + food.ClosingStock);
                CloseEnough(food.ClosingStock, region.FoodStock);
                CloseEnough(region.NominalOutput, region.OutputExpenditure);
                var exchange = current.Currencies.Single(currency => currency.Id == exchangeByRegion[profile.RegionId]).UnitsPerDollar;
                CloseEnough(next.FoodMarket!.UnitPriceUsd, food.UnitPrice / exchange);
                importsInDollars += food.Imports * food.UnitPrice / exchange;
                exportsInDollars += food.Exports * food.UnitPrice / exchange;
            }
            CloseEnough(importsInDollars, exportsInDollars);
            CloseEnough(next.FoodMarket!.Flows.Sum(flow => flow.Delivered) * next.FoodMarket.UnitPriceUsd, exportsInDollars);
            foreach (var flow in next.FoodMarket.Flows)
            {
                Assert.InRange(flow.Delivered, 0, flow.Capacity);
            }
            current = next;
        }
    }

    [Fact]
    public void SavedFoodAccountsRetainRouteVolumesAndTheOriginalForeignCause()
    {
        var scenario = Scenario();
        string causeId;
        using (var store = Store())
        {
            var runner = new WorldRunner(scenario, store, TimeProvider.System);
            while (runner.Current.World.Date < SettlementDate)
            {
                runner.Execute(new(Guid.NewGuid(), "month", null));
            }
            causeId = Food(runner.Current.World, "LYD-02").CauseId!;
        }
        using var reopened = Store();
        var restored = new WorldRunner(scenario, reopened, TimeProvider.System);
        var world = restored.Current.World;
        Assert.Equal(SettlementDate, world.Date);
        var route = world.FoodMarket!.Flows.Single(flow => flow.ToRegionId == "LYD-02");
        Assert.Equal("ARV-02", route.FromRegionId);
        CloseEnough(0.25, route.Delivered);
        Assert.Equal(causeId, Food(world, "LYD-02").CauseId);
        var local = restored.Event(causeId)!;
        Assert.Equal("LYD-02", local.RegionId);
        Assert.Equal("ARV-02", restored.Event(local.CauseId!)!.RegionId);
    }

    [Fact]
    public void RejectsDuplicateFoodRoutesAtImport()
    {
        var scenario = Scenario();
        var market = scenario.FoodMarket!;
        var path = Path.Combine(_directory.FullName, "invalid.json");
        using (var stream = File.Create(path))
        {
            JsonSerializer.Serialize(stream, scenario with { FoodMarket = market with { Links = market.Links.Add(market.Links[0]) } },
                ScenarioLoader.JsonOptions);
        }
        Assert.Throws<InvalidDataException>(() => ScenarioLoader.Load(path));
    }

    [Theory]
    [InlineData(4.25, 1, .25)]
    [InlineData(4, 1, 0)]
    [InlineData(8, .15, .15)]
    [InlineData(8, 0, 0)]
    public void AdvancePurchasesRespectCurrentOrdersFutureConsumptionAndOpenRoutes(
        double supplierStock, double capacity, double expectedReserve)
    {
        var world = new WorldEngine(Scenario()).Create();
        var regions = world.Regions.Take(3).Select((r, i) => r with
        {
            FoodStock = i switch { 0 => supplierStock, 1 => 0, _ => 1 }
        }).ToArray();
        var index = regions.Select((r, i) => (r.Id, i)).ToDictionary();
        var profiles = regions.Select(r => new StapleRegion(r.Id, 1, 12, 4, r.FoodStock));
        var market = new FoodMarketDefinition(1, [.. profiles],
            [new(regions[0].Id, regions[1].Id, 1), new(regions[0].Id, regions[2].Id, 1)], null);
        var month = new DateOnly(2000, 1, 1);
        var food = new FoodMarket(market, index, month, regions.ToDictionary(r => r.Id, _ => 100L));
        var settlement = food.Close(world with { Regions = [.. regions] }, month, false,
            stapleCapacities: [1, capacity], populationChanges: new Dictionary<string, long>());
        CloseEnough(1, settlement.Market.Flows[0].Delivered);
        CloseEnough(expectedReserve, settlement.Market.Flows[1].Delivered);
        CloseEnough(1 + expectedReserve, settlement.Supplies[0]!.Value.Exports);
        CloseEnough(expectedReserve, settlement.Supplies[2]!.Value.Imports);
        CloseEnough(1, settlement.Market.UnitPriceUsd);
    }

    [Fact]
    public void CultivationRespondsToLastYearsReservesAndSurvivesLegacySaves()
    {
        CloseEnough(1.015, FoodMarket.NextCultivation(1, 0));
        CloseEnough(1.085, FoodMarket.NextCultivation(1, 0, .8));
        CloseEnough(1, FoodMarket.NextCultivation(1, 2.75, .8));
        CloseEnough(1.5, FoodMarket.NextCultivation(1.49, 0, .8));
        CloseEnough(1, FoodMarket.NextCultivation(1, 2.75));
        CloseEnough(.95, FoodMarket.NextCultivation(1, 18));
        CloseEnough(.1, FoodMarket.NextCultivation(.1, 18));
        CloseEnough(1.5, FoodMarket.NextCultivation(1.5, 0));
        var options = ScenarioLoader.JsonOptions;
        var legacy = JsonSerializer.Deserialize<FoodAccounts>("""{"demand":1,"closingStock":2}""", options)!;
        CloseEnough(1, legacy.Cultivation);
        CloseEnough(0, legacy.ImportedStock);
        CloseEnough(0, legacy.FarmIncome);
        CloseEnough(0, legacy.LastHarvestLoss);
        var actual = legacy with { Cultivation = 1.1, ImportedStock = 1, LastHarvestLoss = .2, FarmIncome = .05 };
        Assert.Equal(actual, JsonSerializer.Deserialize<FoodAccounts>(JsonSerializer.Serialize(actual, options), options));
    }

    [Fact]
    public void ImportedStocksDoNotGenerateLocalFarmIncomeInALaterMonth()
    {
        var scenario = Scenario();
        var engine = new WorldEngine(scenario with
        {
            Countries = [.. scenario.Countries.Select(c => c with { OpeningDemand = new(.6, .2, .02, .2) })]
        });
        var first = Advance(engine, scenario.Start.AddMonths(1));
        var target = Region(first, "LYD-02");
        var supplied = target with
        {
            Accounts = target.Accounts! with { Food = Food(first, target.Id) with { ImportedStock = target.FoodStock } }
        };
        var world = first with { Regions = first.Regions.Replace(target, supplied) };
        while (world.Date < first.Date.AddMonths(1)) world = engine.Advance(world, true);
        var sales = Food(world, target.Id);
        Assert.True(sales.Consumed > 0);
        CloseEnough(sales.ClosingStock, sales.ImportedStock);
        CloseEnough(0, sales.FarmIncome);
        Assert.True(Food(world, "ARV-02").FarmIncome > 0);
    }

    [Fact]
    public void WorldUpdatesCultivationOnlyAtTheNextHarvest()
    {
        var scenario = Scenario() with { GlobalCalibration = true, RandomEvents = [] };
        var engine = new WorldEngine(scenario);
        var world = engine.Create();
        var next = SettlementDate.AddYears(1);
        while (world.Date < next)
        {
            if (world.Date.Day == 1)
            {
                CloseEnough(1, FoodOrOpening(world));
                if (world.Date >= SettlementDate) CloseEnough(.9, Food(world, "ARV-02").LastHarvestLoss);
            }
            world = engine.Advance(world, true);
        }
        var crop = Food(world, "ARV-02");
        // The previous 90% crop loss exhausted stocks. The ordinary 1.5%
        // response is supplemented by the capped 12% planting response.
        CloseEnough(1.135, crop.Cultivation);
        CloseEnough(0, crop.LastHarvestLoss);
        CloseEnough(14 * 1.0125 * crop.Cultivation, crop.Harvest);
        var following = next.AddMonths(1);
        while (world.Date < following) world = engine.Advance(world, true);
        CloseEnough(crop.Cultivation, Food(world, "ARV-02").Cultivation);
        CloseEnough(0, Food(world, "ARV-02").Harvest);
        CloseEnough(1, Food(world, "LYD-02").Cultivation);

        static double FoodOrOpening(WorldState state) => Region(state, "ARV-02").Accounts?.Food?.Cultivation ?? 1;
    }

    private SqliteRunStore Store() => new(Path.Combine(_directory.FullName, "food.db"));
    private static Scenario Scenario() =>
        ScenarioLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "fixtures", "laboratory.json"));

    private static WorldState Advance(WorldEngine engine, DateOnly end)
    {
        var state = engine.Create();
        while (state.Date < end) state = engine.Advance(state, true);
        return state;
    }

    private static RegionState Region(WorldState state, string id) => state.Regions.Single(region => region.Id == id);
    private static FoodAccounts Food(WorldState state, string id) => Region(state, id).Accounts!.Food!;

    private static void CloseEnough(double expected, double actual) =>
        Assert.InRange(Math.Abs(expected - actual), 0, Math.Max(1, Math.Abs(expected)) * 1e-10);

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        foreach (var file in _directory.EnumerateFiles()) file.Delete();
        _directory.Delete();
    }
}
