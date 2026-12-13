using System.Text.Json;
using WorldSim.Core;
using WorldSim.Data;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed class SocietyTests
{
    private static Scenario Load() => ScenarioLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "scenarios", "00-world.json"));

    private static WorldState Month(WorldEngine engine, WorldState world)
    {
        var date = world.Date.AddMonths(1);
        while (world.Date < date) world = engine.Advance(world, true);
        return world;
    }

    [Fact]
    public void UrbanAnchorsAndDelegatedSpendingSurviveTheFirstClose()
    {
        var scenario = Load();
        var czechia = scenario.Countries.Single(c => c.Id == "CZE");
        var urban = czechia.Regions.Sum(r => r.Population * r.OpeningUrban!.Value) / czechia.Regions.Sum(r => r.Population);
        Assert.Equal(.740038256456769, urban, 8);
        var engine = new WorldEngine(scenario);
        var opening = engine.Create();
        var first = Month(engine, opening);
        Assert.All(opening.Countries, c => Assert.Null(c.Society));
        Assert.All(first.Countries, c =>
        {
            var s = Assert.IsType<Society>(c.Society);
            Assert.Equal(first.Date, s.Published);
            Assert.Equal(1, s.Strata.Sum(g => g.Share), 8);
            Assert.Equal(3, s.Strata.Length);
            Assert.True(s.Strata[0].Opportunity <= s.Strata[2].Opportunity);
            Assert.InRange(s.BusinessConfidence, 0, 100);
            Assert.InRange(s.Mobility, 0, 1);
            Assert.Contains(first.Events, e => e.Id == s.DecisionId && e.CountryId == c.Id);
        });
        Assert.All(first.Regions, r =>
        {
            var local = Assert.IsType<Community>(r.Community);
            Assert.InRange(local.LocalBudget, 0, r.Accounts!.Production.PublicServices);
            Assert.InRange(local.Water, 0, 1);
            Assert.InRange(local.Urban, 0, 1);
        });
        var residents = first.Countries.Sum(c => c.Development!.Observation.Population);
        Assert.InRange(first.Countries.Sum(c => c.Society!.Urban * c.Development!.Observation.Population) / residents, .45, .49);
        var ids = czechia.Regions.Select(r => r.Id).ToHashSet();
        Assert.Equal(first.Regions.Where(r => ids.Contains(r.Id)).Sum(r => r.Community!.LocalBudget),
            first.Countries.Single(c => c.Id == "CZE").Society!.LocalBudget, 6);
    }

    [Fact]
    public void AgreementTermsUseTheAcceptanceDateAndVaryByPairAndTopic()
    {
        var date = new DateOnly(2002, 1, 1);
        var terms = Enumerable.Range(1, 40).Select(i =>
            WorldEngine.AgreementMonths(2000, date, $"pair-{i}", "Food security")).ToArray();
        Assert.All(terms, months => Assert.InRange(months, 9, 26));
        Assert.True(terms.Distinct().Count() > 5);
        Assert.Equal(terms[0], WorldEngine.AgreementMonths(2000, date, "pair-1", "Food security"));
        Assert.InRange(WorldEngine.AgreementMonths(2000, date, "pair-1", "Energy security"), 24, 41);
    }

    [Fact]
    public void NegotiationsAreLinkedAndPriorConfidenceAffectsTheFollowingClose()
    {
        var scenario = Load();
        var engine = new WorldEngine(scenario);
        var first = Month(engine, engine.Create());
        var second = Month(engine, first);
        Assert.NotEmpty(first.Forums!.Value);
        Assert.Contains(second.Countries, c => c.Society?.Talks?.Stage == "In force");
        var proposals = first.Events.Where(e => e.Type == "negotiation").ToDictionary(e => e.Id);
        Assert.NotEmpty(proposals);
        Assert.True(proposals.Count < first.Countries.Count(c => c.Development?.Interest != null));
        Assert.Contains(second.Countries, c => c.Society?.Talks is { Stage: "In force" } agreement &&
            agreement.Opened == first.Date && agreement.Updated == second.Date);
        Assert.Contains(second.Events, e => e.Type == "negotiation" && e.CauseId != null &&
            proposals.TryGetValue(e.CauseId, out var cause) && cause.CountryId == e.CountryId);
        Assert.All(second.Countries, c =>
        {
            var s = c.Society!;
            Assert.All(s.Relations, r => Assert.NotEqual(c.Id, r.Partner));
            Assert.InRange(s.Resources, 0, 1);
        });
        var replay = Month(new WorldEngine(scenario), first);
        Assert.Equal(JsonSerializer.Serialize(second.Countries.Select(c => c.Society)),
            JsonSerializer.Serialize(replay.Countries.Select(c => c.Society)));
        var lower = Month(engine, first with
        {
            Countries = [.. first.Countries.Select(c => c with
            {
                Society = c.Society! with { EnterpriseInvestment = .8, Consumption = .95 }
            })]
        });
        Assert.True(lower.Regions.Sum(r => r.Accounts!.Expenditure.FixedInvestment) <
            second.Regions.Sum(r => r.Accounts!.Expenditure.FixedInvestment));
        Assert.NotEqual(first.Regions[0].Community!.Rainfall, second.Regions[0].Community!.Rainfall);
    }
}
