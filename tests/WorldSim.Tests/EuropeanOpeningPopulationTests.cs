using System.Text.Json;
using WorldSim.Core;
using WorldSim.Data;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed class EuropeanOpeningPopulationTests
{
    private static readonly string[] ParisDepartments = ["75", "92", "93", "94"];

    [Fact]
    public void JanuaryAccountsUseTheEuropeanPopulationTablesWithinTheirMappedBoundaries()
    {
        var data = Path.Combine(AppContext.BaseDirectory, "data");
        var scenario = ScenarioLoader.Load(Path.Combine(data, "scenarios", "00-world.json"));
        using var packet = JsonDocument.Parse(File.ReadAllText(Path.Combine(data, "research", "inbox",
            "m3-opening-statistics", "european-opening-populations-1999-2000", "packet.json")));
        var records = packet.RootElement.GetProperty("records").EnumerateArray().ToArray();
        Dictionary<string, long> Values(string kind) => records
            .Where(r => r.GetProperty("subject").GetProperty("kind").GetString() == kind)
            .ToDictionary(r => r.GetProperty("subject").GetProperty("id").GetString()!,
                r => r.GetProperty("value").GetInt64());
        var totals = Values("government");
        var observed = Values("region");
        var controls = Values("other");
        Assert.Equal(279, observed.Count);
        Assert.Equal(6_205_203, observed["FR-93"]);
        Assert.Equal(observed["FR-93"], ParisDepartments.Sum(code => controls["INSEE-" + code]));
        Assert.Equal(153_353, observed["FR-YT"]);
        Assert.Equal(1_186_855, observed["CZ-10"]);
        Assert.Equal(616_982, observed["SK-BL"]);
        Assert.Equal(15_178, observed["NL-BQ1"] + observed["NL-BQ2"] + observed["NL-BQ3"]);
        var opening = new Dictionary<string, (int Size, long National, long Mapped)>
        {
            ["AUT"] = (9, 8_011_566, 8_011_566),
            ["BEL"] = (11, 10_251_250, 10_251_250),
            ["BGR"] = (28, 8_170_172, 8_170_172),
            ["CZE"] = (14, 10_255_063, 10_255_063),
            ["EST"] = (15, 1_396_985, 1_396_985),
            ["FIN"] = (18, 5_176_209, 5_150_433),
            ["FRA"] = (98, 61_439_988, 60_918_661),
            ["NLD"] = (15, 16_180_734, 15_925_513),
            ["ROU"] = (42, 22_442_971, 22_442_971),
            ["SVK"] = (8, 5_388_720, 5_388_720),
            ["SWE"] = (21, 8_872_109, 8_872_109)
        };
        var engine = new WorldEngine(scenario);
        var initial = engine.Create();
        var closed = initial;
        do closed = engine.Advance(closed, true); while (closed.Date.Day != 1);
        var regions = closed.Regions.ToDictionary(r => r.Id);
        foreach (var (id, (size, national, mapped)) in opening)
        {
            var all = scenario.Countries.Single(c => c.Id == id).Regions;
            var included = all.Where(r => observed.ContainsKey(r.Id)).ToArray();
            Assert.Equal(national, all.Sum(r => r.Population));
            Assert.Equal(size, included.Length);
            Assert.Equal(mapped, included.Sum(r => r.Population));
            var denominator = id switch
            {
                "FIN" => totals[id] - controls["ALD"],
                "FRA" => totals[id] + observed["FR-YT"],
                "NLD" => totals[id] + 15_178,
                _ => totals[id]
            };
            Assert.Equal(denominator, included.Sum(r => observed[r.Id]));
            foreach (var region in included)
            {
                var expected = 1 + (double)observed[region.Id] * (mapped - size) / denominator;
                Assert.InRange(Math.Abs(expected - region.Population), 0, 1);
                var accounts = Assert.IsType<MonthlyAccounts>(regions[region.Id].Accounts);
                Assert.Equal(initial.Date, accounts.Month);
                Assert.True(accounts.LaborForce > 0);
                Assert.True(accounts.Production.Gdp > 0);
                Assert.InRange(Math.Abs(accounts.Production.Gdp - accounts.Expenditure.Gdp),
                    0, Math.Max(1, accounts.Production.Gdp) * 1e-8);
            }
        }
    }
}
