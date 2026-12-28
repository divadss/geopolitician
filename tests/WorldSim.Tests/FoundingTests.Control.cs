using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class FoundingTests
{
    [Theory]
    [InlineData("occupation")]
    [InlineData("civil")]
    [InlineData("budget")]
    [InlineData("sovereign")]
    [InlineData("contested")]
    public void PlayerControlClosesSelectionAndRejectsAnOlderQuote(string basis)
    {
        var world = Start.Value;
        var market = Market(world);
        var quote = market.Quote(Prague, 1);
        var offer = new FoundingOrder(Guid.NewGuid(), Guid.NewGuid(), quote.Draft, quote.Credits, 1, quote.Effective, quote.Settlement);
        var rival = market.Ratify(quote, "AUT") with
        {
            Parent = "OLD",
            Region = "AT-9",
            Status = "Founded",
            Name = "Dunajská země",
            Flag = Flag with { Pattern = "diagonal" }
        };
        var free = world with { PlayerStates = new([rival]) };
        Assert.Contains(FoundingMarket.Candidates(Scenario, free, Prices.Value), x => x.Id == Prague.Region);
        Assert.DoesNotContain(FoundingMarket.Candidates(Scenario, free, Prices.Value), x => x.Parent == "AUT");
        var security = free.Security!;
        security = basis switch
        {
            "occupation" => security with
            {
                Occupations = [new(Prague.Region, Prague.Parent, rival.Id, "conflict", "war", "battle", free.Date)]
            },
            "contested" => security with
            {
                ContestedControl = [new(Prague.Region, free.Date, [new(rival.Id, "conflict", "war")])]
            },
            _ => security with
            {
                Administration = [new(Prague.Region, Prague.Parent, basis == "civil" ? rival.Id : Prague.Parent,
                    basis == "budget" ? rival.Id : Prague.Parent, "pact", free.Date, "Agreement",
                    basis == "sovereign" ? rival.Id : null)]
            }
        };
        var controlled = free with { Security = security };
        Assert.True(PlayerProtection.Territory(Scenario, controlled, Prague.Region));
        var available = FoundingMarket.Candidates(Scenario, controlled, Prices.Value).ToArray();
        Assert.DoesNotContain(available, x => x.Id == Prague.Region);
        Assert.Contains(available, x => x.Parent == Prague.Parent);
        var live = Market(controlled);
        Assert.NotNull(live.Offer.Obstacle);
        Assert.Throws<InvalidOperationException>(() => live.Reserve(offer, "OTHER"));
        Assert.Single(controlled.PlayerStates!.States);
        Assert.NotNull(Market(free).Reserve(offer, "OTHER").PlayerStates!.Find("OTHER"));
    }

    [Fact]
    public void TakingControlAfterConfirmationPreventsASecondAdministrationOnProclamationDay()
    {
        var world = February.Value;
        var market = Market(Start.Value);
        var pending = market.Ratify(market.Quote(Prague, 1), "NEW");
        var rival = pending with { Id = "AUT", Parent = "OLD", Region = "AT-9", Status = "Founded" };
        var occupied = world with
        {
            PlayerStates = new([pending, rival]),
            Security = world.Security! with
            {
                Occupations = [new(Prague.Region, Prague.Parent, rival.Id, "conflict", "war", "battle", world.Date)]
            }
        };
        var closed = new WorldEngine(Scenario).ReviewPlayerStates(occupied);
        Assert.Equal("Cancelled", closed.PlayerStates!.Find("NEW")!.Status);
        Assert.Contains(closed.Events, e => e.Id == "NEW/founding" && e.Type == "state_cancelled");
        Assert.DoesNotContain(closed.Countries, c => c.Id == "NEW");
        Assert.Equal(occupied.Countries, closed.Countries);
        Assert.True(closed.PlayerStates.Protected(rival.Id));
    }
}
