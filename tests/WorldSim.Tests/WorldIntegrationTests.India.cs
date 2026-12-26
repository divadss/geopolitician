using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void IndianStatesUseRelativeIncomeAndMultipleCropsWithoutChangingAnnualTotals()
    {
        var definition = Scenario.Countries.Single(c => c.Id == "IND");
        var states = definition.Regions.ToDictionary(r => r.Id);
        Assert.Equal(36, states.Count);
        Assert.All(states.Values, r => Assert.True(RegionalProfile.For(r.Id)?.Income > 0));
        var rate = Scenario.Currencies.Single(c => c.Id == "INR").UnitsPerDollar;
        Assert.InRange(states.Values.Sum(r => r.MonthlyOutputMillions) * 12 / rate, 468390, 468400);
        double PerPerson(string id) => states[id].MonthlyOutputMillions / states[id].Population;
        Assert.True(PerPerson("IN-MH") > 3 * PerPerson("IN-BR"));
        Assert.True(states["IN-DL"].OpeningUrban > states["IN-UP"].OpeningUrban);
        Assert.True(states["IN-TN"].Opening!.LaborForceShare > states["IN-UP"].Opening!.LaborForceShare);
        var crops = Scenario.FoodMarket!.Regions.Where(r => states.ContainsKey(r.RegionId)).ToArray();
        Assert.Equal(36, crops.Length);
        Assert.All(crops, crop =>
        {
            Assert.True(crop.SecondHarvest > 0 && crop.SecondHarvest != crop.HarvestMonth);
            Assert.Equal(1, Enumerable.Range(1, 12).Sum(crop.Fraction), 10);
            Assert.True(crop.OpeningStock >= 2.2 * crop.MonthlyDemand);
        });
        Assert.True(crops.Single(c => c.RegionId == "IN-PB").SecondShare > crops.Single(c => c.RegionId == "IN-AS").SecondShare);
        var summer = new DateOnly(2000, 7, 1);
        Assert.Equal(SeasonalClimate.Monsoon(2000, summer, "IND"), SeasonalClimate.Monsoon(2000, summer, "BGD"));
        Assert.True(SeasonalClimate.Monsoon(2000, summer, "IND") > SeasonalClimate.Monsoon(2000, summer.AddMonths(-6), "IND"));
        Assert.Equal(0, SeasonalClimate.Monsoon(2000, summer, "BRA"));
    }

    [Fact]
    public void IndiaRedistributesSettledBudgetsAndClassifiesPowerOnce()
    {
        var world = February.Value;
        var country = world.Countries.Single(c => c.Id == "IND");
        var states = world.Regions.Where(r => r.Id.StartsWith("IN-", StringComparison.Ordinal)).ToArray();
        Assert.Equal(36, states.Length);
        Assert.Equal(0, states.Sum(r => r.Community!.FederalTransfer), 6);
        Assert.Contains(states, r => r.Community!.FederalTransfer > 0);
        Assert.Contains(states, r => r.Community!.FederalTransfer < 0);
        Assert.True(states.Sum(r => r.Accounts!.Production.RealElectricity) > 0);
        Assert.All(states, r =>
        {
            var community = r.Community!;
            Assert.True(community.LocalBudget >= 0);
            Assert.InRange(community.InformalHousing, 0, community.Urban);
            Assert.InRange(community.Resilience!.Groundwater, 0, 1);
            Assert.Equal(r.Accounts!.Production.Gdp, r.Accounts.Expenditure.Gdp, 6);
        });
        Assert.InRange(country.Progress!.LifeExpectancy, 62, 63.5);
        var civic = country.Society!.Civic!;
        Assert.True(civic.Formalization > 0 && civic.ServiceCapacity > 0);
        var before = country with { Society = country.Society with { Civic = civic with { Formalization = 0 } } };
        Assert.True(MarketDynamics.Informality(country) < MarketDynamics.Informality(before));
        Assert.True(MarketDynamics.Collect(1000, 0, 0, 0, country).Corporation >
            MarketDynamics.Collect(1000, 0, 0, 0, before).Corporation);
        Assert.True(CivicExposure.ServiceSupply(country, civic).Digital >
            CivicExposure.ServiceSupply(country, civic with { ServiceCapacity = 0 }).Digital);
        var fx = country.EconomyReport!.External;
        Assert.Equal(0, fx.CurrentUsd + fx.InvestmentInUsd - fx.InvestmentOutUsd + fx.PortfolioUsd + fx.InterventionUsd + country.Progress.Finance.NetBorrowingUsd, 6);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(50, 17.5)]
    [InlineData(100, 21.35)]
    [InlineData(300, 35)]
    public void FederalEnergyProjectsOnlyUseAvailableCapital(double funding, double expected)
    {
        var source = February.Value.Power!.Countries["IND"];
        var grid = source.Regions[0] with { Demand = 1 };
        var book = source with
        {
            Regions = [grid with { Region = "IN-UP" }, grid with { Region = "IN-BR" }],
            Demand = 2,
            InvestmentUsd = 35
        };
        var power = new PowerSystem(Scenario.Start, new() { ["IND"] = book }, []);
        var work = new PowerConstruction();
        work.Grids.Add(("IND", 1, 1));
        work.Settle(power, g => g.Region == "IN-UP" ? funding : 0);
        Assert.Equal(expected, power.Countries["IND"].InvestmentUsd, 7);
        Assert.Equal(grid.Capacity + expected / 35, power.Countries["IND"].Regions[1].Capacity, 7);
    }

    [Fact]
    public void IndianAlliesShareNominationsAndRetainRegionalSupport()
    {
        var politics = February.Value.Countries.Single(c => c.Id == "IND").Politics!;
        var index = politics.Parties.ToList().FindIndex(p => p.Id == "IN10");
        double Support(string id) => politics.Regions.Single(r => r.Id == id).Support[index];
        Assert.True(Support("IN-WB") > Support("IN-UP"));
        var parties = politics.Parties.ToList();
        var poll = new DateOnly(2004, 4, 20);
        var alliances = Scenario.Countries.Single(d => d.Id == "IND").PoliticalBaseline!.Landscape!.Blocs!;
        ElectoralAlliances.Endorse(parties, null, alliances);
        var weights = parties.ToDictionary(p => p.Id, p => p.Support);
        var slate = new ElectoralAlliances.Nominations(parties.ToArray());
        var nominations = slate.Candidates(weights, "IN-WB", poll);
        Assert.Equal(weights.Values.Sum(), nominations.Values.Sum(), 8);
        Assert.Single(parties, p => p.Organization?.Bloc == "Left Front" && nominations.ContainsKey(p.Id));
        Assert.DoesNotContain(parties, p => p.Organization?.Bloc == "Congress alliance");
        Assert.All(parties.Where(p => p.Organization?.Bloc == null), p => Assert.Contains(p.Id, nominations.Keys));
        Assert.Contains("IN600", nominations.Keys);
        var first = nominations.ToDictionary();
        var pooled = weights.Values.Sum();
        for (var i = 1; i <= 30; i++)
        {
            var next = slate.Candidates(weights, i % 2 == 0 ? "IN-WB" : "IN-TN", poll, i);
            Assert.Equal(pooled, next.Values.Sum(), 8);
            Assert.Single(parties, p => p.Organization?.Bloc == "Left Front" && next.ContainsKey(p.Id));
        }
        Assert.Equal(first, slate.Candidates(weights, "IN-WB", poll));
        Assert.Equal(pooled, weights.Values.Sum());
    }
}
