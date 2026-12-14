using System.Text.Json;
using WorldSim.Core;
using WorldSim.Data;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed class PolandBelarusPopulationTests
{
    [Fact]
    public void SilesianCorrectionAndSeparateMinskCountsReachTheJanuaryAccounts()
    {
        var data = Path.Combine(AppContext.BaseDirectory, "data");
        var scenario = ScenarioLoader.Load(Path.Combine(data, "scenarios", "00-world.json"));
        using var packet = JsonDocument.Parse(File.ReadAllText(Path.Combine(data, "research", "inbox",
            "m3-opening-statistics", "poland-and-belarus-regional-populations-1999-2000", "packet.json")));
        var source = packet.RootElement.GetProperty("records").EnumerateArray().ToDictionary(
            r => r.GetProperty("subject").GetProperty("id").GetString()!,
            r => r.GetProperty("value").GetInt64());
        static long Hundreds(long value) => (value + 50) / 100 * 100;
        Assert.Equal(4_765_657, source["PL-SL"]);
        Assert.Equal(4_765_700, Hundreds(source["PL-SL"]));
        Assert.Equal(3_000, source["PL-SL-GUS"] - Hundreds(source["PL-SL"]));
        Assert.Equal(38_253_955, source["PL-YEARBOOK"]);
        Assert.Equal(Hundreds(source["PL-YEARBOOK"]), source["POL"]);
        Assert.Equal(1_680_567, source["BY-HM"]);
        Assert.Equal(1_558_632, source["BY-MI"]);

        var engine = new WorldEngine(scenario);
        var initial = engine.Create();
        var closed = initial;
        do closed = engine.Advance(closed, true); while (closed.Date.Day != 1);
        var accounts = closed.Regions.ToDictionary(r => r.Id, r => r.Accounts);
        var countries = new Dictionary<string, (int Count, long Total)>
        {
            ["POL"] = (16, 38_258_629),
            ["BLR"] = (7, 9_979_610)
        };
        foreach (var (id, (count, total)) in countries)
        {
            var regions = scenario.Countries.Single(c => c.Id == id).Regions;
            long Weight(string region) => id == "POL" ? Hundreds(source[region]) : source[region];
            Assert.Equal(count, regions.Length);
            Assert.Equal(total, regions.Sum(r => r.Population));
            Assert.Equal(source[id], regions.Sum(r => Weight(r.Id)));
            foreach (var region in regions)
            {
                var expected = 1 + (double)Weight(region.Id) * (total - count) / source[id];
                Assert.InRange(Math.Abs(expected - region.Population), 0, 1);
                var row = Assert.IsType<MonthlyAccounts>(accounts[region.Id]);
                Assert.Equal(initial.Date, row.Month);
                Assert.True(row.LaborForce > 0);
                Assert.True(row.Production.Gdp > 0);
                Assert.InRange(Math.Abs(row.Production.Gdp - row.Expenditure.Gdp),
                    0, Math.Max(1, row.Production.Gdp) * 1e-8);
            }
        }
    }
}
