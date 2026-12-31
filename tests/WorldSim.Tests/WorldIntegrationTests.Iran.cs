using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void IranianAccountsPreserveNationalTotalsAndSpreadHarvests()
    {
        var regions = Scenario.Countries.Single(c => c.Id == "IRN").Regions;
        var rate = Scenario.Currencies.Single(c => c.Id == "IRR").UnitsPerDollar;
        Assert.Equal(5731, rate);
        Assert.InRange(regions.Sum(r => r.MonthlyOutputMillions) * 12 / rate, 109500, 109700);
        Assert.Equal(.4030591016, regions.Sum(r => r.MonthlyOutputMillions * r.IndustrialShare) /
            regions.Sum(r => r.MonthlyOutputMillions), 7);
        Assert.True(regions.Single(r => r.Id == "IR-10").IndustrialShare >
            regions.Single(r => r.Id == "IRN-3216").IndustrialShare);
        var ids = regions.Select(r => r.Id).ToHashSet();
        var crops = Scenario.FoodMarket!.Regions.Where(r => ids.Contains(r.RegionId)).ToArray();
        Assert.Equal(31, crops.Length);
        Assert.True(crops.Select(c => c.HarvestMonth).Distinct().Count() >= 3);
        Assert.All(crops, c =>
        {
            Assert.True(c.SecondHarvest > 0 && c.ContinuousShare > 0);
            Assert.Equal(1, Enumerable.Range(1, 12).Sum(c.Fraction), 10);
        });
        var crop = new StapleRegion("example", 1, 12, 4, 1, SecondHarvest: 9, SecondShare: .4)
        { ContinuousShare = .25 };
        Assert.Equal(2.25, FoodMarket.LeadTimeCover(crop, 12, 1, 1), 8);
        Assert.Equal(0, FoodMarket.LeadTimeCover(crop, 3, 1, 1), 8);
    }

    [Fact]
    public void DrylandIrrigationUsesPowerAndDepletesTheAquifer()
    {
        var world = February.Value;
        var country = world.Countries.Single(c => c.Id == "IRN");
        var region = world.Regions.Single(r => r.Id == "IR-04") with { EnergyCoverage = 1 };
        var old = region.Community!.Resilience!;
        LocalResilience Close(double grid) => CivicExposure.Region(country, region, old, world.Date, 1,
            0, false, .3, 1, 0, 0, .9, grid);
        var supplied = Close(1);
        var outage = Close(0);
        Assert.True(supplied.IrrigationShortage < outage.IrrigationShortage);
        Assert.True(supplied.ElectricityShare > outage.ElectricityShare);
        Assert.True(supplied.Groundwater < outage.Groundwater);
        Assert.True(RegionalBalance.RecoveryHiring("DZA", .70, 4, 0) > .10);
        Assert.Equal(0, RegionalBalance.RecoveryHiring("DZA", .70, 4, 1));
    }

    [Fact]
    public void VacanciesExpireButReservedConstituenciesSurvive()
    {
        var definition = Scenario.Countries.Single(c => c.Id == "IRN");
        var state = February.Value.Countries.Single(c => c.Id == "IRN");
        var chamber = state.Assembly!;
        Assert.Equal(248, PoliticalBallots.Occupied(chamber));
        foreach (var year in new[] { 2000, 2004 })
        {
            var (seats, _) = PoliticalBallots.Count(definition, chamber, state.Politics!, new(year, 2, 18), false);
            Assert.Equal(290, seats.Values.Sum());
            Assert.DoesNotContain("vacant-seats", seats.Keys);
            Assert.DoesNotContain("other-parties", seats.Keys);
            Assert.Equal(5, seats["religious-minorities"]);
            chamber = chamber with { Seats = seats };
        }
        var bill = new Bill("Electoral safeguards", new(2000, 1, 1), null, 0, 0, "Proposed", 0);
        string Review(double vote, double referral) =>
            PoliticalMonth.ConstitutionalReview(bill, state.Politics!.Power, 180, 290, vote, referral);
        Assert.Equal("Cleared", Review(1, 0));
        Assert.Equal("Returned", Review(0, 1));
        Assert.Equal("Mediated", Review(0, 0));
    }

    [Fact]
    public void MerchandiseEmbargoPermitsLicensedServicesWithoutReopeningIndustrialSales()
    {
        var engine = new WorldEngine(Scenario);
        var world = February.Value;
        var licensed = 0d;
        var goods = 0d;
        for (var month = 1; month <= 6; month++)
        {
            var report = world.Countries.Single(c => c.Id == "IRN").EconomyReport!;
            var book = report.Merchandise!;
            var orders = report.External.Other!.Orders!;
            Assert.Equal(orders.MatchedUsd, book.Invoices.Sum(v => v.Amount + v.Freight + v.Duty), 6);
            if (month == 2) Assert.True(book.Blocked > 0 && orders.MatchedUsd < orders.ApprovedUsd);
            foreach (var invoice in book.Invoices)
            {
                var industrial = invoice.Goods.Take(MerchandiseData.Goods).Sum();
                if (invoice.Seller == "USA")
                {
                    Assert.Equal(0, industrial);
                    Assert.Equal(0, invoice.Freight);
                    Assert.Equal(0, invoice.Duty);
                    licensed += invoice.Goods.Skip(MerchandiseData.Goods).Sum();
                }
                else goods += industrial;
            }
            if (month == 6) break;
            var next = world.Date.AddMonths(1);
            while (world.Date < next) world = engine.Advance(world, true);
        }
        Assert.True(licensed > 0);
        Assert.True(goods > 0);
    }

    [Fact]
    public void ImportInvoicesBalanceAndMultipleRatesEndWithoutChangingUnits()
    {
        var world = February.Value;
        var accounts = world.Countries.Select(c => c.EconomyReport!.External).ToArray();
        Assert.Equal(accounts.Sum(a => a.ExportsUsd), accounts.Sum(a => a.ImportsUsd), 5);
        var iran = world.Countries.Single(c => c.Id == "IRN").EconomyReport!.External;
        var grid = world.Power!.Countries["IRN"];
        Assert.True(grid.RetailGas is > 0 && grid.RetailGas < grid.GasPrice);
        Assert.True(grid.GasSupportUsd > 0 && grid.ReliefShare > 0);
        Assert.InRange(iran.Other!.Purchases, 800, 2300);
        Assert.True(iran.ImportsUsd >= iran.Other.Purchases);
        Assert.True(iran.Rates!.Commercial > iran.Rates.Statistical && iran.Rates.Official < iran.Rates.Statistical);
        var rates = TradeAccess.Rates(Scenario.Mandate("IRR"), iran with { FloatingAfterCrisis = true }, 7000)!;
        Assert.Equal(rates.Official, rates.Commercial);
        Assert.Equal(7000, rates.Statistical);
        Assert.Equal(0, TradeAccess.Fraction("USA", "IRN", Scenario.Start, TradeSector.Investment));
        Assert.Equal(1, TradeAccess.Fraction("IRN", "JPN", Scenario.Start, TradeSector.Energy));
        Assert.Equal(TradeAccess.Fraction("IRN", "USA", Scenario.Start, TradeSector.Payments),
            TradeAccess.Fraction("IRN", "USA", new(2009, 1, 1), TradeSector.Payments));
    }
}
