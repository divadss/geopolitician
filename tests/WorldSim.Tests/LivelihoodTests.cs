using WorldSim.Core;
using WorldSim.Data;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed class LivelihoodTests
{
    [Fact]
    public void WorldClosesProfitsAcrossBordersAndKeepsResidentsSeparateFromDomesticProduction()
    {
        var scenario = ScenarioLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "scenarios", "00-world.json"));
        var engine = new WorldEngine(scenario);
        var opening = engine.Create();
        var world = opening;
        var end = opening.Date.AddMonths(1);
        while (world.Date < end) world = engine.Advance(world, true);

        var rows = world.Countries.Select(c => c.EconomyReport!.Livelihoods!).ToArray();
        Assert.Equal(rows.Sum(r => r.ProfitPaidAbroadUsd), rows.Sum(r => r.ProfitReceivedUsd), 6);
        foreach (var (country, definition) in world.Countries.Zip(scenario.Countries))
        {
            var report = country.EconomyReport!;
            var row = Assert.IsType<LivelihoodReport>(report.Livelihoods);
            var employed = Math.Max(0, report.Labour.Workforce - report.Labour.Unemployed);
            Assert.InRange(row.InformalWorkers, 0, employed);
            Assert.InRange(row.Underemployed, 0, employed);
            var fx = opening.Currencies.Single(c => c.Id == definition.CurrencyId).UnitsPerDollar;
            Assert.Equal(report.Households.Groups.Sum(g => g.Income) / fx, row.HouseholdIncomeUsd, 5);
            Assert.Equal(report.History[0].Nominal / fx + report.External.IncomeUsd, row.ResidentIncomeUsd, 5);
            Assert.InRange(row.TransitValueAddedUsd, 0, row.TransitRevenueUsd);
            Assert.InRange(row.TransitValueAddedUsd, 0, row.TransitCargoUsd);
        }
        var ireland = world.Countries.Single(c => c.Id == "IRL");
        var income = ireland.EconomyReport!.Livelihoods!;
        Assert.True(income.ForeignValueAddedUsd > 0);
        Assert.True(income.ProfitPaidAbroadUsd > 0);
        Assert.True(income.ResidentIncomeUsd < ireland.Development!.Observation.NominalOutputUsd);
        var labour = ireland.EconomyReport.Labour;
        var normal = Livelihoods.Employment(ireland, labour, 100, 92);
        var shortTime = Livelihoods.Employment(ireland, labour, 100, 55);
        Assert.True(shortTime.ShortHours > normal.ShortHours);
        Assert.Equal(normal.Informal, shortTime.Informal);
        LivingStandards Distribution(double shortHours) => EnterpriseEconomy.Households(ireland,
            ireland.EconomyReport.Finance, ireland.EconomyReport.Housing, labour, 1000, 800, 300, 600, 400,
            false, income with { Underemployed = shortHours });
        var full = Distribution(normal.ShortHours);
        var cut = Distribution(shortTime.ShortHours);
        Assert.True(cut.Groups[0].Income < full.Groups[0].Income);
        Assert.True(cut.Mobility < full.Mobility);
        Assert.Equal(1000, cut.Groups.Sum(g => g.Income), 6);
    }

    [Fact]
    public void TransitSettlesOnlyBookedFeesAndNoTollOnAnOpenStraitOrUnshippedCargo()
    {
        var sea = new MaritimeMonth(new(2000, 1, 1),
            [new("Suez", 3, 3, 2, .24, 0, 0), new("Malacca", 4, 4, 2, 0, 0, 0)],
            [new("a", "SGP", 4, 2, 1, 0, .07, 0, null), new("b", "DEU", 4, 2, 1, 0, .07, 0, null)],
            [new("industry", "a", "b", 20, 2, ["Malacca", "Suez"], 8, .24, false, 0),
             new("industry", "a", "b", 0, 0, [], 0, 0, false, 10)]);
        var rows = new List<(string Seller, string Buyer, double Cargo, double Revenue)>();
        Livelihoods.Transit(sea, (provider, payer, cargo, revenue) => rows.Add((provider, payer, cargo, revenue)));
        Assert.Equal(2, rows.Count);
        Assert.Contains(("SGP", "DEU", 20d, .07), rows);
        Assert.Contains(("EGY", "DEU", 20d, .24), rows);
        rows.Clear();
        var rerouted = sea.Shipments[0] with { Via = ["Malacca", "Cape of Good Hope"], FeesUsd = 0, Rerouted = true };
        Livelihoods.Transit(sea with { Shipments = [rerouted] },
            (provider, payer, cargo, revenue) => rows.Add((provider, payer, cargo, revenue)));
        Assert.Equal(("SGP", "DEU", 20d, .07), Assert.Single(rows));
    }
}
