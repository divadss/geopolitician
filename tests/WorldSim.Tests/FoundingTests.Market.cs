using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class FoundingTests
{
    private static readonly StateFlag Flag = new("wedge", "EABE6A", "953E34", "F9F4E3");
    private static StateDraft Prague => new("CZE", "CZ-10", "vote", "parliament", "Vltavská země", Flag);
    private static FoundingMarket Market(WorldState world, string region = "CZ-10") =>
        new(Scenario, world, Prices.Value[region], []);

    [Fact]
    public void QuotesReassessSupportForcesCapitalAndTermsBeforeSpending()
    {
        var world = Start.Value;
        var market = Market(world);
        Assert.True(market.Offer.Isolated);
        Assert.True(market.Offer.Capital);
        Assert.Equal(7589, market.Offer.Garrison);
        var original = market.Quote(Prague, 1);
        Assert.Equal(1000, original.Credits);
        Assert.Equal("Premiér", original.Role);
        var coup = Prague with { Route = "coup", Form = "personal" };
        var military = market.Quote(coup, 1);
        Assert.Equal(1750, military.Credits);
        Assert.Equal("Diktátor", military.Role);
        Assert.True(military.Risk > original.Risk);
        Assert.InRange(market.Ratify(military, "X01").Terms.Volunteers, 1, market.Offer.Garrison - 1);
        Assert.Throws<InvalidOperationException>(() => market.Quote(Prague with { Charter = new(Chambers: 0) }, 1));
        Assert.Throws<InvalidOperationException>(() => market.Quote(Prague with { Charter = new(Capital: "Elsewhere") }, 1));
        Assert.Throws<InvalidOperationException>(() => market.Quote(Prague with { Route = "peace" }, 1));
        Assert.Throws<InvalidOperationException>(() => market.Quote(Prague with { Name = "Germany" }, 1));
        var withdrawn = world with { Security = world.Security! with { Defense = [] } };
        Assert.Throws<InvalidOperationException>(() => Market(withdrawn).Quote(coup, 1));
        Assert.Equal(original, Market(withdrawn).Quote(Prague, 1));
        Assert.NotNull(Market(world, Scenario.Countries.Single(c => c.Id == "MCO").Regions.Single().Id).Offer.Obstacle);
    }

    [Fact]
    public void ReservedLandAndNewTerritoryRejectBothDirectionsAndConnectingServices()
    {
        var engine = new WorldEngine(Scenario);
        var market = Market(Start.Value);
        var signup = market.Ratify(market.Quote(Prague, 1), "NEW");
        var pending = Start.Value with { PlayerStates = new([signup]) };
        var order = new InterventionOrder(Guid.NewGuid(), Guid.NewGuid(), "CZE", "population", 100, 1, 1, "CZ-10");
        Assert.NotNull(Market(pending).Offer.Obstacle);
        Assert.Throws<InvalidOperationException>(() => engine.Intervene(pending, order, new(true, 1, [])));
        var founded = pending with { PlayerStates = new([signup with { Id = "CZE", Status = "Founded", Parent = "OLD" }]) };
        var relation = order with { Metric = "opinion", Region = null, Partner = "SVK", Direction = -1 };
        Assert.Throws<InvalidOperationException>(() => engine.Intervene(founded, relation, new(true, 1, [])));
        Assert.Throws<InvalidOperationException>(() => engine.Intervene(founded,
            relation with { Metric = "trust", Country = "SVK", Partner = "CZE" }, new(true, 1, [])));
        var incoming = Scenario.Tourism!.Links.Index().First(x => x.Item.ToRegionId == "CZ-10" &&
            !x.Item.FromRegionId.StartsWith("CZ-", StringComparison.Ordinal));
        var seats = order with
        {
            Country = "OTHER",
            Metric = "seats",
            Region = incoming.Item.FromRegionId,
            Target = InterventionMarket.RouteKey(incoming.Index, incoming.Item)
        };
        Assert.True(PlayerProtection.Blocks(Scenario, founded, seats));
        Assert.False(PlayerProtection.Territory(Scenario, founded, "AT-9"));
        var changed = founded with
        {
            Security = founded.Security! with
            {
                Administration = [new("AT-9", "AUT", "CZE", "CZE", "treaty", founded.Date, "Agreement", "CZE")]
            }
        };
        Assert.True(PlayerProtection.Territory(Scenario, changed, "AT-9"));
        Assert.False(PlayerProtection.Blocks(Scenario, founded, order with { Country = "AUT", Region = "AT-9" }));
    }
}
