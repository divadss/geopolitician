using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void ProvincialAccountsUseCensusWeightsAndSeparateCurrencyBoards()
    {
        var china = Scenario.Countries.Single(c => c.Id == "CHN");
        var mainland = china.Regions.Where(r => EconomicHistory.Province(r.Id) != null).ToArray();
        Assert.Equal(31, mainland.Length);
        Assert.Equal(42418562L, mainland.Sum(r => EconomicHistory.Province(r.Id)!.Nonlocal));
        var product = mainland.Sum(r => r.MonthlyOutputMillions);
        var people = mainland.Sum(r => r.Population);
        var accounts = mainland.Sum(r => EconomicHistory.Province(r.Id)!.Output);
        Assert.Equal(.364320234662299, mainland.Sum(r => r.Population * r.OpeningUrban!.Value) / people, 7);
        Assert.Equal(china.Opening!.LaborForceShare, mainland.Sum(r => r.Population * r.Opening!.LaborForceShare) / people, 6);
        Assert.All(mainland, r =>
        {
            Assert.Equal(EconomicHistory.Province(r.Id)!.Output / accounts, r.MonthlyOutputMillions / product, 9);
            Assert.InRange(r.Opening!.LaborForceShare, .1, .95);
        });
        var shanghai = mainland.Single(r => r.Id == "CN-SH");
        var guizhou = mainland.Single(r => r.Id == "CN-GZ");
        Assert.InRange(shanghai.MonthlyOutputMillions / guizhou.MonthlyOutputMillions * guizhou.Population /
            shanghai.Population, 9.8, 9.9);
        Assert.True(shanghai.OpeningUrban > guizhou.OpeningUrban + .5);
        Assert.True(shanghai.Opening!.Employment > guizhou.Opening!.Employment);
        Assert.True(shanghai.Opening.PurchasingPower > guizhou.Opening.PurchasingPower);
        Assert.Equal(7.8, EconomicHistory.Local("HKG")!.Convert(8.278504167, 8.278504167), 8);
        Assert.Equal(8.034, EconomicHistory.Local("MAC")!.Convert(7.5, 7.5), 8);
        Assert.Null(EconomicHistory.Local(shanghai.Id));
    }

    [Fact]
    public void WorldTradeAndLocalInvestmentReconcileWithSettledInvoices()
    {
        var world = February.Value;
        var regions = world.Regions.ToDictionary(r => r.Id);
        var books = world.Countries.Select(c => c.EconomyReport!.External).ToArray();
        Assert.All(world.Countries, c => Assert.NotNull(EconomicHistory.Commerce(c.Id)));
        Assert.Equal(books.Sum(b => b.Other?.Sales ?? 0), books.Sum(b => b.Other?.Purchases ?? 0), 5);
        Assert.Equal(books.Sum(b => b.InvestmentInUsd), books.Sum(b => b.InvestmentOutUsd), 5);
        foreach (var country in world.Countries)
        {
            var definition = Scenario.Countries.Single(c => c.Id == country.Id);
            var markets = definition.Regions.Select(r => regions[r.Id].District!.Market!).ToArray();
            Assert.Equal(country.EconomyReport!.External.InvestmentInUsd, markets.Sum(m => m.InvestmentUsd), 6);
            Assert.Equal(country.Progress!.Finance.CapitalUsd, markets.Sum(m => m.CapitalUsd), 6);
            if (country.EconomyReport.External.Other is not { } other) continue;
            Assert.InRange(other.InputCoverage, 0, 1);
            Assert.InRange(other.ExportDemand, 0, 1);
        }
        var china = world.Countries.Single(c => c.Id == "CHN");
        var book = china.EconomyReport!.External;
        Assert.InRange(book.ImportsUsd, 14000, 24000);
        Assert.InRange(book.ExportsUsd, 16000, 27000);
        Assert.InRange(book.ReservesUsd, 140000, 180000);
        Assert.Equal(157727.8745, book.ReservesUsd + book.InterventionUsd, 4);
        Assert.Equal(8.278504167, world.Currencies.Single(c => c.Id == "CNY").UnitsPerDollar, 8);
        Assert.Null(Scenario.Mandate("CNY")?.ManagedShare);
        var coast = regions["CN-GD"].District!.Market!;
        Assert.InRange(coast.Nonlocal!.Value, 14000000L, 16000000L);
        Assert.True(coast.InvestmentUsd > regions["CN-GZ"].District!.Market!.InvestmentUsd);
        Assert.Null(regions["HKG"].District!.Market!.Nonlocal);
    }

    [Fact]
    public void MissingImportedPartsConstrainAssemblyButNotPrimaryExtraction()
    {
        var countries = February.Value.Countries.ToDictionary(c => c.Id);
        var china = countries["CHN"];
        var report = china.EconomyReport!;
        var book = report.External;
        var shortage = china with
        {
            EconomyReport = report with { External = book with { Other = book.Other! with { InputCoverage = 0 } } }
        };
        var normal = MaterialMarket.Chains(china, [], countries).ToDictionary(x => x.Sector);
        var limited = MaterialMarket.Chains(shortage, [], countries).ToDictionary(x => x.Sector);
        Assert.True(normal["Electronics"].Capacity > limited["Electronics"].Capacity);
        Assert.True(normal["Vehicles"].Capacity > limited["Vehicles"].Capacity);
        Assert.Equal(normal["Vehicles"].SupplierCoverage, limited["Vehicles"].SupplierCoverage);
        Assert.Equal(normal["Metals"].Capacity, limited["Metals"].Capacity);
    }

    [Fact]
    public void PartyPlansRenewAndFamilyPolicyAllowsDifferentLocalOutcomes()
    {
        var world = February.Value;
        var china = world.Countries.Single(c => c.Id == "CHN");
        var plan = Assert.IsType<PlanningCouncil>(china.Progress!.Council);
        Assert.Equal(1996, plan.StartYear);
        Assert.Equal(1, plan.ChildLimit);
        Assert.Equal(1, plan.Reformers + plan.Planners + plan.Social, 10);
        var next = DevelopmentPlanning.Review(china, new(2001, 1, 1))!;
        Assert.Equal(2001, next.StartYear);
        Assert.Equal(1, next.Months);
        Assert.Equal(1, Scenario.OpeningLaws!["CHN"].ChildLimit);
        Assert.Equal(2, DevelopmentPlanning.Review(world.Countries.Single(c => c.Id == "CHN") with
        { Institutions = world.Countries.Single(c => c.Id == "CHN").Institutions! with { Statutes = new(ChildLimit: 2) } }, new(2016, 1, 1))!.ChildLimit);
        Assert.True(DevelopmentPlanning.BirthWeight("CN-SH", 1, .9) < DevelopmentPlanning.BirthWeight("CN-XZ", 1, .3));
        Assert.Equal(1, DevelopmentPlanning.BirthWeight("HKG", 1, 1, 0));
        Assert.Null(world.Countries.Single(c => c.Id == "IND").Progress!.Council);
        Assert.Equal(2, world.Countries.Single(c => c.Id == "VNM").Progress!.Council!.ChildLimit);
    }
}
