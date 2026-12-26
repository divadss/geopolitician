using WorldSim.Cli;
using WorldSim.Core;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Theory]
    [InlineData("PSX", "ZZ1")]
    [InlineData("CZE", "FJI")]
    public void ReferenceGeographyRetainsTheOriginalStatisticalTerritoryAcrossTransfers(string parent, string target)
    {
        var world = February.Value;
        var definition = Scenario.Countries.Single(c => c.Id == parent);
        var catalogue = new ReferenceGeography(Scenario);
        var rates = Scenario.Currencies.ToDictionary(c => c.Id, c => c.UnitsPerDollar);
        var before = world.Regions.ToDictionary(r => r.Id);
        var transfer = definition.Regions[0];
        var country = world.Power!.Countries[parent];
        var initial = definition.Regions.Sum(r => r.MonthlyOutputMillions / rates[definition.CurrencyId]);
        var monthly = definition.Regions.Sum(r => before[r.Id].RealOutput / rates[definition.CurrencyId]);
        var employment = definition.Regions.Sum(r => before[r.Id].Accounts!.EmployedPeople);
        var population = definition.Regions.Sum(r => r.Population);
        void Close(bool split)
        {
            foreach (var territory in definition.Regions)
                catalogue.Observe(before[territory.Id], split && transfer == territory ? target : parent,
                    territory == transfer ? -4 : 0, rates[definition.CurrencyId]);
            catalogue.Close(world.Power);
        }
        Close(false);
        Assert.Null(catalogue.Read(parent, initial));
        for (var month = 0; month < 11; month++) Close(true);
        var year = catalogue.Read(parent, initial)!;
        Assert.Equal(population - 4, year.Population);
        Assert.Equal(population - 4, year.StatisticalPopulation);
        Assert.Equal(monthly / initial, year.RealRatio, 9);
        Assert.Equal(12 * country.Generation, year.AnnualGenerationTwh, 9);
        Assert.Equal(employment, year.AnnualEmployment, 6);
        for (var month = 0; month < 12; month++) Close(false);
        Assert.Null(catalogue.Read(parent, initial));
    }
}
