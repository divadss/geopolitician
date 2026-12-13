using WorldSim.Core;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void RegionalReferencesKeepTheirOriginalGeographyAfterSecession()
    {
        var world = February.Value;
        var evidence = Scenario.OpeningEvidence!;
        Assert.Equal(Scenario.Countries.Sum(c => c.Regions.Length), evidence.Count);
        Assert.Equal(22, evidence.Values.Count(e => e.OutputSource != null));
        Assert.Equal(14, evidence.Values.Count(e => e.IncomeSource != null));
        var prague = evidence["CZ-10"];
        Assert.Equal("CZE", prague.Country);
        Assert.Equal(2000, prague.Year);
        Assert.NotNull(prague.OutputSource);
        Assert.NotNull(prague.IncomeSource);
        Assert.Null(prague.Education);
        Assert.NotNull(evidence["ES-B"].NationalGdp);
        Assert.Null(evidence["ES-B"].OutputSource);
        var child = new Independence("CAT", "Catalonia", "cat", "ESP", ["ES-B", "ES-GI", "ES-L", "ES-T"], world.Date);
        var separated = Scenario.At(world with { Constitution = new([], [child], []) });
        Assert.Contains(separated.Countries, c => c.Id == "CAT" && c.Regions.Any(r => r.Id == "ES-B"));
        Assert.Equal("ESP", separated.OpeningEvidence!["ES-B"].Country);
    }
}
