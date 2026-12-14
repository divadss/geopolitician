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
        Assert.Equal(475, evidence.Values.Count(e => e.OutputSource != null));
        Assert.Equal(14, evidence.Values.Count(e => e.IncomeSource != null));
        var prague = evidence["CZ-10"];
        Assert.Equal("CZE", prague.Country);
        Assert.Equal(2000, prague.Year);
        Assert.NotNull(prague.OutputSource);
        Assert.NotNull(prague.IncomeSource);
        Assert.Null(prague.Education);
        Assert.NotNull(evidence["ES-B"].NationalGdp);
        Assert.Contains("nama_10r_3gdp", evidence["ES-B"].OutputSource);
        var child = new Independence("CAT", "Catalonia", "cat", "ESP", ["ES-B", "ES-GI", "ES-L", "ES-T"], world.Date);
        var separated = Scenario.At(world with { Constitution = new([], [child], []) });
        Assert.Contains(separated.Countries, c => c.Id == "CAT" && c.Regions.Any(r => r.Id == "ES-B"));
        Assert.Equal("ESP", separated.OpeningEvidence!["ES-B"].Country);
        Assert.Equal(evidence["ES-B"].OutputSource, separated.OpeningEvidence!["ES-B"].OutputSource);
    }

    [Fact]
    public void RegionalGdpSharesPreserveNationalOutputAndReachTheJanuaryAccounts()
    {
        var original = Scenario.OriginalRegionalOutput!;
        var regions = February.Value.Regions.ToDictionary(r => r.Id);
        var calibrated = Scenario.Countries.Where(c => c.Regions.Any(r => original.ContainsKey(r.Id))).ToArray();
        Assert.Equal(17, calibrated.Length);
        foreach (var country in calibrated)
        {
            var covered = country.Regions.Where(r => original.ContainsKey(r.Id)).ToArray();
            Assert.Equal(covered.Sum(r => original[r.Id]), covered.Sum(r => r.MonthlyOutputMillions));
            foreach (var region in country.Regions)
            {
                var state = regions[region.Id];
                Assert.True(state.Accounts!.Production.Gdp > 0);
                Assert.InRange(Math.Abs(state.Accounts.Production.Gdp / state.NominalOutput - 1), 0, 1e-8);
            }
        }

        double Share(string country, string id)
        {
            var rows = calibrated.Single(c => c.Id == country).Regions.Where(r => original.ContainsKey(r.Id)).ToArray();
            return rows.Single(r => r.Id == id).MonthlyOutputMillions / rows.Sum(r => r.MonthlyOutputMillions);
        }
        Assert.Equal(86_212.735 / 2_129_659.995, Share("DEU", "DE-BE"), 12);
        Assert.Equal(154_052.57 / 751_669.02, Share("POL", "PL-MZ"), 12);
        Assert.Equal((89_650_236d + 3 * 91_024_125) / (515_594_803d + 3 * 522_368_383), Share("JPN", "JP-13"), 12);
        Assert.Equal(56_460.46 / 212_298.05, Share("AUT", "AT-9"), 12);
        Assert.Equal(13_525.5 / 646_997.7, Share("ESP", "ES-GC"), 12);
        Assert.Equal(11_460.6 / 646_997.7, Share("ESP", "ES-TF"), 12);
        Assert.Equal(16_505.1 / 646_997.7, Share("ESP", "ES-PM"), 12);
        Assert.Equal(88_349.96 / 298_848.22, Share("TUR", "TR-34"), 12);
        Assert.Equal(370_819d / 1_101_257, Share("BRA", "BR-SP"), 12);
        Assert.Equal(452_911d / 1_105_563, Share("CAN", "CA-ON"), 12);
        Assert.Equal(1_354_791.3 / 10_185_036, Share("USA", "US-CA"), 12);
        Assert.Equal(61_267.7 / 10_185_036, Share("USA", "US-DC"), 12);
        Assert.Equal(237_594d / 10_185_036, Share("USA", "US-WA"), 12);

        var usa = calibrated.Single(c => c.Id == "USA");
        var islands = usa.Regions.Where(r => !original.ContainsKey(r.Id)).ToArray();
        Assert.Equal(["ASM", "GUM", "MNP", "PRI", "UMI", "VIR"], islands.Select(r => r.Id).Order());
        Assert.All(islands, r => Assert.Null(Scenario.OpeningEvidence![r.Id].OutputSource));
        Assert.Contains("SAGDP", Scenario.OpeningEvidence!["US-DC"].OutputSource);
        Assert.Equal(5_141.816667, islands.Single(r => r.Id == "PRI").MonthlyOutputMillions);
        Assert.Equal(65_937.21619233498, islands.Sum(r => r.MonthlyOutputMillions) * 12, 6);
    }
}
