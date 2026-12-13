using System.Collections.Immutable;
using WorldSim.Application;
using WorldSim.Core;
using WorldSim.Data;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed class InterventionTests
{
    private static readonly Lazy<Scenario> Source = new(() =>
        ScenarioLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "scenarios", "00-world.json")));
    private static InterventionPolicy Rules => new(true, 1, []);
    private static InterventionOrder Order(string metric, long credits = 100) =>
        new(Guid.NewGuid(), Guid.NewGuid(), "CZE", metric, credits, 1, 1);

    [Fact]
    public void OneDebitAndWorldUpdateSurviveRetriesAndRestart()
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            using var db = new SqliteRunStore(Path.Combine(dir.FullName, "test.db"));
            var accounts = new SqliteAccountStore(db);
            var day = new DateOnly(2026, 12, 12);
            var a = accounts.SignIn("test", "1", "Alice", DateTimeOffset.UtcNow, day);
            var b = accounts.SignIn("test", "2", "Bob", DateTimeOffset.UtcNow, day);
            var runner = new WorldRunner(Source.Value, db, TimeProvider.System);
            var order = Order("support") with { Branch = runner.Current.BranchId };
            runner.Execute(new(Guid.NewGuid(), "pause", null));
            Assert.Throws<InvalidOperationException>(() => runner.Intervene(a, order, false));
            runner.Execute(new(Guid.NewGuid(), "play", null));
            var preview = runner.Intervene(a, order, true);
            Assert.Equal(100, accounts.Visit(a, day)!.Credits);
            var receipt = runner.Intervene(a, order, false);
            Assert.Equal(preview.Changes, receipt.Changes);
            Assert.Equal(receipt.EventId, runner.Intervene(a, order, false).EventId);
            Assert.Equal(0, accounts.Visit(a, day)!.Credits);
            Assert.Throws<InvalidOperationException>(() => runner.Intervene(a, order with { Id = Guid.NewGuid() }, false));
            var second = runner.Intervene(b, order, false);
            Assert.Equal(receipt.Changes[0].After, second.Changes[0].Before);
            var reload = new WorldRunner(Source.Value, db, TimeProvider.System);
            Assert.Equal(second.Revision, reload.Current.World.Revision);
            Assert.Equal(second.Changes[0].After, reload.Current.World.Countries.First(c => c.Id == "CZE").GovernmentSupport);
            Assert.Equal(2, db.PlayerEvents(order.Branch, "CZE", second.Date, 0).Count);
            Assert.Single(db.Spending(a, 0));
            db.ChangeRules(Source.Value.Id, Rules with { Enabled = false });
            Assert.Throws<InvalidOperationException>(() => runner.Intervene(b, order, true));
        }
        finally { dir.Delete(true); }
    }

    [Fact]
    public async Task ConcurrentPaymentsCannotOverdrawAndPaidOpeningStocksSurviveLoading()
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            using var db = new SqliteRunStore(Path.Combine(dir.FullName, "test.db"));
            var accounts = new SqliteAccountStore(db);
            var day = new DateOnly(2026, 12, 12);
            var id = accounts.SignIn("test", "1", "Alice", DateTimeOffset.UtcNow, day);
            var runner = new WorldRunner(Source.Value, db, TimeProvider.System);
            runner.Execute(new(Guid.NewGuid(), "play", null));
            var order = Order("food") with { Branch = runner.Current.BranchId };
            var results = await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => Task.Run(() =>
            {
                try { return runner.Intervene(id, order with { Id = Guid.NewGuid() }, false); }
                catch (InvalidOperationException) { return null; }
            })));
            Assert.Single(results, item => item != null);
            Assert.Equal(0, accounts.Visit(id, day)!.Credits);
            var saved = runner.Current.World.Regions.Select(r => r.FoodStock).ToArray();
            var restored = new WorldRunner(Source.Value, db, TimeProvider.System);
            Assert.Equal(saved, restored.Current.World.Regions.Select(r => r.FoodStock));
            for (var i = 1; i <= 3; i++) accounts.Visit(id, day.AddDays(i));
            var purchase = Order("population", 300) with { Branch = runner.Current.BranchId };
            var result = runner.Intervene(id, purchase, false);
            Assert.Equal(300, result.Order.Credits);
            Assert.Equal(0, accounts.Visit(id, day.AddDays(3))!.Credits);
            Assert.Throws<InvalidOperationException>(() => runner.Intervene(id, purchase with { Direction = -1 }, false));
        }
        finally { dir.Delete(true); }
    }

    [Fact]
    public void PerCapitaSharesTheCostAndSmallOrdersAccumulate()
    {
        var engine = new WorldEngine(Source.Value);
        var world = engine.Create();
        var changes = engine.Intervene(world, Order("perCapita", 100000), Rules).Receipt.Changes;
        double Ratio(string key)
        {
            var c = changes.Single(x => x.Metric == key);
            return c.After / c.Before;
        }
        Assert.Equal(1.1, Ratio("perCapita"), 8);
        Assert.Equal(Math.Sqrt(1.1), Ratio("gdp"), 5);
        Assert.Equal(1 / Math.Sqrt(1.1), Ratio("population"), 5);
        var repeated = world;
        for (var i = 0; i < 11; i++) repeated = engine.Intervene(repeated, Order("population"), Rules).World;
        var once = engine.Intervene(world, Order("population", 1100), Rules).World;
        Assert.Equal(once.Security!.PlayerEffects!.Values.Sum(e => e.Population),
            repeated.Security!.PlayerEffects!.Values.Sum(e => e.Population));
        Assert.Throws<InvalidOperationException>(() => engine.Intervene(world, Order("population", -1), Rules));
        Assert.Throws<InvalidOperationException>(() => engine.Intervene(world, Order("population") with { Region = "FJI" }, Rules));
    }

    [Fact]
    public void CatalogCanBeUsedInSettledEconomiesWithoutBreakingTheNextMonth()
    {
        var engine = new WorldEngine(Source.Value);
        var world = engine.Create();
        for (var i = 0; i < 32; i++) world = engine.Advance(world, true);
        var missing = new List<string>();
        foreach (var metric in InterventionMarket.Catalog.Keys.Order(StringComparer.Ordinal))
        {
            var applied = false;
            foreach (var code in new[] { "CZE", "NGA", "USA", "CHN", "FJI" })
            {
                var country = world.Countries.First(c => c.Id == code);
                foreach (var direction in new[] { 1, -1 })
                {
                    var order = Order(metric) with
                    {
                        Country = code, Direction = direction,
                        Party = metric == "party" ? country.Politics?.Parties.FirstOrDefault()?.Id : null,
                        Partner = metric is "trust" or "opinion" ? "JPN" : null
                    };
                    InterventionPlan result;
                    try { result = engine.Intervene(world, order, Rules); }
                    catch (InvalidOperationException) { continue; }
                    Assert.Contains(result.Receipt.Changes, change => change.Metric == metric);
                    Assert.All(result.Receipt.Changes, c => Assert.True(double.IsFinite(c.After) && c.After != c.Before));
                    world = result.World;
                    if (metric == "party")
                    {
                        var life = world.Countries.First(c => c.Id == code).Politics!;
                        Assert.Equal(100, life.Parties.Sum(p => p.Support), 7);
                        Assert.Equal(100, life.Parties.Sum(p => p.Poll), 7);
                    }
                    applied = true;
                    break;
                }
                if (applied) break;
            }
            if (!applied) missing.Add(metric);
        }
        Assert.Empty(missing);
        for (var i = 0; i < 31; i++) world = engine.Advance(world, true);
        Assert.True(engine.CanRestore(world));
        Assert.All(world.Regions, r => Assert.True(double.IsFinite(r.RealOutput) && r.RealOutput >= 0));
    }

    [Fact]
    public void RegionChangesRollUpToCountryAndLeaveOtherRegionsAlone()
    {
        var engine = new WorldEngine(Source.Value);
        var state = engine.Create();
        var region = Source.Value.Countries.First(c => c.Id == "CZE").Regions[0];
        var order = Order("gdp") with { Region = region.Id };
        var plan = engine.Intervene(state, order, Rules);
        var regional = plan.Receipt.Changes.First(x => x.Metric == "gdp");
        var national = plan.Receipt.Changes.First(x => x.Metric == "HDP země");
        Assert.Equal(regional.After - regional.Before, national.After - national.Before, 6);
        Assert.Single(plan.World.Regions.Where((r, i) => r != state.Regions[i]));
        Assert.Throws<InvalidOperationException>(() => engine.Intervene(state, order with { Version = 2 }, Rules));
        Assert.Throws<InvalidOperationException>(() => engine.Intervene(state, order with { Metric = "support" }, Rules));
    }

    [Fact]
    public void OneGrantProducesSmallChangesEvenInTheSmallestRegions()
    {
        var scenario = Source.Value;
        var engine = new WorldEngine(scenario);
        var world = engine.Create();
        foreach (var id in new[] { "USA", "CHN", "CZE", "NGA", "FJI" })
        {
            var country = scenario.Countries.First(c => c.Id == id);
            foreach (var metric in new[] { "gdp", "population", "satisfaction" })
            {
                var region = country.Regions.Where(r => r.Population > 0 && r.MonthlyOutputMillions > 0)
                    .MinBy(r => metric == "gdp" ? r.MonthlyOutputMillions : r.Population)!;
                var order = Order(metric) with { Country = id, Region = region.Id };
                var plan = engine.Intervene(world, order, Rules);
                var c = plan.Receipt.Changes.First(x => x.Metric == metric || x.Metric == "Zbytek populace");
                var step = metric == "satisfaction" || c.Metric == "Zbytek populace" ? c.After - c.Before :
                    (c.After - c.Before) / c.Before * 100;
                Assert.InRange(step, double.Epsilon, metric == "population" ? 1 + 50d / region.Population : 1);
            }
        }
    }

    [Theory]
    [InlineData("USA", "RUS", 11200)]
    [InlineData("RUS", "USA", 10400)]
    public void DistantDeclarationIsSettledOnceWithoutInventingTerritorialContact(string from, string to, int cost)
    {
        var scenario = Source.Value;
        var engine = new WorldEngine(scenario);
        var order = Order("opinion", cost) with { Country = from, Partner = to, Direction = -1, ConfirmWar = true };
        var world = engine.Intervene(engine.Create(), order, Rules).World;
        var id = Assert.Single(world.Events, e => e.Type == "war_opened").Id;
        DisputeState Episode() => world.Security!.Disputes.Single(d => d.ActiveWarId == id);
        Assert.Empty(Episode().Battles);
        var peace = new List<WorldEvent>();
        double risk = 0;
        for (var day = 1; day <= 100; day++)
        {
            world = engine.Advance(world, true);
            peace.AddRange(world.Events.Where(e => e.Type == "peace_agreement" &&
                e.CountryId == from && e.PartnerCountryId == to));
            if (day <= 90) Assert.Null(Episode().PeaceOn);
            if (day == 31)
            {
                var history = Episode().Chronicle!;
                Assert.Equal(31, history.QuietDays);
                Assert.Equal("Peace talks", history.Phase);
                risk = world.Countries.First(c => c.Id == from).CrisisInvestmentRisk;
                Assert.InRange(risk, .001, .02);
                Assert.Equal(risk, world.Countries.First(c => c.Id == to).CrisisInvestmentRisk, 8);
                engine = new WorldEngine(scenario);
                Assert.True(engine.CanRestore(world));
            }
        }
        var settled = Episode();
        Assert.Equal(scenario.Start.AddDays(91), Assert.Single(peace).Date);
        Assert.Equal(peace[0].Date, settled.PeaceOn);
        Assert.Equal("De-escalation", settled.Chronicle!.Agreement!.Terms);
        Assert.Equal(0, settled.Chronicle.Days);
        Assert.Equal(0, settled.Chronicle.CostUsd);
        Assert.Null(settled.Chronicle.FirstContact);
        Assert.True(world.Countries.First(c => c.Id == from).CrisisInvestmentRisk < risk);
        Assert.DoesNotContain(BilateralDiplomacy.Key(from, to), world.Security!.Disputes
            .Where(d => d.PeaceOn == null && d.WarSince != null).Select(d => BilateralDiplomacy.Key(d.SideA, d.SideB)));
    }

    [Fact]
    public void QuietDaysAndSeaEncountersDoNotDependOnUnrelatedBattles()
    {
        var scenario = Source.Value;
        var engine = new WorldEngine(scenario);
        var order = Order("opinion", 11200) with { Country = "USA", Partner = "RUS", Direction = -1 };
        var world = engine.Intervene(engine.Create(), order, Rules).World;
        var evolution = new ConflictEvolution(scenario.At(world));
        var state = world.Security!;
        var dispute = state.Disputes.Single(d => d.ActiveWarId == world.Events.Last().Id);
        var cell = scenario.Security!.FormationNetwork!.SeaRegions!.Value[0].Id;
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        state = state with
        {
            Disputes = [dispute], BattleUpdates = [],
            Defense = [.. state.Defense.Where(f => f.CountryId is "USA" or "RUS")
                .Select(f => f with { Composition = f.Composition! with
                    { Presence = [new(cell, MilitaryBranch.Navy, 1)] } })]
        };
        state = evolution.Record(state, state, world.Date.AddDays(1), events);
        state = evolution.Record(state, state, world.Date.AddDays(2), events);
        var atSea = Assert.Single(state.Disputes).Chronicle!;
        Assert.Equal("Maritime encounter", atSea.Phase);
        Assert.Equal(2, atSea.SeaContactDays);
        Assert.Single(events, e => e.Type == "maritime_encounter");
        var away = state with { Defense = [state.Defense[0]] };
        var after = evolution.Record(state, away, world.Date.AddDays(3), events);
        var quiet = Assert.Single(after.Disputes).Chronicle!;
        Assert.Equal("Diplomatic standoff", quiet.Phase);
        Assert.Equal(3, quiet.QuietDays);
        Assert.Equal(2, quiet.SeaContactDays);
        Assert.Equal(0, quiet.FrontDays);
        Assert.Equal(0, quiet.ServiceDeaths);
        Assert.Equal(0, quiet.CivilDeaths);
    }

    [Fact]
    public void DirectedOpinionAtMinusOneHundredCreatesOneRestorableWarEvenAcrossOceans()
    {
        var engine = new WorldEngine(Source.Value);
        var state = engine.Create();
        var key = BilateralDiplomacy.Key("CZE", "FJI");
        var relations = state.Security!.DiplomaticRelations ?? ImmutableDictionary<string, BilateralScore>.Empty;
        state = state with { Security = state.Security with { DiplomaticRelations = relations.SetItem(key, new(-99, 15)) } };
        var order = Order("opinion") with { Partner = "FJI", Direction = -1 };
        var plan = engine.Intervene(state, order, Rules);
        Assert.True(plan.Receipt.DeclaresWar);
        Assert.Equal(new BilateralScore(-100, 15), plan.World.Security!.DiplomaticRelations![key]);
        Assert.Single(plan.World.Events, e => e.Type == "war_opened");
        Assert.True(engine.CanRestore(plan.World));
        state = plan.World;
        for (var i = 0; i < 33; i++) state = engine.Advance(state, true);
        Assert.True(engine.CanRestore(state));
    }
}
