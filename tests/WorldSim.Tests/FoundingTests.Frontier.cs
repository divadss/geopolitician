using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class FoundingTests
{
    private static WorldState Administration(WorldState world, string region, string original, string holder, bool cession)
    {
        var entry = new RegionalAdministration(region, original, holder, holder, "peace/" + region, world.Date,
            "agreement", cession ? holder : null);
        return world with { Security = world.Security! with { Administration = (world.Security.Administration ?? []).Add(entry) } };
    }

    [Theory]
    [InlineData("DEU")]
    [InlineData("AUT")]
    public void OnlySovereignTransferCreatesANewDiplomaticBorder(string neighbor)
    {
        var engine = new WorldEngine(Scenario);
        var (world, player) = Found(engine, Prague);
        var map = Scenario.At(world);
        var adjacent = StateFrontier.Read(map, world, player.Parent).With(neighbor)!.Across;
        var source = StateFrontier.Read(map, world, neighbor).With(player.Parent)!.Across[0];
        var occupation = new RegionalOccupation(source, player.Parent, player.Id, "conflict", "war", "clash", world.Date);
        var occupied = world with { Security = world.Security! with { Occupations = [occupation] } };
        Assert.Null(StateFrontier.Read(map, occupied, player.Id).With(neighbor));
        var leased = Administration(world, source, player.Parent, player.Id, false);
        var frontier = StateFrontier.Read(Scenario, leased, player.Id);
        Assert.True(frontier.With(neighbor)!.Civil);
        Assert.False(frontier.With(neighbor)!.Legal);
        Assert.False(frontier.With(neighbor)!.Passage);
        var district = frontier.Districts.Single(d => d.Region == source);
        Assert.Equal(player.Id, district.Treasury);
        Assert.Equal(player.Parent, district.Sovereign);
        var ceded = engine.ReviewPlayerStates(Administration(world, source, player.Parent, player.Id, true), leased);
        var authorized = StateFrontier.Read(map, ceded, player.Id).With(neighbor)!;
        Assert.True(authorized.Legal && authorized.Passage && authorized.Civil);
        Assert.Contains(authorized.Across[0], adjacent);
        Assert.True(ceded.PlayerStates!.States[0].Diplomacy!.Positions.Single(p => p.Country == neighbor).Transit);
        Assert.True(PlayerProtection.Territory(map, ceded, source));
        var blocked = engine.ReviewPlayerStates(ceded with
        {
            Security = ceded.Security! with { ContestedControl = [new(source, world.Date, [])] }
        }, ceded);
        var restricted = StateFrontier.Read(map, blocked, player.Id).With(neighbor)!;
        Assert.True(restricted.Legal);
        Assert.False(restricted.Passage);
        var detail = StateFrontier.Read(map, blocked, player.Id, includeCrossings: true).Crossings!.Value;
        Assert.All(detail.Where(x => x.Country == neighbor), x => Assert.Equal("contested", x.Obstacle));
        Assert.Contains(detail, x => x.Country == neighbor && x.From == source && x.To == restricted.Across[0]);
        Assert.False(blocked.PlayerStates!.States[0].Diplomacy!.Positions.Single(p => p.Country == neighbor).Transit);
        Assert.Null(StateFrontier.Read(map, world, player.Id).With(neighbor));
    }

    [Fact]
    public void AContestedCapitalCannotSupplyTheWholeStateThroughAnOldCorridor()
    {
        var (world, player) = Found(new(Scenario), Prague);
        var routes = new InlandTrade(Scenario.At(world));
        var shut = world with
        {
            Security = world.Security! with { ContestedControl = [new(player.Region, world.Date, [])] }
        };
        Assert.Equal(0, routes.Gateway(shut, player.Id)!.Value.Availability);
        Assert.True(routes.Gateway(world, player.Id)!.Value.Availability > 0);
        var german = StateFrontier.Read(Scenario, world, "DEU").With(player.Parent)!.Across[0];
        var expanded = Administration(shut, german, player.Parent, player.Id, true);
        Assert.True(routes.Gateway(expanded, player.Id)!.Value.Availability > 0);
        Assert.Null(StateFrontier.Read(Scenario, expanded, player.Id).Crossings);
        var links = StateFrontier.Read(Scenario, expanded, player.Id, includeCrossings: true);
        Assert.True(links.With(player.Parent)!.Passage);
        Assert.Contains(links.Crossings!.Value, x => x.From == player.Region && x.Country == player.Parent && x.Obstacle == "contested");
        Assert.Contains(links.Crossings.Value, x => x.From == german && x.Country == player.Parent && x.Obstacle == null);
        Assert.Equal(0, routes.Gateway(shut, player.Id)!.Value.Availability);
    }
}
