using System.Collections.Immutable;
using System.Text.Json;
using WorldSim.Core;
using WorldSim.Data;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed class WorldProgressTests
{
    private static Scenario Load() => ScenarioLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "scenarios", "00-world.json"));

    [Fact]
    public void SettledWorldBalancesPeopleMaterialsAndInternationalFinance()
    {
        var scenario = Load();
        var engine = new WorldEngine(scenario);
        var world = engine.Create();
        Assert.Null(world.Records);
        var returning = 0L;
        for (int month = 1; month <= 13; month++)
        {
            var prior = world;
            while (world.Date < scenario.Start.AddMonths(month)) world = engine.Advance(world, true);
            var countries = world.Countries;
            if (month == 12) CheckBusinessResearch(scenario, world);
            var reports = countries.Select(c => c.Progress!).ToArray();
            Assert.All(countries, c =>
            {
                var flows = c.EconomyReport!.External;
                // All amounts are in millions of USD. Compare the residual
                // directly within one cent. Rounding each side separately
                // can split adjacent doubles across a half-unit boundary.
                Assert.Equal(flows.InvestmentOutUsd, flows.CurrentUsd + flows.InvestmentInUsd + flows.PortfolioUsd
                    + flows.InterventionUsd + c.Progress!.Finance.NetBorrowingUsd, tolerance: 1e-8);
                if (month >= 12)
                {
                    var annual = c.EconomyReport.History.TakeLast(12).Sum(p => p.Nominal);
                    Assert.Equal(c.Debt / Math.Max(1e-8, annual), c.EconomyReport.Treasury.DebtRatio, 7);
                }
                var ages = c.Development!.Ages;
                Assert.Equal(18, ages.Bands!.Value.Length);
                Assert.Equal((double)c.Development.Observation.Population, ages.Bands.Value.Sum(), .0001);
                Assert.Equal(c.Development.Observation.Population, ages.Children + ages.WorkingAge + ages.Seniors);
                Assert.Equal(world.Date, c.Progress!.Published);
                Assert.InRange(c.EconomyReport!.Households.Poverty, 0, 1);
                Assert.InRange(c.Progress.Reputation, 0, 100);
                Assert.All(c.Progress.Diaspora, x => Assert.InRange(x.Qualified, 0, x.Residents));
                Assert.All(c.Progress.Chains, x => Assert.InRange(x.Capacity, 0, 1));
            });
            Assert.Equal(0, reports.Sum(p => p.SkillBalance), 6);
            returning += reports.SelectMany(p => p.Diaspora).Sum(x => x.Returned);
            var migration = world.Migration!;
            var refugees = migration.Refugees ?? [];
            var abroad = (prior.Migration?.Refugees ?? []).Sum(g => (long)g.Away);
            Assert.Equal(abroad + refugees.Sum(g => (long)g.Arrived - g.Returned), refugees.Sum(g => (long)g.Away));
            Assert.Equal(refugees.Sum(g => g.Arrived), migration.Flows
                .Where(f => f.Id.Contains("/refugee_arrival/", StringComparison.Ordinal)).Sum(f => f.Moved));
            var finance = reports.Select(p => p.Finance).ToArray();
            var programs = finance.SelectMany(f => f.Programs).ToArray();
            Assert.Equal(0, finance.Sum(f => f.NetBorrowingUsd), 6);
            Assert.Equal(programs.Sum(p => p.OutstandingUsd), finance.Sum(f => f.LoanBalanceUsd), 6);
            Assert.Equal(programs.Sum(p => p.GrantUsd), finance.Sum(f => f.AidUsd), 6);
            Assert.Equal(finance.Sum(f => f.HostedUsd), finance.Sum(f => f.ShiftedUsd), 6);
            Assert.Equal(countries.Sum(c => c.EconomyReport!.External.InvestmentInUsd),
                finance.Sum(f => f.Investors.Sum(x => x.NewInvestmentUsd)), .00001);
            for (int k = 0; k < reports[0].Minerals.Length; k++)
            {
                Assert.Equal(reports.Sum(x => x.Minerals[k].Imported), reports.Sum(x => x.Minerals[k].Exported), .001);
                if (month == 1) continue;
                foreach (var (i, progress) in reports.Index())
                {
                    var before = prior.Countries[i].Progress!.Minerals[k];
                    var now = progress.Minerals[k];
                    Assert.Equal(before.Inventory + now.Extracted + now.Imported, now.Inventory + now.Used + now.Exported, .001);
                    Assert.Equal(before.Reserves + now.Discovery, now.Reserves + now.Extracted, .001);
                }
            }
        }
        var chile = world.Countries.Single(c => c.Id == "CHL").Progress!;
        Assert.Contains(chile.Minerals, x => x is { Mineral: "Copper", DocumentedReserves: true, Extracted: > 0 });
        Assert.True(returning > 0);
        Assert.Contains(world.Countries, c => c.Progress!.Finance.AidUsd > 0);
        Assert.Contains(world.Countries, c => c.Progress!.Finance.ShiftedUsd > 0);
        Assert.Contains(world.Countries, c => c.Progress!.Finance.LoanBalanceUsd > 0);
        Assert.Contains(world.Regions, r => r.District!.HealthBurden > 0);
        Assert.True(world.Regions.Select(r => r.District!.Fertility).Distinct().Count() > 100);
        Assert.Contains(world.Records!.Value, x => x.Metric == "Growth streak");
        Assert.All(world.Records.Value, x => Assert.True(x.Achieved <= world.Date));
        var json = JsonSerializer.Serialize(chile, ScenarioLoader.JsonOptions);
        Assert.Equal(json, JsonSerializer.Serialize(JsonSerializer.Deserialize<CountryProgress>(json, ScenarioLoader.JsonOptions), ScenarioLoader.JsonOptions));
    }

    private static void CheckBusinessResearch(Scenario scenario, WorldState world)
    {
        var regions = world.Regions.ToDictionary(r => r.Id);
        foreach (var (id, business) in new[] { ("CZE", .66 / 1.10), ("DEU", 1.67 / 2.39), ("NOR", .90 / 1.62) })
        {
            var results = world.Technology!.Countries.Single(c => c.CountryId == id);
            Assert.True(results.LastResearchShare > 0);
            var output = scenario.Countries.Single(c => c.Id == id).Regions.Select(r => regions[r.Id].Accounts!).ToArray();
            var industrial = output.Sum(a => a.Production.Industry.RealOutput) / output.Sum(a => a.RealGdp);
            var expected = Math.Clamp(.5 + business * (industrial - .5), 0, 1);
            var industryGain = results.FinancedResults.Industry / results.Knowledge.Industry - 1;
            var serviceGain = results.FinancedResults.Services / results.Knowledge.Services - 1;
            Assert.True(industryGain > 0 && serviceGain > 0);
            Assert.Equal(expected, 2 * industryGain / (industryGain + serviceGain) - .65, 8);
        }
    }

    [Fact]
    public void ProlongedFractureEndsTreatyPreferencesWithoutRewritingHistory()
    {
        var scenario = Load();
        var engine = new WorldEngine(scenario);
        var world = engine.Create();
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var blocs = engine.ReviewBlocs(world, world with { Date = world.Date.AddMonths(1) }, events);
        var efta = blocs.Single(b => b.Id == "EFTA");
        var crisis = world with { Blocs = blocs.Replace(efta, efta with { Cohesion = 0, FractureYears = 2 }) };
        var january = world with { Date = world.Date.AddYears(1) };
        var result = engine.ReviewBlocs(crisis, january, events);
        var ended = result.Single(b => b.Id == "EFTA");
        Assert.Equal(january.Date, ended.Dissolved);
        Assert.Empty(ended.Members);
        Assert.Contains("NOR", ended.Former);
        var customs = new CustomsUnion(scenario);
        var norway = world.Countries.IndexOf(world.Countries.Single(c => c.Id == "NOR"));
        var swiss = world.Countries.IndexOf(world.Countries.Single(c => c.Id == "CHE"));
        Assert.Null(customs.Review(january with { Blocs = result }, january.Date, events).Quote(norway, swiss).Agreement);
        Assert.Equal("EFTA", customs.Review(world, world.Date, events).Quote(norway, swiss).Agreement);
    }

    [Fact]
    public void MaterialShortagePropagatesThroughProductionChains()
    {
        var country = new WorldEngine(Load()).Create().Countries[0];
        var full = Enumerable.Range(0, 7).Select(x => new MineralAccount(x.ToString(System.Globalization.CultureInfo.InvariantCulture), 1000, 1, 0, 1, 1, 0, 0, 0, 1, false, false)).ToImmutableArray();
        var scarce = full.SetItem(1, full[1] with { Used = 0 });
        var chains = MaterialMarket.Chains(country, scarce, []);
        Assert.True(chains.Single(c => c.Sector == "Electronics").Capacity < 1);
        Assert.Equal(1, chains.Single(c => c.Sector == "Chemicals").Capacity);
    }

    [Fact]
    public void PovertyVariesContinuouslyWithinQuintiles()
    {
        var poor = PopulationDynamics.Poverty([10, 35, 100, 130, 220]);
        Assert.InRange(poor, .3, .5);
        Assert.True(poor > PopulationDynamics.Poverty([15, 40, 100, 130, 220]));
        Assert.Equal(0, PopulationDynamics.Poverty([10, 10, 10, 10, 10]));
    }
}
