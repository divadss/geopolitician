using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class FoundingTests
{
    [Fact]
    public void PoliticalRecognitionAndARealSharedBoundaryDoNotRequirePreviousDisputes()
    {
        var engine = new WorldEngine(Scenario);
        var (world, state) = Found(engine, Prague);
        var status = world.Constitution!.Order!.Status(state.Id)!;
        Assert.False(status.UnitedNations);
        Assert.NotEmpty(state.Diplomacy!.Positions);
        Assert.Equal(status.Recognition, state.Diplomacy.Positions.Where(p => p.Recognition).Select(p => p.Country));
        Assert.DoesNotContain(state.Parent, status.Recognition);
        var fight = engine.Declare(world, state.Parent, state.Id, null, mandate: "Border dispute");
        var war = Assert.Single(fight.Security!.Disputes, d => d.Opposes(state.Parent, state.Id));
        Assert.Contains(war.Battles, b => b.RegionId == state.Region);
        Assert.True(engine.CanRestore(fight));
        var next = engine.Advance(fight, true);
        Assert.Contains(next.Security!.Disputes, d => d.Id == war.Id && d.Battles.Length > 0);
    }

    [Fact]
    public void IslandsDoNotGainALandFrontAndPortKeepsItsPhysicalConnections()
    {
        var engine = new WorldEngine(Scenario);
        var draft = Prague with { Parent = "USA", Region = "US-HI", Name = "Souostroví", Form = "president" };
        var route = Market(Start.Value, draft.Region).Offer.Routes.First(r => r.Obstacle == null);
        var (world, state) = Found(engine, draft with { Route = route.Id }, "PS-ISLAND");
        var fight = engine.Declare(world, state.Parent, state.Id, null, mandate: "Border dispute");
        var war = Assert.Single(fight.Security!.Disputes, d => d.Opposes(state.Parent, state.Id));
        Assert.Empty(war.Battles);
        Assert.True(engine.CanRestore(fight));
        Assert.Equal(Scenario.Security!.FormationNetwork!.Ports!.Value.Contains(state.Region),
            world.Constitution!.States.Single(s => s.Id == state.Id).Terms!.HasPort);
    }
}
