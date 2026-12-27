using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void OpinionHistoryPreservesStableTieOrderAcrossSplitsAndRetirements()
    {
        var day = Scenario.Start;
        var party = RegimeCountry("BRA").Politics!.Parties[0];
        PoliticalParty[] roster = [party with { Id = "A" }, party with { Id = "B" }, party with { Id = "C" },
            party with { Id = "D" }, party with { Id = "E" }];
        var previous = new OpinionSample(day, new Dictionary<string, double>
        {
            ["B"] = 30,
            ["A"] = 30,
            ["C"] = 40
        }, 0);
        var current = new OpinionSample(day.AddMonths(1), new Dictionary<string, double>
        {
            ["E"] = 10,
            ["A"] = 20,
            ["D"] = 10,
            ["B"] = 20,
            ["C"] = 40
        }, 0);
        Assert.Empty(PoliticalMonth.Transfers(null, current, roster));
        Assert.Empty(PoliticalMonth.Transfers(current, current, roster));
        Assert.Equal([new VoterFlow("B", "E", 10), new("A", "D", 10)],
            PoliticalMonth.Transfers(previous, current, roster));
        var merger = new OpinionSample(day.AddMonths(2), new Dictionary<string, double>
        {
            ["B"] = 20,
            ["A"] = 40,
            ["C"] = 40
        }, 0);
        Assert.Equal([new VoterFlow("E", "A", 10), new("D", "A", 10)],
            PoliticalMonth.Transfers(current, merger, roster[..3]));
        var abstention = merger with { Undecided = 50 };
        Assert.Equal([new VoterFlow("A", "undecided", 20), new("C", "undecided", 20), new("B", "undecided", 10)],
            PoliticalMonth.Transfers(merger, abstention, roster));
    }

    [Theory]
    [InlineData(2)]
    [InlineData(10)]
    [InlineData(70)]
    [InlineData(180)]
    public void OpinionHistoryConservesNetChangesAcrossRostersAndUndecidedVoters(int count)
    {
        var day = Scenario.Start;
        var parties = RegimeCountry("CZE").Politics!.Parties;
        var roster = Enumerable.Range(0, count).Select(i => parties[i % parties.Length] with { Id = $"p{i}" }).ToArray();
        var last = roster.ToDictionary(p => p.Id, _ => 100d / count);
        var current = roster.Reverse().ToDictionary(p => p.Id, _ => 100d / count);
        for (var i = 0; i < count; i += 2)
        {
            current[roster[i].Id] -= 50d / count;
            current[roster[i + 1].Id] += 50d / count;
        }
        var changes = PoliticalMonth.Transfers(new(day, last, 17), new(day.AddMonths(1), current, 9), roster);
        foreach (var flow in changes)
        {
            Assert.True(flow.Points > 0);
            Assert.NotEqual(flow.From, flow.To);
        }
        foreach (var id in last.Keys.Append("undecided"))
        {
            var net = changes.Sum(x => x.To == id ? x.Points : x.From == id ? -x.Points : 0);
            Assert.Equal(id == "undecided" ? -8 : current[id] * .91 - last[id] * .83, net, 9);
        }
    }
}
