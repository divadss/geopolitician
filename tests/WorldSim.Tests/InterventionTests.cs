using System.Collections.Immutable;
using Microsoft.Data.Sqlite;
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

    private static void DeleteTestDatabase(DirectoryInfo directory)
    {
        var path = Path.Combine(directory.FullName, "test.db");
        using var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, DefaultTimeout = 5 }.ToString());
        SqliteConnection.ClearPool(connection);
        directory.Delete(recursive: true);
    }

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
            var paused = runner.Current;
            var draft = runner.Intervene(a, order, true);
            Assert.NotEmpty(draft.Changes);
            Assert.Same(paused, runner.Current);
            Assert.Empty(db.Spending(a, 0));
            Assert.Throws<InvalidOperationException>(() => runner.Intervene(a, order with { Branch = Guid.NewGuid() }, true));
            Assert.Throws<InvalidOperationException>(() => runner.Intervene(a, order, false));
            runner.Execute(new(Guid.NewGuid(), "play", null));
            var preview = runner.Intervene(a, order, true);
            Assert.Equal(100, accounts.Visit(a, day)!.Credits);
            Assert.Empty(accounts.History(a)!.Payments);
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
            var history = accounts.History(a)!;
            Assert.Equal(100, history.Account.TotalGranted);
            Assert.Equal(100, history.Account.TotalSpent);
            Assert.Equal(0, history.Account.Credits);
            Assert.Equal(1, history.Account.PurchaseCount);
            var paid = Assert.Single(history.Payments);
            Assert.Equal(100, paid.Cost);
            Assert.Equal(receipt.EventId, paid.Receipt.EventId);
            Assert.Equal(receipt.Changes, paid.Receipt.Changes);
            Assert.Equal(second.EventId, Assert.Single(accounts.History(b)!.Payments).Receipt.EventId);
            Assert.Equal(history.Account, Assert.Single(accounts.List(0, 50, "alice")));
            db.ChangeRules(Source.Value.Id, Rules with { Enabled = false });
            Assert.Throws<InvalidOperationException>(() => runner.Intervene(b, order, true));
        }
        finally { DeleteTestDatabase(dir); }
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
        finally { DeleteTestDatabase(dir); }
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
                        Country = code,
                        Direction = direction,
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
                        Assert.Equal(country.Politics!.Parties.First(p => p.Id == order.Party).Name, result.Receipt.PartyName);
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
        Assert.Equal(region.Name, plan.Receipt.RegionName);
        var regional = plan.Receipt.Changes.First(x => x.Metric == "gdp");
        var national = plan.Receipt.Changes.First(x => x.Metric == "HDP země");
        Assert.Equal(regional.After - regional.Before, national.After - national.Before, 6);
        Assert.Single(plan.World.Regions.Where((r, i) => r != state.Regions[i]));
        Assert.Throws<InvalidOperationException>(() => engine.Intervene(state, order with { Version = 2 }, Rules));
        Assert.Throws<InvalidOperationException>(() => engine.Intervene(state, order with { Metric = "support" }, Rules));
    }

    [Fact]
    public void RegionalEditorAndSettlementUseTheSameOpeningWeightsAndCustomPrices()
    {
        var scenario = Source.Value;
        var engine = new WorldEngine(scenario);
        var world = engine.Create();
        const string region = "CZ-10";
        var rules = Rules;
        rules.Prices["satisfaction"] = 75;
        rules.Prices["employment"] = 12_345;
        var prices = InterventionMarket.RegionalPrices(scenario, world, "CZE", region, rules);
        Assert.Equal(75, prices["satisfaction"]);
        Assert.Empty(InterventionMarket.RegionalPrices(scenario, world, "SVK", region, rules));
        foreach (var metric in new[] { "satisfaction", "employment", "perCapita", "gdp" })
        {
            var order = Order(metric) with { Region = region, Direction = -1 };
            var receipt = engine.Intervene(world, order, rules).Receipt;
            var change = receipt.Changes.Single(c => c.Metric == metric);
            var units = InterventionMarket.Catalog[metric].Mode switch
            {
                "factor" => 10 * Math.Log(change.After / change.Before) / Math.Log(1.1),
                "pp" => (change.After - change.Before) * 100,
                _ => change.After - change.Before
            };
            Assert.Equal(-100, units * prices[metric], 6);
        }
        var revised = engine.Intervene(world, Order("population") with { Region = region }, rules).World;
        Assert.Equal(prices, InterventionMarket.RegionalPrices(scenario, revised, "CZE", region, rules));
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

    private static WorldState AwaitDeclaration(WorldEngine engine, WorldState world, out string id)
    {
        var crisis = Assert.Single(world.Security!.OpinionCrises!.Value);
        for (var elapsed = 0; elapsed < 5; elapsed++)
        {
            world = engine.Advance(world, true);
            if (world.Events.SingleOrDefault(e => e.Type == "war_opened" && e.CauseId == crisis.EventId) is not { } entry)
                continue;
            Assert.InRange(world.Date.DayNumber - crisis.Since.DayNumber, 2, 5);
            id = entry.Id;
            return world;
        }
        throw new InvalidOperationException("The sustained diplomatic crisis did not resolve within five days.");
    }

    [Theory]
    [InlineData("USA", "RUS", 11200)]
    [InlineData("RUS", "USA", 10400)]
    public void DistantDeclarationUsesTransportAndConsensualPeaceWithoutTerritorialContact(string from, string to, int cost)
    {
        var scenario = Source.Value;
        var engine = new WorldEngine(scenario);
        var order = Order("opinion", cost) with { Country = from, Partner = to, Direction = -1, ConfirmWar = true };
        var world = engine.Intervene(engine.Create(), order, Rules).World;
        world = AwaitDeclaration(engine, world, out var id);
        DisputeState Episode() => world.Security!.Disputes.Single(d => d.ActiveWarId == id);
        Assert.Empty(Episode().Battles);
        for (var day = 1; day <= 100; day++)
        {
            world = engine.Advance(world, true);
            Assert.Null(Episode().PeaceOn);
            if (day == 1)
            {
                Assert.Equal(0, Episode().Chronicle!.Days);
                var force = world.Security!.Defense.Single(f => f.CountryId == from);
                var roster = ArmyFormations.For(force.Composition!);
                var lifted = roster.Where(g => g.Mission?.Lift != null).ToArray();
                Assert.Contains(lifted, g => g.Mission!.Lift!.Mode == "airport");
                Assert.Contains(lifted, g => g.Mission!.Lift!.Mode == "port");
                Assert.All(lifted, g => Assert.True(g.Mission!.Lift is { Cargo: > 0, Arrived: false }));
                Assert.Equal(roster.Sum(g => g.Personnel), lifted.Sum(g => g.Personnel) +
                    ArmyFormations.LocalPresence(force.Composition!).Sum(p => p.Personnel));
                engine = new WorldEngine(scenario);
                Assert.True(engine.CanRestore(world));
            }
        }
        var episode = Episode();
        Assert.Empty(episode.Battles);
        Assert.True(episode.Chronicle!.Days > 0 && episode.Chronicle.CostUsd > 0);
        Assert.Equal(0, episode.Chronicle.FrontDays);
        Assert.Equal(0, episode.Chronicle.CivilDeaths);
        Assert.True(episode.Campaign!.MaritimeDays > 0);
        Assert.True(episode.Chronicle.ServiceDeaths > 0);
        Assert.True(world.Countries.First(c => c.Id == from).CrisisInvestmentRisk > 0);
        foreach (var unit in world.Security!.Defense.Where(f => f.Composition?.Formations?.Any(g => g.Mission?.Lift != null) == true))
        {
            Assert.Equal(unit.ActivePersonnel, ArmyFormations.RegionalPersonnel(unit).Sum(p => p.Personnel) +
                unit.Composition!.Formations!.Value.Where(g => g.Mission?.Lift != null).Sum(g => g.Personnel));
            Assert.Equal(ArmyFormations.LocalPresence(unit.Composition).Sum(p => p.Personnel),
                world.Security.Stations!.Sites.Where(site => site.Country == unit.CountryId).Sum(site => site.Permanent + site.Temporary));
        }
        // Both delegations now accept. An agreement is recorded once and the detachments return.
        var security = world.Security!;
        world = world with
        {
            Security = security with
            {
                Disputes = security.Disputes.Replace(episode,
            episode with { Chronicle = episode.Chronicle with { Rounds = 10, ConsentA = 100, ConsentB = 100 } })
            }
        };
        var peace = new List<WorldEvent>();
        var returnCost = 0d;
        for (var day = 0; day < 40; day++)
        {
            world = engine.Advance(world, true);
            returnCost = Math.Max(returnCost, world.Security!.Defense.Sum(f => f.Travel?.Accrued.Repatriation ?? 0));
            peace.AddRange(world.Events.Where(e => e.Type == "peace_agreement" && e.CountryId == from && e.PartnerCountryId == to));
        }
        Assert.True(returnCost > 0);
        Assert.Equal(Assert.Single(peace).Date, Episode().PeaceOn);
        Assert.DoesNotContain(world.Security!.Defense.SelectMany(f => f.Composition?.Formations ?? []),
            g => g.Mission?.BattleId == episode.Campaign.Id);
    }

    [Fact]
    public void SimultaneousDeclarationsShareTheDefendingRosterButNotTheSameCostOrContactDay()
    {
        var scenario = Source.Value;
        var engine = new WorldEngine(scenario);
        var world = engine.Declare(engine.Create(), "RUS", "USA", null);
        for (var i = 0; i < 20; i++) world = engine.Advance(world, true);
        world = engine.Declare(world, "CHN", "USA", null);
        var joined = 0;
        for (var i = 0; i < 45; i++)
        {
            world = engine.Advance(world, true);
            joined += world.Events.Count(e => e.Type == "campaign_joined");
            var wars = world.Security!.Disputes.Where(d => d.Campaign?.Defender == "USA").ToArray();
            Assert.Equal(2, wars.Length);
            var group = Assert.Single(wars.Select(d => d.Campaign!.Id).Distinct());
            Assert.All(wars, d => Assert.Equal(2, d.Campaign!.Initiators.Length));
            Assert.True(wars.Count(d => d.Campaign!.Engaged.Length > 0) <= 1);
            var roster = world.Security.Defense.Single(f => f.CountryId == "USA").Composition!.Formations!.Value;
            Assert.Equal(2, roster.Count(g => g.Mission?.BattleId == group));
        }
        Assert.Equal(1, joined);
    }

    [Fact]
    public void QuietDaysAndSeaEncountersDoNotDependOnUnrelatedBattles()
    {
        var scenario = Source.Value;
        var engine = new WorldEngine(scenario);
        var order = Order("opinion", 11200) with { Country = "USA", Partner = "RUS", Direction = -1 };
        var world = AwaitDeclaration(engine, engine.Intervene(engine.Create(), order, Rules).World, out var id);
        var evolution = new ConflictEvolution(scenario.At(world));
        var state = world.Security!;
        var dispute = state.Disputes.Single(d => d.ActiveWarId == id);
        var cell = scenario.Security!.FormationNetwork!.SeaRegions!.Value[0].Id;
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        state = state with
        {
            Disputes = [dispute],
            BattleUpdates = [],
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
        Assert.DoesNotContain(plan.World.Events, e => e.Type == "war_opened");
        var crisis = Assert.Single(plan.World.Events, e => e.Type == "opinion_crisis");
        Assert.Equal(plan.Receipt.EventId, crisis.CauseId);
        Assert.True(engine.CanRestore(plan.World));

        var improved = engine.Intervene(plan.World, order with { Id = Guid.NewGuid(), Direction = 1 }, Rules).World;
        Assert.Null(improved.Security!.OpinionCrises);
        Assert.Contains(improved.Events, e => e.Type == "opinion_crisis_closed" && e.CauseId == crisis.Id);
        for (var day = 0; day < 6; day++) improved = engine.Advance(improved, true);
        Assert.Null(WorldEngine.Pair(Source.Value, improved.Security!, "CZE", "FJI")?.WarSince);

        state = engine.Advance(plan.World, true);
        Assert.Single(state.Security!.OpinionCrises!.Value);
        Assert.Null(WorldEngine.Pair(Source.Value, state.Security!, "CZE", "FJI")?.WarSince);
        Assert.Equal(state.Date, state.Security.Intelligence!.Value.Single(s => s.CountryId == "FJI").ReviewedOn);
        var restoredEngine = new WorldEngine(Source.Value);
        var restored = restoredEngine.RestoreSecurity(state);
        var declarations = new List<WorldEvent>();
        for (var i = 1; i < 33; i++)
        {
            state = engine.Advance(state, true);
            if (i <= 5)
            {
                restored = restoredEngine.Advance(restored, true);
                Assert.Equal(WorldEngine.Pair(Source.Value, state.Security!, "CZE", "FJI")?.WarSince,
                    WorldEngine.Pair(Source.Value, restored.Security!, "CZE", "FJI")?.WarSince);
            }
            declarations.AddRange(state.Events.Where(e => e.Type == "war_opened" && e.CauseId == crisis.Id));
        }
        var declaration = Assert.Single(declarations);
        Assert.InRange(declaration.Date.DayNumber - crisis.Date.DayNumber, 2, 5);
        Assert.Null(state.Security!.OpinionCrises);
        Assert.True(engine.CanRestore(state));
    }
}
