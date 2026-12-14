using System.Text.Json;
using WorldSim.Core;
using WorldSim.Data;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed class ItalyCanadaPopulationTests
{
    [Fact]
    public void RegroupedItalianMunicipalitiesAndCanadianEstimatesReachTheJanuaryAccounts()
    {
        var data = Path.Combine(AppContext.BaseDirectory, "data");
        var scenario = ScenarioLoader.Load(Path.Combine(data, "scenarios", "00-world.json"));
        using var packet = JsonDocument.Parse(File.ReadAllText(Path.Combine(data, "research", "inbox",
            "m3-opening-statistics", "italy-municipal-and-canada-regional-populations-2000", "packet.json")));
        var records = packet.RootElement.GetProperty("records").EnumerateArray().ToArray();
        var counts = records.ToDictionary(row => row.GetProperty("subject").GetProperty("id").GetString()!,
            row => row.GetProperty("value").GetInt64());

        // The last two fields of each municipal record set identify its original and mapped provinces.
        var municipalities = records.Where(row => row.GetProperty("record_set").GetString()!
            .StartsWith("it-municipality-", StringComparison.Ordinal)).Select(row =>
        {
            var codes = row.GetProperty("record_set").GetString()!.ToUpperInvariant().Split('-');
            return (From: codes[2], To: codes[3], Population: row.GetProperty("value").GetInt64());
        }).ToArray();
        Assert.Equal(837, municipalities.Length);
        Assert.Equal(235, municipalities.Count(row => row.From != row.To));
        var original = municipalities.GroupBy(row => row.From).ToArray();
        var mapped = municipalities.GroupBy(row => row.To).ToArray();
        Assert.Equal(10, original.Length);
        Assert.Equal(17, mapped.Length);
        foreach (var group in original)
            Assert.Equal(counts["IT-OLD-" + group.Key], group.Sum(row => row.Population));
        foreach (var group in mapped)
            Assert.Equal(counts["IT-" + group.Key], group.Sum(row => row.Population));
        Assert.Equal(767_122, counts["IT-MB"]);
        Assert.Equal(383_216, counts["IT-BT"]);
        Assert.Equal(17_319, counts["IT-RN"] - counts["IT-OLD-RN"]);
        Assert.Equal(27_145, counts["CA-NU"]);
        Assert.Equal(40_623, counts["CA-NT"]);

        var countries = new Dictionary<string, (int Size, long Published, long Opening)>
        {
            ["ITA"] = (110, 57_844_017, 56_942_108),
            ["CAN"] = (13, 30_525_872, 30_685_730)
        };
        var engine = new WorldEngine(scenario);
        var initial = engine.Create();
        var closed = initial;
        do closed = engine.Advance(closed, true); while (closed.Date.Day != 1);
        var states = closed.Regions.ToDictionary(r => r.Id);
        foreach (var (id, (size, published, opening)) in countries)
        {
            var regions = scenario.Countries.Single(c => c.Id == id).Regions;
            Assert.Equal(size, regions.Length);
            Assert.Equal(opening, regions.Sum(r => r.Population));
            Assert.Equal(published, counts[id]);
            Assert.Equal(published, regions.Sum(r => counts[r.Id]));
            foreach (var region in regions)
            {
                var expected = 1 + (double)counts[region.Id] * (opening - size) / published;
                Assert.InRange(Math.Abs(expected - region.Population), 0, 1);
                var accounts = Assert.IsType<MonthlyAccounts>(states[region.Id].Accounts);
                Assert.Equal(initial.Date, accounts.Month);
                Assert.True(accounts.LaborForce > 0);
                Assert.True(accounts.Production.Gdp > 0);
                Assert.InRange(Math.Abs(accounts.Production.Gdp - accounts.Expenditure.Gdp),
                    0, Math.Max(1, accounts.Production.Gdp) * 1e-8);
            }
        }
    }
}
