using WorldSim.Core;
using WorldSim.Data;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed class PacificCensusTests
{
    [Fact]
    public void PacificCensusSharesAndNationalLaborObservationsReachTheJanuaryAccounts()
    {
        var scenario = ScenarioLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "scenarios", "00-world.json"));
        var countries = scenario.Countries.ToDictionary(country => country.Id);
        var islands = new Dictionary<string, (int Total, Dictionary<string, int> Census)>
        {
            ["MHL"] = (50_706, new() { ["MH-L"] = 19_915, ["MH-T"] = 30_925 }),
            ["SLB"] = (440_469, new()
            {
                ["SB-CE"] = 21_577,
                ["SLB-3508"] = 20_008,
                ["SB-GU"] = 60_275,
                ["SB-CT"] = 49_107,
                ["SB-IS"] = 20_421,
                ["SB-MK"] = 31_006,
                ["SB-ML"] = 122_620,
                ["SB-RB"] = 2_377,
                ["SB-TE"] = 18_912,
                ["SLB-3507"] = 62_739
            }),
            ["VUT"] = (186_281, new()
            {
                ["VU-MAP"] = 32_705,
                ["VU-PAM"] = 26_646,
                ["VU-SAM"] = 36_084,
                ["VU-SEE"] = 54_439,
                ["VU-TAE"] = 29_047,
                ["VU-TOB"] = 7_757
            })
        };
        foreach (var (id, (total, census)) in islands)
        {
            var regions = countries[id].Regions;
            Assert.Equal(total, regions.Sum(r => r.Population));
            Assert.Equal(census.Count, regions.Length);
            foreach (var region in regions)
            {
                var residents = 1 + (double)census[region.Id] * (total - census.Count) / census.Values.Sum();
                Assert.InRange(Math.Abs(residents - region.Population), 0, 1);
            }
        }

        var openings = new Dictionary<string, (double Workforce, double Employment)>
        {
            ["MHL"] = (14_677d / 50_840, 10_141d / 14_677),
            ["PLW"] = (9_607d / 19_129, 0.967),
            ["KIR"] = (39_427d / 84_494, 38_813d / 39_427)
        };
        var engine = new WorldEngine(scenario);
        var initial = engine.Create();
        var closed = initial;
        do closed = engine.Advance(closed, true); while (closed.Date.Day != 1);
        var openingRegions = initial.Regions.ToDictionary(r => r.Id);
        foreach (var id in islands.Keys.Union(openings.Keys))
        {
            var regions = countries[id].Regions;
            if (openings.TryGetValue(id, out var rates))
            {
                static double Workforce(RegionDefinition r) => r.Population * r.Opening!.LaborForceShare;
                var workforce = regions.Sum(Workforce);
                Assert.Equal(rates.Workforce, workforce / regions.Sum(r => r.Population), 10);
                Assert.Equal(rates.Employment, regions.Sum(r => Workforce(r) * openingRegions[r.Id].Employment) / workforce, 10);
            }
            double workers = 0, employed = 0;
            foreach (var region in regions)
            {
                var row = closed.Regions.Single(r => r.Id == region.Id);
                var accounts = Assert.IsType<MonthlyAccounts>(row.Accounts);
                Assert.Equal(initial.Date, accounts.Month);
                Assert.Equal(accounts.Production.Gdp, accounts.Expenditure.Gdp, 6);
                workers += accounts.LaborForce!.Value;
                employed += accounts.LaborForce.Value * row.Employment;
            }
            Assert.True(workers > 0);
            var labor = closed.Countries.Single(c => c.Id == id).EconomyReport!.Labour;
            Assert.Equal(workers, labor.Workforce, 5);
            Assert.Equal(workers - employed, labor.Unemployed, 5);
        }
    }
}
