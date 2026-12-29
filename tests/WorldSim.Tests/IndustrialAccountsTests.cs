using WorldSim.Core;
using WorldSim.Data;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed class IndustrialAccountsTests
{
    [Fact]
    public void MonthlyCalendarsPreserveAnnualChapterAmountsAndBusinessResearchUsesTheSamePeriod()
    {
        foreach (var route in new[] { ("CHN", "JPN"), ("JPN", "CHN"), ("USA", "CAN"), ("CAN", "USA") })
        {
            var profile = IndustrialAccounts.Route(route.Item1, route.Item2)!;
            Assert.Equal(12, Enumerable.Range(1, 12).Sum(profile.Factor), 10);
            for (var i = 0; i < 4; i++)
                Assert.Equal(profile.Weights[i], profile.Months!.Average(m => m[i]), 10);
        }
        Assert.Equal(1, IndustrialAccounts.Route("CZE", "DEU")!.Factor(1));
        Assert.Null(IndustrialAccounts.Route("CZE", "USA"));
        Assert.Equal(.66 / 1.10, IndustrialAccounts.BusinessShare("CZE")!.Value, 10);
        Assert.Equal(1.67 / 2.39, IndustrialAccounts.BusinessShare("DEU")!.Value, 10);
        Assert.Equal(.90 / 1.62, IndustrialAccounts.BusinessShare("NOR")!.Value, 10);
        Assert.Null(IndustrialAccounts.BusinessShare("JPN"));
    }

    [Fact]
    public void JanuaryClosesWithMeasuredIndustrialSharesSeasonalOrdersAndAssessedDuties()
    {
        var scenario = ScenarioLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "scenarios", "00-world.json"));
        var engine = new WorldEngine(scenario);
        var world = engine.Create();
        while (world.Date < new DateOnly(2000, 2, 1)) world = engine.Advance(world, true);
        var countries = world.Countries.ToDictionary(c => c.Id);
        var regions = world.Regions.ToDictionary(r => r.Id);
        IndustryBranch[] Branches(string id) => [.. countries[id].EconomyReport!.Industries.Where(b =>
            b.Name is "Mining" or "Metals" or "Chemicals" or "Machinery" or "Vehicles" or "Electronics" or "Construction" or "Textiles")];
        double Share(string id, Func<IndustryBranch, double> metric)
        {
            var branches = Branches(id);
            return metric(branches.Single(b => b.Name == "Construction")) / branches.Sum(metric);
        }
        Assert.Equal(133950d / (28673 + 557603 + 133950), Share("CZE", b => b.ValueAdded), 9);
        Assert.Equal(416.16 / (56.86 + 1333.1 + 416.16), Share("CZE", b => b.Workers), 9);
        Assert.Equal(63055d / (4202 + 241395 + 63055), Share("DEU", b => b.Payroll), 9);
        Assert.Equal(5624d / (1129 + 85190 + 5624), Share("DEU", b => b.Investment), 9);
        Assert.Equal(35169919d / (587392 + 101022856 + 35169919), Share("JPN", b => b.ValueAdded), 9);
        Assert.Equal(38234d / 173575, IndustrialAccounts.Survey("DEU")!.Inputs["Vehicles"].Imported, 9);
        Assert.Equal(122867240d / 308161226, IndustrialAccounts.Survey("JPN")!.Inputs["Machinery"].Intensity, 9);
        foreach (var country in scenario.Countries.Where(c => c.Id is "CZE" or "DEU" or "JPN"))
        {
            var accounts = country.Regions.Select(r => regions[r.Id].Accounts!).ToArray();
            var state = countries[country.Id];
            var sectors = state.EconomyReport!.Industries;
            Assert.Equal(accounts.Sum(a => a.Expenditure.FixedInvestment), sectors.Sum(s => s.Investment), 5);
            Assert.Equal(accounts.Sum(a => a.Production.Industry.ValueAdded), Branches(country.Id).Sum(s => s.ValueAdded), 5);
            Assert.Equal(accounts.Sum(a => a.Production.Gdp), accounts.Sum(a => a.Expenditure.Gdp), 5);
            var contracts = state.EconomyReport.Suppliers;
            var stock = Assert.IsType<InputStocks>(state.Development!.Stocks);
            var dispatch = contracts.Sum(c => c.DeliveredUsd + c.ExportDiscountUsd);
            Assert.Equal(dispatch, stock.ArrivedUsd + stock.InTransitUsd, 7);
            Assert.Equal(stock.OpeningUsd + stock.ArrivedUsd + stock.AdaptedUsd, stock.UsedUsd + stock.ClosingUsd, 7);
            var fill = Math.Min(1, (stock.OpeningUsd + dispatch - stock.InTransitUsd) / stock.DemandUsd);
            var mix = IndustrialAccounts.Survey(country.Id)!.Inputs["Vehicles"].Imported;
            var vehicles = state.Progress!.Chains.Single(c => c.Sector == "Vehicles");
            Assert.Equal(1 - mix * (1 - fill), vehicles.SupplierCoverage, 9);
        }
        SupplyContract Contract(string seller, string buyer) => countries[buyer].EconomyReport!.Suppliers
            .Single(s => s.Historical && s.Supplier == seller);
        Assert.Equal(233.612228 * .524472162813012, Contract("JPN", "CHN").OrderedUsd, 7);
        Assert.Equal(132.682400 * .864273117835609, Contract("CHN", "JPN").OrderedUsd, 7);
        var canadianGoods = Contract("CAN", "USA");
        Assert.Equal(952.087379 * .913808497116812, canadianGoods.OrderedUsd, 7);
        var duties = canadianGoods.Duties!.Value;
        Assert.Equal(8446969d / 18781394589, duties.Machinery, 10);
        Assert.Equal(IndustrialAccounts.Route("CAN", "USA")!.Average(duties, 1), canadianGoods.Tariff, 10);
        Assert.True(canadianGoods.DeliveredUsd > 0);
        Assert.True(countries["USA"].EconomyReport!.Customs!.IndustrialDutyUsd >= canadianGoods.DeliveredUsd * canadianGoods.Tariff);
    }
}
