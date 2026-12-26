using WorldSim.Core;
using WorldSim.Data;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed class TechnologyTests
{
    [Fact]
    public void SettledResearchFundingRaisesTheFrontierOnlyAfterItsResultMatures()
    {
        var engine = new WorldEngine(Fixture());
        var state = Advance(engine, engine.Create(), new(2001, 1, 1));
        Assert.Equal(new SectorTechnology(1, 1), state.Technology!.Frontier);
        Assert.Contains(state.Technology.Countries, item => item.FinancedResults.Industry > item.Knowledge.Industry && item.LastResearchShare > 0);
        var completed = Advance(engine, state, new(2002, 1, 1));
        Assert.True(completed.Technology!.Frontier.Industry > 1);
        Assert.True(completed.Technology.Frontier.Services > 1);
        Assert.All(completed.Regions, item => Assert.InRange(item.TechnologyAdoption!.InUse.Industry, 1, completed.Technology.Frontier.Industry));
    }

    [Fact]
    public void ResearchPlansAreFundedGraduallyAndExpireWithTheMandate()
    {
        var scenario = Fixture();
        var engine = new WorldEngine(scenario);
        var world = Advance(engine, engine.Create(), new(2000, 2, 1));
        var country = world.Countries[0];
        var plan = new CabinetPolicy("Innovation", "Research", world.Date, country.GovernmentTerm, 1, 1, 1.18);
        var data = new CountryObservation(world.Date, country.Id, 10, 1, 1, 1, 50, 0, 0, 1, 0, 0, 0, 1);
        var ages = new AgeStructure(2, 6, 2, .6, .2, .2, 0, 0);
        country = country with
        {
            Development = new(data, ages, plan, null, null, 1, 0, 0, [], 1, .2, .9, .9, 1, 1)
        };
        world = world with { Countries = world.Countries.SetItem(0, country) };
        var first = TechnologyModel.Commitments(country, 0);
        Assert.InRange(first, .014, .015);
        var retained = TechnologyModel.Commitments(country with { GovernmentTerm = country.GovernmentTerm + 1 }, first);
        Assert.InRange(retained, .90 * first, .95 * first);
        Assert.Equal(retained, TechnologyModel.Commitments(country with
        {
            Assembly = new(world.Date, new Dictionary<string, int>(), Caretaker: true)
        }, first));
        var rolling = 0d;
        for (var month = 0; month < 12; month++)
            rolling = TechnologyModel.Commitments(country, rolling);
        Assert.InRange(rolling, .113, .115);
        var model = new TechnologyModel(scenario);
        var monthEnd = model.Close(world, [.. world.Regions], world.Date, [], null, null, []);
        Assert.Equal(first, monthEnd.Countries[0].ResearchAdjustment, 10);
        Assert.True(monthEnd.Countries[0].FundedResearch > world.Technology!.Countries[0].FundedResearch);
        var december = model.Close(world with { Technology = monthEnd }, [.. world.Regions], new(2000, 12, 1), [], null, null, []);
        Assert.Equal(0, december.Countries[0].FundedResearch);
        Assert.Equal(TechnologyModel.Commitments(country, first), december.Countries[0].ResearchAdjustment, 10);
    }

    [Fact]
    public void TradeKnowledgeCrossesOnlyOneLinkInEachAnnualReview()
    {
        var engine = new WorldEngine(Fixture() with { Technology = new(0, 0.12, 1) });
        var opening = engine.Create();
        var previous = opening.Technology!;
        var known = new SectorTechnology(1.5, 1.25);
        var source = previous.Countries[2] with { Knowledge = known };
        var seeded = opening with { Technology = previous with { Frontier = known, Countries = previous.Countries.SetItem(2, source) } };
        var yearOne = Advance(engine, seeded, new(2001, 1, 1));
        Assert.True(yearOne.Technology!.Countries[0].Knowledge.Industry > 1);
        Assert.Equal(1, yearOne.Technology.Countries[1].Knowledge.Industry);
        var yearTwo = Advance(engine, yearOne, new(2002, 1, 1));
        Assert.True(yearTwo.Technology!.Countries[1].Knowledge.Industry > 1);
        Assert.Equal(known, yearTwo.Technology.Frontier);
    }

    [Fact]
    public void OnlyDeliveredTradeCarriesKnowledgeThroughASettlementAndRestart()
    {
        var scenario = Fixture() with
        {
            EnergyLinks = [],
            FoodMarket = null,
            CivilTransport = null,
            IndustrialTrade = [new("VES-01", "LYD-01", 0.01)],
            Technology = new(0, 0.12, 1)
        };
        var engine = new WorldEngine(scenario);
        var opening = engine.Create();
        var technology = opening.Technology!;
        var leader = technology.Countries[2] with { Knowledge = new(1.5, 1.25) };
        var seeded = opening with { Technology = technology with { Countries = technology.Countries.SetItem(2, leader) } };
        var february = Advance(engine, seeded, new(2000, 2, 1));
        Assert.Equal(new TradeContact(1, 2), Assert.Single(february.Technology!.TradeContacts!.Value));
        var json = System.Text.Json.JsonSerializer.Serialize(february, ScenarioLoader.JsonOptions);
        var restored = System.Text.Json.JsonSerializer.Deserialize<WorldState>(json, ScenarioLoader.JsonOptions)!;
        var isolated = new WorldEngine(scenario with { IndustrialTrade = [] });
        var next = Advance(isolated, restored, new(2001, 1, 1));
        Assert.Null(next.Technology!.TradeContacts);
        Assert.True(next.Technology.Countries[1].Knowledge.Industry > 1);
        Assert.Equal(1, next.Technology.Countries[0].Knowledge.Industry);
        Assert.Equal(1, Advance(isolated, seeded, new(2001, 1, 1)).Technology!.Countries[1].Knowledge.Industry);
    }

    private static Scenario Fixture() =>
        ScenarioLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "fixtures", "laboratory.json"));

    private static WorldState Advance(WorldEngine engine, WorldState state, DateOnly through)
    {
        while (state.Date < through) state = engine.Advance(state, false);
        return state;
    }
}
