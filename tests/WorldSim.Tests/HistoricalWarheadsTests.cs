using WorldSim.Core;

namespace WorldSim.Tests;

public sealed class HistoricalWarheadsTests
{
    [Fact]
    public void NuclearStockpilesUseTheLastCompletePreOpeningYearIndependentlyOfPublicStatus()
    {
        var history = WorldTestData.Opening.History!;
        var estimates = history.NuclearPolicies.Where(p => p.Value.Warheads != null)
            .ToDictionary(p => p.Key, p => p.Value.Warheads!);
        var expected = new Dictionary<string, int>
        {
            ["USA"] = 10_685,
            ["RUS"] = 13_188,
            ["GBR"] = 240,
            ["FRA"] = 450,
            ["CHN"] = 232,
            ["ISR"] = 70,
            ["IND"] = 8,
            ["PAK"] = 8
        };
        Assert.Equal(expected.Count, estimates.Count);
        foreach (var (id, count) in expected)
            Assert.Equal(new WarheadEstimate(count, history.Date, "warheads1999"), estimates[id]);
        Assert.Equal(24_881, estimates.Values.Sum(estimate => estimate.Count));
        Assert.Contains("1999", history.Sources["warheads1999"].Version);
        Assert.Equal("Public policy of ambiguity", history.NuclearPolicies["ISR"].PublicStatus);
        Assert.Null(history.NuclearPolicies["PRK"].Warheads);
    }
}
