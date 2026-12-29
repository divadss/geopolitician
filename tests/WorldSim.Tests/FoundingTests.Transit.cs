using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class FoundingTests
{
    private static WorldState Treaties(WorldState world, params ForeignAgreement[] agreements)
    {
        var player = world.PlayerStates!.States[0];
        var revised = player with { Diplomacy = player.Diplomacy! with { Treaties = [.. agreements] } };
        return world with { PlayerStates = new(world.PlayerStates.States.Replace(player, revised)) };
    }

    [Fact]
    public void TransitAgreementCanOpenARealRouteButCannotBypassWarOrPortClosures()
    {
        var engine = new WorldEngine(Scenario);
        var (world, player) = Found(engine, Prague);
        var map = Scenario.At(world);
        var network = new InlandTrade(map);
        var access = network.Gateway(world, player.Id);
        Assert.NotNull(access);
        Assert.NotEmpty(access.Value.Port);
        var agreement = new ForeignAgreement("transit", player.Parent, world.Date);
        var linked = Treaties(world, agreement);
        var route = network.Gateway(linked, player.Id);
        Assert.NotNull(route);
        Assert.True(route.Value.Availability > access.Value.Availability);
        Assert.Equal(access, network.Gateway(Treaties(world, agreement with { Ended = world.Date }), player.Id));
        Assert.False(network.Overseas(player.Parent, player.Id));
        Assert.True(network.Overseas("USA", player.Id));
        var transport = linked.CivilTransport!;
        var closed = transport with
        {
            Terminals = [.. transport.Terminals.Select(t => t with { Available = t.Available with { Food = 0 } })]
        };
        Assert.Equal(0, network.Gateway(linked with { CivilTransport = closed }, player.Id)!.Value.Availability);
        Assert.True(StateFrontier.Read(map, linked, player.Id).With(player.Parent)!.Passage);
        var war = engine.Declare(linked, player.Parent, player.Id, null, mandate: "Border dispute");
        Assert.True(StateFrontier.Read(map, war, player.Id).With(player.Parent) is { AtWar: true, Legal: true, Passage: false });
        Assert.True(StateFrontier.Read(map, war, player.Parent).With(player.Id) is { AtWar: true, Legal: true, Passage: false });
        var crossing = Assert.Single(StateFrontier.Read(map, war, player.Id, includeCrossings: true).Crossings!.Value);
        Assert.Equal("war", crossing.Obstacle);
        Assert.Equal(0, network.Gateway(war, player.Id)!.Value.Availability);
        Assert.Equal(route, network.Gateway(linked, player.Id));
    }

    [Fact]
    public void BilateralRestrictionsEndOnTimeAndDoNotInventAnIslandCorridor()
    {
        var engine = new WorldEngine(Scenario);
        var draft = Prague with { Parent = "USA", Region = "US-HI", Name = "Souostroví", Form = "president" };
        var route = Market(Start.Value, draft.Region).Offer.Routes.First(r => r.Obstacle == null);
        var (world, player) = Found(engine, draft with { Route = route.Id }, "PS-ISLAND");
        Assert.Null(new InlandTrade(Scenario.At(world)).Gateway(world, player.Id));
        var restricted = Treaties(world,
            new ForeignAgreement("sanctions", "JPN", world.Date, world.Date.AddDays(1)),
            new ForeignAgreement("embargo", "CAN", world.Date));
        Assert.Contains(BilateralDiplomacy.Key("JPN", player.Id), TransitRoutes.Bilateral(restricted, "sanctions")!);
        Assert.Contains(BilateralDiplomacy.Key(player.Id, "CAN"), TransitRoutes.Bilateral(restricted, "embargo")!);
        Assert.Null(TransitRoutes.Bilateral(restricted with { Date = world.Date.AddDays(1) }, "sanctions"));
        Assert.Null(TransitRoutes.Bilateral(restricted, "transit"));
        Assert.Null(TransitRoutes.Bilateral(Start.Value, "embargo"));
    }
}
