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

    private static Scenario Fixture() =>
        ScenarioLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "fixtures", "laboratory.json"));

    private static WorldState Advance(WorldEngine engine, WorldState state, DateOnly through)
    {
        while (state.Date < through) state = engine.Advance(state, false);
        return state;
    }
}
