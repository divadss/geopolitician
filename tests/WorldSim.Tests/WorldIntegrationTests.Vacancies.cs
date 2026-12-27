using System.Text.Json;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Theory]
    [InlineData("RUS")]
    [InlineData("UKR")]
    public void StatutoryMajoritySurvivesTemporaryVacancies(string country)
    {
        var c = RegimeCountry(country);
        var chamber = c.Assembly!;
        var occupied = chamber.Occupied();
        Assert.True(chamber.StatutoryMajority);
        Assert.True(occupied < 450);
        Assert.Equal(450, chamber.VotingSize());
        Assert.Equal(226, chamber.Majority());
        var ballot = chamber.Division(225, 15, 2);
        Assert.Equal(450 - occupied, ballot.Vacancies);
        Assert.Equal(occupied - 2, ballot.Present);
        Assert.Equal(occupied - 242, ballot.No);
        Assert.False(ballot.Approves(InvestitureRule.Absolute));
        Assert.True(ballot.Approves(InvestitureRule.Cast));
        Assert.True((ballot with { Yes = 226 }).Approves(InvestitureRule.Absolute));
        Assert.False((ballot with { Vacancies = -1 }).Approves(InvestitureRule.Cast));
        var stored = JsonSerializer.Deserialize<AssemblyState>(JsonSerializer.Serialize(chamber))!;
        Assert.Equal(ballot, stored.Division(225, 15, 2));
        Assert.Equal(ballot, JsonSerializer.Deserialize<ConfidenceDivision>(JsonSerializer.Serialize(ballot)));
        var sitting = chamber with { StatutoryMajority = false };
        Assert.Equal(occupied / 2 + 1, sitting.Majority());
        Assert.Equal(0, sitting.Division(225).Vacancies);
        Assert.True(sitting.Division(225).Approves(InvestitureRule.Absolute));
    }

    [Fact]
    public void StatutoryVacanciesRaiseTheThresholdWithoutVotingAgainstTheCabinet()
    {
        var support = new ParliamentarySupport(90, 46, 0, 0, 0, 10);
        Assert.False(support.Funds(false));
        Assert.True(support.Funds(true));
        Assert.Equal(44, support.CensureVotes);
        Assert.True((support with { Loyal = 42 }).Survives(null));
        Assert.False((support with { Loyal = 42, StatutoryVacancies = 0 }).Survives(null));
        var chamber = new AssemblyState(Scenario.Start, new Dictionary<string, int>
        {
            ["a"] = 46,
            ["b"] = 44,
            ["vacant"] = 4,
            ["unallocated-seats"] = 6
        })
        { StatutoryMajority = true };
        Assert.Equal(90, chamber.Occupied());
        Assert.Equal(51, chamber.Majority());
        var motion = new EarlyElectionVote(Scenario.Start, EarlyVoteRule.Present, chamber.Division(28, 4, 40));
        Assert.Equal(50, motion.Votes.Present);
        Assert.False(motion.Approved);
        Assert.True((motion with { Votes = chamber.Division(28, 4, 39) }).Approved);
    }
}
