using System.Text.Json;
using WorldSim.Application;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class FoundingTests
{
    private static StateDraft WithdrawalDraft(string owner, string form, string route)
    {
        var stock = Start.Value.Security!.NuclearAffairs!.Countries[owner].Doctrine!.Inventory!;
        var region = stock.Stores.First(s => s.Available > 0 && Market(Start.Value, s.RegionId).Offer.Obstacle == null);
        return new(owner, region.RegionId, route, form, "Země Blankytná", Flag);
    }

    [Theory]
    [InlineData("FRA", "parliament", "convention")]
    [InlineData("IND", "junta", "militaryMandate")]
    public void WithdrawalIsAutomaticOnTheFirstDayAndPrecedesTheChangeOfSovereignty(string owner, string form, string route)
    {
        var draft = WithdrawalDraft(owner, form, route);
        var engine = new WorldEngine(Scenario);
        var market = Market(Start.Value, draft.Region);
        Assert.True(market.Offer.NuclearWithdrawal);
        Assert.False(Market(Start.Value).Offer.NuclearWithdrawal);
        var quote = market.Quote(draft, 1);
        var world = market.Reserve(new(Guid.NewGuid(), Guid.NewGuid(), quote.Draft, quote.Credits,
            quote.Version, quote.Effective, quote.Settlement), "PS-NEW");
        Assert.Same(Start.Value.Security, world.Security);
        Assert.Null(world.PlayerStates!.States[0].Story!.Withdrawal);
        var old = world.Security!.NuclearAffairs!.Countries[owner].Doctrine!;
        var before = old.Inventory!.Stores.Single(s => s.RegionId == draft.Region);
        var next = engine.Advance(world, true);
        var stock = next.Security!.NuclearAffairs!.Countries[owner].Doctrine!;
        var state = next.PlayerStates!.States[0];
        Assert.Equal("Preparing", state.Status);
        Assert.Equal(new WarheadWithdrawal(next.Date, before.Available + before.Sealed, 0), state.Story!.Withdrawal);
        Assert.Equal(old.Reserve, stock.Reserve);
        Assert.True(stock.Inventory!.Balances(stock));
        var cargo = Assert.Single(stock.Inventory.Transfers!.Value, t => t.WithdrawalFrom == draft.Region);
        Assert.Equal(state.Story.Withdrawal!.Dispatched, cargo.Count);
        Assert.Equal(before.RegionId, cargo.Origin);
        Assert.NotEqual(before.RegionId, cargo.Destination);
        Assert.False(NuclearDiplomacy.NeedsWithdrawal(next.Security, owner, draft.Region, next.Date));
        var situation = StrategicSituation.Read(next.Security, next.Date, Scenario.Security)!;
        Assert.DoesNotContain(situation.Stores, s => s.RegionId == draft.Region && s.Available + s.Sealed > 0);
        Assert.Contains(situation.Logistics!.Transfers, t => t.Id == cargo.EventId && t.Warheads == cargo.Count);
        Assert.Contains(next.Events, e => e.Type == "depot_evacuated" && e.Id == cargo.EventId);
        Assert.Same(next, engine.ReviewPlayerStates(next));
        Assert.True(engine.CanRestore(next));
    }

    [Fact]
    public void WithdrawalResumesFromDiskWithoutDuplicatingTheShipmentTheReceiptOrTheArsenal()
    {
        using var reg = new Registry();
        var draft = WithdrawalDraft("FRA", "parliament", "convention");
        var order = reg.Proposal(draft);
        var account = reg.Account("founder", 2 + order.Credits / 100);
        var reservation = reg.Runner.ReserveState(account, order, []);
        reg.Runner.Execute(new(Guid.NewGuid(), "pause", null));
        reg.Runner.Execute(new(Guid.NewGuid(), "step", null));
        var world = reg.Runner.Current.World;
        var active = world.PlayerStates!.Find(reservation.StateId)!.Story!.Withdrawal;
        Assert.NotNull(active);
        var initial = world.Security!.NuclearAffairs!.Countries[draft.Parent].Doctrine!;
        Assert.True(initial.InTransit > 0);
        reg.Reopen();
        var saved = reg.Runner.Current.World;
        Assert.Equal(active, saved.PlayerStates!.States[0].Story!.Withdrawal);
        Assert.Equal(JsonSerializer.Serialize(initial.Inventory),
            JsonSerializer.Serialize(saved.Security!.NuclearAffairs!.Countries[draft.Parent].Doctrine!.Inventory));
        reg.Runner.Execute(new(Guid.NewGuid(), "month", null));
        reg.Runner.Execute(new(Guid.NewGuid(), "step", null));
        reg.Reopen();
        var result = reg.Runner.Current.World;
        var player = result.PlayerStates!.Find(reservation.StateId)!;
        Assert.Equal("Founded", player.Status);
        Assert.Equal(active, player.Story!.Withdrawal);
        Assert.Equal(order.Effective, player.Effective);
        var affairs = result.Security!.NuclearAffairs!;
        Assert.Null(affairs.Countries[player.Id].Doctrine);
        var final = affairs.Countries[draft.Parent].Doctrine!;
        Assert.True(final.Inventory!.Balances(final));
        Assert.Equal(initial.Reserve, final.Reserve);
        Assert.Equal(0, final.InTransit);
        Assert.True(final.Sealed >= active.Dispatched);
        Assert.False(NuclearDiplomacy.NeedsWithdrawal(result.Security, draft.Parent, player.Region, result.Date));
        Assert.Equal("Founded", reg.Runner.ReserveState(account, order, []).Status);
        Assert.Single(reg.Store.Spending(account, 0));
    }

    [Fact]
    public void WithdrawalIsRecheckedForAProclamationWithoutPreparatoryTicks()
    {
        var draft = WithdrawalDraft("IND", "junta", "officers");
        var (world, player) = Found(new(Scenario), draft);
        Assert.Equal(world.Date, player.Story!.Withdrawal!.On);
        var state = world.Security!;
        var affairs = state.NuclearAffairs!;
        Assert.Null(affairs.Countries[player.Id].Doctrine);
        var policy = affairs.Countries[draft.Parent].Doctrine!;
        Assert.True(policy.Inventory!.Balances(policy));
        Assert.False(NuclearDiplomacy.NeedsWithdrawal(state, draft.Parent, draft.Region, world.Date));
        var trip = Assert.Single(policy.Inventory.Transfers!.Value, t => t.WithdrawalFrom == draft.Region);
        Assert.Contains(Scenario.At(world).Countries.Single(c => c.Id == draft.Parent).Regions, r => r.Id == trip.Destination);
        Assert.DoesNotContain(world.Events, e => e.Type == "nuclear_custody" && e.RegionId == draft.Region);
        Assert.Same(world, new WorldEngine(Scenario).ReviewPlayerStates(world));
    }
}
