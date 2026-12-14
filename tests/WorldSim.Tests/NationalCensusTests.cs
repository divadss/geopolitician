using System.Text.Json;
using WorldSim.Core;
using WorldSim.Data;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed class NationalCensusTests
{
    [Fact]
    public void CensusAndRegisterSharesPreserveNationalAndTerritorialTotalsThroughTheJanuaryOpening()
    {
        var data = Path.Combine(AppContext.BaseDirectory, "data");
        var scenario = ScenarioLoader.Load(Path.Combine(data, "scenarios", "00-world.json"));
        using var packet = JsonDocument.Parse(File.ReadAllText(Path.Combine(data, "research", "inbox",
            "m3-opening-statistics", "national-censuses-and-population-registers-2000", "packet.json")));
        var counts = packet.RootElement.GetProperty("records").EnumerateArray().ToDictionary(
            row => row.GetProperty("subject").GetProperty("id").GetString()!,
            row => row.GetProperty("value").GetInt64());
        var totals = new Dictionary<string, (int Regions, long Published, long Opening)>
        {
            ["BRA"] = (27, 169_799_170, 174_018_282),
            ["CHE"] = (26, 7_288_010, 7_184_250),
            ["CHN"] = (31, 1_242_612_226, 1_269_740_600),
            ["ESP"] = (52, 40_499_791, 40_567_864),
            ["MEX"] = (32, 97_483_412, 98_625_552),
            ["TUR"] = (81, 67_803_927, 65_425_961)
        };
        var separate = new Dictionary<string, long>
        {
            ["HKG"] = 6_665_000,
            ["MAC"] = 430_600,
            ["PFA+00?"] = 1,
            ["MEX+99?"] = 3
        };
        Assert.Equal(255, counts.Count);
        Assert.Equal(8_605_239, counts["MX-DIF"]);
        Assert.Equal(13_096_686, counts["MX-MEX"]);
        Assert.Equal(1_651_400, counts["TR-33"]);

        var engine = new WorldEngine(scenario);
        var initial = engine.Create();
        var closed = initial;
        do closed = engine.Advance(closed, true); while (closed.Date.Day != 1);
        var regions = closed.Regions.ToDictionary(r => r.Id);
        foreach (var (id, (size, published, opening)) in totals)
        {
            var all = scenario.Countries.Single(c => c.Id == id).Regions;
            Assert.Equal(opening, all.Sum(r => r.Population));
            var mapped = all.Where(r => !separate.ContainsKey(r.Id)).ToArray();
            Assert.Equal(size, mapped.Length);
            Assert.Equal(published, counts[id]);
            Assert.Equal(published, mapped.Sum(r => counts[r.Id]));
            foreach (var territory in all.Where(r => separate.ContainsKey(r.Id)))
                Assert.Equal(separate[territory.Id], territory.Population);

            var remaining = mapped.Sum(r => r.Population) - size;
            foreach (var region in mapped)
            {
                var expected = 1 + (double)counts[region.Id] * remaining / published;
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
