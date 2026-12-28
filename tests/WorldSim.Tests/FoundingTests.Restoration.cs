using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class FoundingTests
{
    private static WorldState Title(WorldState world, string name, int days = 1)
    {
        var order = world.Constitution!.Order!;
        var former = order.Status(world.Countries[^1].Id)!;
        var title = former with
        {
            Status = name,
            Host = name == "In exile" ? "AUT" : null,
            Since = world.Date.AddDays(days)
        };
        return world with
        {
            Constitution = world.Constitution with { Order = order with { Governments = order.Governments.Replace(former, title) } }
        };
    }

    [Theory]
    [InlineData("Partial recognition")]
    [InlineData("Unrecognized")]
    [InlineData("Independent")]
    [InlineData("Restored")]
    public void RestoredTerritoryAllowsReturnWithoutImplyingASeatInTheGovernment(string status)
    {
        var engine = new WorldEngine(Scenario);
        var world = Presidential.Value;
        var leader = Office(world).Leader;
        var exile = Calendar(engine, Title(world, "In exile"));
        var absent = Office(exile);
        Assert.Equal("exile", absent.Leader.Status);
        Assert.Equal("AUT", absent.Leader.Host);
        Assert.Equal("occupation", absent.Leader.Cause);
        var stale = Calendar(engine, Title(exile, status, -2));
        Assert.Equal("exile", Office(stale).Leader.Status);
        var restored = Calendar(engine, Title(exile, status));
        var home = Office(restored);
        Assert.Equal("opposition", home.Leader.Status);
        Assert.Equal("restored", home.Leader.Cause);
        Assert.Equal(leader.Mandate + 2, home.Leader.Mandate);
        Assert.Null(home.Leader.Host);
        Assert.True(restored.PlayerStates!.Protected(world.Countries[^1].Id));
        Assert.Throws<InvalidOperationException>(() => engine.Govern(restored, Submit(world, "tax", value: 15)));
        Assert.Equal("exile", Office(Calendar(engine, Title(exile, "Dissolved"))).Leader.Status);
        var coup = ChangeOffice(exile, absent with { Leader = absent.Leader with { Cause = "coup" } });
        Assert.Equal("exile", Office(Calendar(engine, Title(coup, status))).Leader.Status);
    }

    [Fact]
    public void RestoredCrownContinuesAnUninterruptedReignWithoutConsumingAnElection()
    {
        var engine = new WorldEngine(Scenario);
        var (world, _) = Found(engine, Prague with { Form = "absolute" });
        var king = Office(world).Leader;
        var exile = Calendar(engine, Title(world, "In exile"));
        var restored = Calendar(engine, Title(exile, "Partial recognition"));
        var back = Office(restored).Leader;
        Assert.Equal("office", back.Status);
        Assert.Equal("restored", back.Cause);
        Assert.Equal(king.Elected, back.Elected);
        Assert.Equal(king.Acceded, back.Acceded);
        Assert.Equal(king.Generation, back.Generation);
        Assert.Equal("absolute", back.Form);
        Assert.Equal("restored", Office(restored).Terms[^1].Entry);
    }
}
