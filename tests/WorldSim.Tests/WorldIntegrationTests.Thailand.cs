using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void ThaiProvincesKeepNationalAccountsAndHaveDistinctLabourMarkets()
    {
        var country = Scenario.Countries.Single(c => c.Id == "THA");
        var provinces = country.Regions.ToDictionary(r => r.Id);
        Assert.Equal(77, provinces.Count);
        Assert.All(provinces.Keys, id => Assert.True(RegionalProfile.For(id)?.Income > 0));
        var usd = Scenario.Currencies.Single(c => c.Id == "THB").UnitsPerDollar;
        Assert.InRange(country.Regions.Sum(r => r.MonthlyOutputMillions) * 12 / usd, 126392, 126393);
        double PerPerson(string id) => provinces[id].MonthlyOutputMillions / provinces[id].Population;
        Assert.True(PerPerson("TH-21") > PerPerson("TH-10"));
        Assert.True(PerPerson("TH-10") > 3 * PerPerson("TH-37"));
        Assert.Equal("Energy", RegionalProfile.Specialization("TH-21"));
        Assert.Equal("Vehicles", RegionalProfile.Specialization("TH-20"));
        Assert.Equal("Tourism", RegionalProfile.Specialization("TH-83"));
        var labour = country.Regions.Sum(r => r.Population) * country.Opening!.LaborForceShare;
        Assert.Equal(labour, country.Regions.Sum(r => r.Population * r.Opening!.LaborForceShare), 4);
        Assert.Equal(labour * country.Opening.Employment,
            country.Regions.Sum(r => r.Population * r.Opening!.LaborForceShare * r.Opening.Employment), 4);
        var routes = Scenario.Migration!.Routes.Where(t => provinces.ContainsKey(t.FromRegionId) &&
            provinces.ContainsKey(t.ToRegionId)).ToArray();
        Assert.Contains(routes, t => t.FromRegionId == "TH-37" && t.ToRegionId == "TH-10");
        Assert.Contains(February.Value.Migration!.Flows, t => t.FromCountryId == "THA" &&
            t.ToCountryId == "THA" && t.Moved > 0);
    }

    [Fact]
    public void RegionalDestinationsReceivePaidVisitsWithDistinctSeasonality()
    {
        var lodging = Scenario.Tourism!.Destinations.ToDictionary(r => r.RegionId);
        var phuket = lodging["TH-83"];
        Assert.True(phuket.Beds > 20000);
        Assert.True(phuket.SeasonWeights[0] > phuket.SeasonWeights[6]);
        Assert.True(lodging["TH-84"].SeasonWeights[6] > lodging["TH-84"].SeasonWeights[10]);
        var world = February.Value;
        foreach (var id in new[] { "TH-83", "TH-10", "TH-50", "TH-20", "ID-BA", "KH-17", "VN-SG", "MY-07" })
        {
            Assert.Equal(1, lodging[id].SeasonWeights.Sum(), 9);
            var visitors = world.Tourism!.Flows.Where(f => f.CrossBorder && f.ToRegionId == id).ToArray();
            Assert.True(visitors.Sum(f => f.OvernightTrips) > 0, id);
            var accounts = world.Regions.Single(r => r.Id == id).Accounts!.Tourism!;
            Assert.True(accounts.ForeignReceipts > 0);
            Assert.InRange(accounts.BedNights, 0, accounts.AvailableBedNights);
        }
    }

    [Fact]
    public void ThaiHarvestCalendarsPreserveAnnualFoodAndShareMonsoonShocks()
    {
        var ids = Scenario.Countries.Single(c => c.Id == "THA").Regions.Select(r => r.Id).ToHashSet();
        var fields = Scenario.FoodMarket!.Regions.Where(r => ids.Contains(r.RegionId)).ToArray();
        Assert.Equal(77, fields.Length);
        Assert.True(fields.Select(r => r.HarvestMonth).Distinct().Count() >= 3);
        Assert.All(fields, r =>
        {
            Assert.NotEqual(r.HarvestMonth, r.SecondHarvest);
            Assert.True(r.SecondShare > 0 && r.ContinuousShare > 0);
            Assert.Equal(1, Enumerable.Range(1, 12).Sum(r.Fraction), 10);
        });
        var delta = fields.Single(r => r.RegionId == "TH-14");
        Assert.Equal(3, delta.Harvests().Distinct().Count());
        Assert.Equal(0, delta.MonthsUntilNext(7));
        Assert.True(delta.SecondShare > fields.Single(r => r.RegionId == "TH-37").SecondShare);
        var july = new DateOnly(2002, 7, 1);
        Assert.Equal(SeasonalClimate.Monsoon(2000, july, "THA"), SeasonalClimate.Monsoon(2000, july, "KHM"));
        Assert.NotEqual(SeasonalClimate.Monsoon(2000, july, "THA"), SeasonalClimate.Monsoon(2000, july.AddYears(1), "THA"));
    }

    [Fact]
    public void ThaiReformSeparatesDistrictsAndNationalListsWithoutBackdatingSeats()
    {
        var country = Scenario.Countries.Single(c => c.Id == "THA");
        var state = February.Value.Countries.Single(c => c.Id == "THA");
        var chamber = state.Assembly!;
        Assert.Equal(393, chamber.Seats.Values.Sum());
        Assert.False(chamber.Seats.ContainsKey("thai-rak-thai"));
        Assert.Contains(state.Politics!.Parties, p => p.Id == "thai-rak-thai" && p.Admitted);
        var (seats, ballots) = PoliticalBallots.Count(country, chamber, state.Politics, new(2001, 1, 6), false);
        Assert.Equal(500, seats.Values.Sum());
        Assert.Equal(400, ballots.Sum(r => r.Seats?.Values.Sum() ?? 0));
        var list = PoliticalBallots.ThaiLists(new() { ["A"] = 91, ["B"] = 5, ["C"] = 4 }, 100);
        Assert.Equal(100, list.Values.Sum());
        Assert.True(list["B"] > 0);
        Assert.False(list.ContainsKey("C"));
    }

    [Fact]
    public void RinggitPegAndThaiExternalAccountsAreConsistent()
    {
        var world = February.Value;
        Assert.Equal(3.8, world.Currencies.Single(c => c.Id == "MYR").UnitsPerDollar, 8);
        Assert.False(EconomicHistory.ManagedFloat("MYR", new(2005, 6, 1)));
        Assert.True(EconomicHistory.ManagedFloat("MYR", new(2005, 7, 1)));
        Assert.True(EconomicHistory.ManagedFloat("THB", world.Date));
        foreach (var country in world.Countries.Where(c => RegionalProfile.RegionalMarket(c.Id)))
        {
            var fx = country.EconomyReport!.External;
            Assert.Equal(0, fx.CurrentUsd + fx.InvestmentInUsd - fx.InvestmentOutUsd +
                fx.PortfolioUsd + fx.InterventionUsd + country.Progress!.Finance.NetBorrowingUsd, 6);
            Assert.True(fx.ReservesUsd >= 0);
        }
        var provinces = world.Regions.Where(r => r.Id.StartsWith("TH-", StringComparison.Ordinal)).ToArray();
        Assert.True(provinces.Sum(r => r.Accounts!.Production.RealElectricity) > 0);
        Assert.All(provinces, r => Assert.Equal(0, r.Accounts!.StatisticalDiscrepancy, 6));
    }

    [Fact]
    public void UniversalInsuranceReachesRuralDistrictsAndNeedsFunding()
    {
        var start = PublicServiceModel.HealthPlan("THA", new(2000, 1, 1), 1, .2)!.Value;
        var full = PublicServiceModel.HealthPlan("THA", new(2003, 1, 1), 1, .2)!.Value;
        var cut = PublicServiceModel.HealthPlan("THA", new(2003, 1, 1), 0, .2)!.Value;
        Assert.Equal(start, cut);
        Assert.True(full.Share > start.Share && full.Capacity > start.Capacity);
        Assert.Null(PublicServiceModel.HealthPlan("USA", new(2003, 1, 1), 1, .2));
        var care = February.Value.Regions.Single(r => r.Id == "TH-37").PublicServices!.Healthcare!;
        Assert.InRange(care.InsuredShare!.Value, .55, .91);
        Assert.True(care.CareProvided <= care.Capacity.UsableUnits);
    }
}
