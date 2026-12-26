using System.Text.Json;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void JapanesePrefecturesKeepNationalEmploymentAndDistributeHarvestAcrossTheYear()
    {
        var c = Scenario.Countries.Single(c => c.Id == "JPN");
        var regions = c.Regions;
        Assert.Equal(47, regions.Length);
        Assert.Equal(11, regions.Select(r => c.Assembly!.Map!.Parallel!.Blocks[r.Id]).Distinct().Count());
        Assert.All(regions, r => Assert.True(RegionalProfile.For(r.Id)?.Farm > 0));
        Assert.True(regions.Select(r => RegionalProfile.Specialization(r.Id)).Distinct().Count() >= 5);
        var workforce = regions.Sum(r => r.Population) * c.Opening!.LaborForceShare;
        Assert.Equal(workforce, regions.Sum(r => r.Population * r.Opening!.LaborForceShare), 4);
        Assert.Equal(workforce * c.Opening.Employment,
            regions.Sum(r => r.Population * r.Opening!.LaborForceShare * r.Opening.Employment), 4);
        var crops = Scenario.FoodMarket!.Regions.Where(r => r.RegionId.StartsWith("JP-", StringComparison.Ordinal)).ToArray();
        Assert.Equal(47, crops.Length);
        Assert.Equal(.4 * 12 * crops.Sum(r => r.MonthlyDemand), crops.Sum(r => r.AnnualHarvest), 5);
        Assert.All(crops, r => Assert.Equal(1d, Enumerable.Range(1, 12).Sum(r.Fraction), 10));
        Assert.True(crops.Select(r => r.HarvestMonth).Distinct().Count() >= 3);
    }

    [Theory]
    [InlineData(2000, 300, 180)]
    [InlineData(2014, 300, 180)]
    [InlineData(2017, 300, 180)]
    [InlineData(2024, 300, 180)]
    public void JapaneseDietCountsSeparateListAndPluralityVotes(int year, int districts, int lists)
    {
        var country = February.Value.Countries.Single(c => c.Id == "JPN");
        Assert.DoesNotContain("JP22", country.Assembly!.Seats.Keys);
        Assert.Equal(500, country.Assembly.Seats.Values.Sum());
        var definition = Scenario.Countries.Single(d => d.Id == country.Id);
        var (seats, ballots) = PoliticalBallots.Count(definition, country.Assembly, country.Politics!, new(year, 6, 25), false);
        Assert.Equal(districts + lists, seats.Values.Sum());
        Assert.Equal(districts, ballots.Sum(r => r.Seats!.Values.Sum()));
        Assert.Equal(47, ballots.Count);
        Assert.All(ballots, b =>
        {
            Assert.Equal(b.Turnout, b.Votes.Values.Sum());
            Assert.Equal(b.Turnout, b.ListVotes!.Values.Sum());
        });
        Assert.Contains(ballots, b => b.Votes.Any(p => b.ListVotes![p.Key] != p.Value));
    }

    [Fact]
    public void JapaneseAgeBandsRememberCohortsAndConservePeopleThroughReload()
    {
        var d = February.Value.Countries.Single(c => c.Id == "JPN").Development!;
        var ages = d.Ages;
        var month = d.Observation with { Births = 0, Deaths = 0, NetMigration = 0 };
        var cohort = ages.Bands!.Value.Take(12).Sum();
        for (var i = 1; i <= 60; i++)
        {
            if (i == 22) ages = JsonSerializer.Deserialize<AgeStructure>(JsonSerializer.Serialize(ages))!;
            ages = PopulationDynamics.Advance("JPN", ages, ages, month with { Published = month.Published.AddMonths(i) });
            Assert.Equal(month.Population, ages.Children + ages.WorkingAge + ages.Seniors);
        }
        // January arrivals are distributed within each year of birth.
        Assert.InRange(Math.Abs(cohort - ages.Bands!.Value.Take(13).Sum()), 0, 1);
    }

    [Fact]
    public void JapaneseDebtIsHeldOnceEvenWhenTheCentralBankBuys()
    {
        var c = February.Value.Countries.Single(c => c.Id == "JPN");
        var report = c.EconomyReport!;
        var treasury = report.Treasury;
        var gross = treasury.ShortBonds + treasury.MediumBonds + treasury.LongBonds;
        var easing = MatureEconomy.Close(c, report with { Inflation = -.01 }, 0, 108, 108);
        Assert.True(easing.Easing);
        Assert.True(easing.Purchases > 0);
        Assert.Equal(gross, easing.Banks + easing.CentralBank + easing.PensionFunds + easing.Insurers +
            easing.OtherDomestic + treasury.ForeignHeld, 4);
        Assert.True(easing.NetDebtRatio < treasury.DebtRatio);
        Assert.InRange(treasury.ForeignHeld / gross, .025, .06);
        var tightening = MatureEconomy.Close(c, report, .04, 100, 108);
        Assert.False(tightening.Easing);
        Assert.True(tightening.Purchases < 0);
        Assert.Equal(easing.NetDebtRatio, tightening.NetDebtRatio);
    }

    [Fact]
    public void JapaneseGridConservesFlowsAndFuelAndLeavesOkinawaIsolated()
    {
        var p = February.Value.Power!.Countries["JPN"];
        Assert.Equal(0, p.Regions.Sum(r => r.NetIn), 7);
        Assert.Equal(0, p.Regions.Single(r => r.Region == "JP-47").NetIn);
        Assert.NotEqual(PowerMarket.JapanGrid("JP-13"), PowerMarket.JapanGrid("JP-27"));
        Assert.Equal(.4176, PowerMarket.Intertie(2, 1, 600, new(2000, 2, 1)), 8);
        Assert.Equal(.1, PowerMarket.Intertie(.1, 1, 600, new(2000, 2, 1)), 8);
        var fuels = p.Fuels.Select(f => f with { Closing = 2 }).ToArray();
        var plants = p.Plants.Select(f => f with { Capacity = 1, Output = 0, Offline = 0 }).ToArray();
        var before = fuels.Sum(f => f.Used);
        var recovered = PowerMarket.BackupGeneration(plants, fuels, 31, .3);
        Assert.True(recovered > 0);
        Assert.Equal(recovered, plants.Sum(f => f.Output), 9);
        Assert.Equal(fuels.Sum(f => f.Used) - before, fuels.Length * 2 - fuels.Sum(f => f.Closing), 9);
    }

    [Fact]
    public void JapaneseHazardsAreRepeatableAndClaimsAreFunded()
    {
        var date = new DateOnly(2000, 9, 1);
        var seed = Enumerable.Range(1, 20000).First(s => PacificHazards.Draw(s, date, "JP-46").Loss > 0);
        var shock = PacificHazards.Draw(seed, date, "JP-46");
        Assert.Equal(shock, PacificHazards.Draw(seed, date, "JP-46"));
        Assert.Equal(0, PacificHazards.Draw(seed, date, "DK-84").Loss);
        var reserve = PacificHazards.Settle(null, 10, 100, 0, .2, .8);
        var paid = PacificHazards.Settle(reserve, 10, 100, .25, .2, .8);
        Assert.Equal(reserve.Reserve, paid.Paid);
        Assert.Equal(reserve.Reserve + paid.Premium - paid.Paid, paid.Reserve, 8);
        Assert.Equal(0, PacificHazards.Settle(reserve, 0, 100, .25, .2, .8).Paid);
    }
}
