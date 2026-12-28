using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class FoundingTests
{
    [Theory]
    [InlineData("parliament", true)]
    [InlineData("junta", false)]
    [InlineData("parliamentCrown", true)]
    public void ConstitutionalReformAppliesTheNewOfficeAndPreservesTheOriginalSettlement(string target, bool elections)
    {
        var world = Presidential.Value;
        var engine = new WorldEngine(Scenario);
        var original = Assert.Single(world.PlayerStates!.States);
        var motion = Submit(world, "reform", target, "law", confirm: true);
        var filing = engine.Govern(world, motion);
        var voted = Calendar(engine, filing.World, 8);
        var statute = Assert.Single(Office(voted).Agenda, m => m.Action == "reform");
        Assert.Equal("enacted", statute.Stage);
        Assert.Equal("personal", Office(voted).Leader.Form);
        var enacted = Calendar(engine, voted, 7);
        var player = Assert.Single(enacted.PlayerStates!.States);
        var country = enacted.Countries[^1];
        var actual = country.Institutions!.Government!;
        Assert.Equal(original.Form, player.Form);
        Assert.Equal(original.Charter, player.OriginalCharter);
        Assert.Equal(target, Office(enacted).Leader.Form);
        Assert.Equal(target, FoundingCatalog.GoverningForm(country.Institutions)!.Id);
        Assert.Equal(target == "junta", actual.Military);
        Assert.Equal(target == "parliamentCrown", actual.Monarchy);
        Assert.Equal(elections, actual.Elections != null);
        Assert.Equal(elections, country.NextElection == enacted.Date.AddMonths(6));
        Assert.Equal(elections ? 1 : 0, player.Charter.Chambers);
        Assert.Equal("reform", Office(enacted).Terms[^2].Departure);
        Assert.Equal(Office(world).Leader.Mandate + 1, Office(enacted).Leader.Mandate);
        Assert.Throws<InvalidOperationException>(() => engine.Govern(enacted, motion with { Id = Guid.NewGuid() }));
        Assert.True(Assert.Single(Calendar(engine, enacted).PlayerStates!.States).InOffice);
    }

    [Fact]
    public void RepeatedEconomicAmendmentsKeepTheInitialCharterAndCannotRedistributePrivateAssets()
    {
        var engine = new WorldEngine(Scenario);
        var initial = Presidential.Value;
        var first = initial.PlayerStates!.States[0];
        var before = initial.Countries[^1].Institutions!.Practice.Axes.MarketCoordination;
        WorldState Enact(WorldState world, string option) => Calendar(engine, Calendar(engine,
            engine.Govern(world, Submit(world, "reform", "personal", option, confirm: true)).World, 8), 7);
        var planned = Enact(initial, "planned");
        var market = Enact(planned, "market");
        Assert.Equal("planned", planned.PlayerStates!.States[0].Charter.Economy);
        Assert.Equal("market", market.PlayerStates!.States[0].Charter.Economy);
        Assert.Equal(first.Charter, market.PlayerStates.States[0].OriginalCharter);
        Assert.Equal(before, market.Countries[^1].Institutions!.Practice.Axes.MarketCoordination);
        Assert.True(market.Countries[^1].Institutions!.Laws.Axes.MarketCoordination >
            planned.Countries[^1].Institutions!.Laws.Axes.MarketCoordination);
        Assert.Equal(Office(initial).Leader.Mandate, Office(market).Leader.Mandate);
    }
}
