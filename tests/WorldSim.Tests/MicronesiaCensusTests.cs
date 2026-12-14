using WorldSim.Core;
using WorldSim.Data;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed class MicronesiaCensusTests
{
    [Fact]
    public void FourStateCensusSharesReconcileWithNationalTotalsAndJanuaryAccounts()
    {
        var scenario = ScenarioLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "scenarios", "00-world.json"));
        var country = scenario.Countries.Single(c => c.Id == "FSM");
        var census = new Dictionary<string, (int Residents, int Workforce, int Employed)>
        {
            ["FM-TRK"] = (53_595, 18_192, 11_979),
            ["FM-KSA"] = (7_686, 2_232, 1_864),
            ["FM-PNI"] = (34_486, 11_816, 10_368),
            ["FM-YAP"] = (11_241, 5_174, 4_964)
        };
        const double scale = 112_044d / 107_008;
        Assert.Equal(census.Count, country.Regions.Length);
        Assert.Equal(112_044, country.Regions.Sum(r => r.Population));
        Assert.Equal(19.134733335, country.Regions.Sum(r => r.MonthlyOutputMillions), 8);
        Assert.Equal(37_414d / 107_008, country.Opening!.LaborForceShare, 10);
        Assert.Equal(29_175d / 37_414, country.Opening.Employment, 10);

        var engine = new WorldEngine(scenario);
        var opening = engine.Create();
        var next = opening;
        do next = engine.Advance(next, true); while (next.Date.Day != 1);
        double workforce = 0, employed = 0;
        foreach (var region in country.Regions)
        {
            var (people, workers, jobs) = census[region.Id];
            Assert.InRange(Math.Abs(region.Population - scale * people), 0, 2);
            Assert.Equal(scale * workers, region.Population * region.Opening!.LaborForceShare, 7);
            var initial = opening.Regions.Single(r => r.Id == region.Id);
            Assert.Equal((double)jobs / workers, initial.Employment, 10);
            var closed = next.Regions.Single(r => r.Id == region.Id);
            var accounts = Assert.IsType<MonthlyAccounts>(closed.Accounts);
            Assert.Equal(opening.Date, accounts.Month);
            Assert.True(accounts.LaborForce > 0);
            var filled = accounts.Production.Industry.Jobs + accounts.Production.Services.Jobs + accounts.DefensePersonnel;
            Assert.Equal(filled, accounts.LaborForce!.Value * closed.Employment, 6);
            workforce += accounts.LaborForce.Value;
            employed += filled;
        }
        var report = next.Countries.Single(c => c.Id == "FSM").EconomyReport!;
        Assert.Equal(workforce, report.Labour.Workforce, 5);
        Assert.Equal(workforce - employed, report.Labour.Unemployed, 5);
    }
}
