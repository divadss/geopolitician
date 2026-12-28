using WorldSim.Core;
using WorldSim.Server;

namespace WorldSim.Tests;

public sealed class JournalTopicsTests
{
    [Theory]
    [InlineData("regime_transition", 4)]
    [InlineData("revolution", 4)]
    [InlineData("failed_coup", 4)]
    [InlineData("palace_coup", 4)]
    [InlineData("state_collapse", 4)]
    [InlineData("government_lost_confidence", 4)]
    [InlineData("royal_succession", 3)]
    [InlineData("cabinet_resignation", 3)]
    [InlineData("legislature_replaced", 3)]
    [InlineData("executive_inauguration", 2)]
    [InlineData("cabinet_formed", 2)]
    [InlineData("executive_first_round", 2)]
    [InlineData("candidate_review", 2)]
    [InlineData("territorial_vote", 3)]
    [InlineData("regional_status", 2)]
    [InlineData("confidence_agreement", 2)]
    [InlineData("general_election", 2)]
    [InlineData("cabinet_review", 0)]
    public void GovernmentEventsAreIndexedAlongsideTheirDisplayPriority(string type, int priority)
    {
        var entry = new WorldEvent("test", type, new(2000, 1, 1), "AA", null, "", "", null);
        Assert.Equal("Government", JournalViews.Section(entry));
        Assert.Equal(priority, JournalViews.Priority(entry));
        Assert.Equal("International", JournalViews.Section(entry with { Type = "war_started" }));
        Assert.Equal("Economy", JournalViews.Section(entry with { Type = "currency_float" }));
        Assert.Equal("Diplomacy", JournalViews.Section(entry with { Type = "joint_negotiation" }));
        Assert.Equal("Diplomacy", JournalViews.Section(entry with { Type = "regional_trade" }));
        Assert.Equal("International", JournalViews.Section(entry with { Type = "frontier_pressure" }));
        Assert.Equal("Economy", JournalViews.Section(entry with { Type = "budget_shutdown" }));
        Assert.Equal("Other", JournalViews.Section(entry with { Type = "other" }));
    }
}
