using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void SouthernAfricaPreservesNationalControlsAndLocatesGeneration()
    {
        var definition = Scenario.Countries.Single(c => c.Id == "ZAF");
        var regions = definition.Regions;
        Assert.Equal(9, regions.Length);
        Assert.All(regions, r => Assert.NotNull(RegionalProfile.For(r.Id)));
        var workforce = regions.Sum(r => r.Population) * definition.Opening!.LaborForceShare;
        Assert.Equal(workforce, regions.Sum(r => r.Population * r.Opening!.LaborForceShare), 4);
        Assert.Equal(workforce * definition.Opening.Employment,
            regions.Sum(r => r.Population * r.Opening!.LaborForceShare * r.Opening.Employment), 4);
        Assert.InRange(regions.Sum(r => r.MonthlyOutputMillions) * 12 /
            Scenario.Currencies.Single(c => c.Id == "ZAR").UnitsPerDollar, 151752, 151754);
        Assert.True(regions.Max(r => r.MonthlyOutputMillions / r.Population) >
            2 * regions.Min(r => r.MonthlyOutputMillions / r.Population));
        var power = February.Value.Power!.Countries["ZAF"];
        Assert.Equal("ZA-MP", power.Plants[0].Region);
        Assert.Equal("ZA-WC", power.Plants[3].Region);
        Assert.Equal(power.Generation, power.Regions.Sum(r => r.Generation), 6);
        Assert.Contains(power.Contracts!, c => c.Supplier == "MOZ" && c.Minimum > 0);
        Assert.True(power.Regions.Single(r => r.Region == "ZA-MP").Generation > power.Generation * .6);
    }

    [Theory]
    [InlineData(.02)]
    [InlineData(.19)]
    [InlineData(.74)]
    [InlineData(.96)]
    [InlineData(1)]
    public void SouthernAfricaRationingConservesLoadAndProtectsServices(double shortage)
    {
        var cuts = PowerRestrictions.Allocate(shortage)!;
        Assert.Equal(shortage, cuts.Industry * .4 + cuts.Households * .5 + cuts.Essential * .1, 10);
        Assert.True(cuts.Industry >= cuts.Households && cuts.Households >= cuts.Essential);
        Assert.Null(PowerRestrictions.Allocate(0));
    }

    [Fact]
    public void SouthernAfricaDistributesDutiesWithoutCreatingMoney()
    {
        var world = February.Value;
        // The first industrial deliveries clear in February. Redistribute their
        // paid duties at the next close, using the same opening FX on both sides.
        var engine = new WorldEngine(Scenario);
        while (world.Date.Month == 2) world = engine.Advance(world, true);
        var pool = SouthernAfrica.Pool(world, Scenario);
        Assert.Equal(5, pool.Count);
        Assert.Equal(0, pool.Values.Sum(), 8);
        Assert.Contains(pool.Values, x => x > 0);
        Assert.All(world.Countries.Where(c => pool.ContainsKey(c.Id)),
            c => Assert.Equal("SACU", c.EconomyReport!.Customs!.Authority));
        Assert.DoesNotContain("ZWE", pool.Keys);
        var quotes = world.Currencies.ToDictionary(c => c.Id, c => c.UnitsPerDollar);
        while (world.Date.Month == 3) world = engine.Advance(world, true);
        Assert.True(pool.Values.Count(amount => amount > 0) >= 2);
        foreach (var id in pool.Keys.Append("ZWE"))
        {
            var currency = Scenario.Countries.Single(c => c.Id == id).CurrencyId;
            var state = world.Countries.Single(c => c.Id == id);
            var budget = state.Budget!;
            Assert.Equal(pool.GetValueOrDefault(id) * quotes[currency], budget.CustomsSettlement, 6);
            Assert.Equal(budget.CentralRevenue + pool.GetValueOrDefault(id) * quotes[currency],
                FiscalPolicy.OwnReceipts(budget), 6);
            var receipts = state.PublicAccounts!.Months[^1].Charges.Revenue;
            var duties = state.EconomyReport!.Treasury.Receipts.Customs;
            var shared = Math.Max(0, budget.CustomsSettlement);
            Assert.Equal(duties + shared, receipts.Customs, 6);
            Assert.Equal(Math.Max(0, budget.DevelopmentAid) + budget.EuropeanGrants +
                budget.CompactGrants + budget.CompactProjects, receipts.Grants, 6);
        }
    }

    [Fact]
    public void SouthernAfricaCareImprovesWithServicesAndResourceAccess()
    {
        var country = February.Value.Countries.Single(c => c.Id == "BWA");
        var month = new DateOnly(2001, 6, 1);
        var healthy = country with { Development = country.Development! with { Health = .95 } };
        var strained = country with { Development = country.Development! with { Health = .1 } };
        var better = SouthernAfrica.Care(healthy, month)!;
        var worse = SouthernAfrica.Care(strained, month)!;
        Assert.True(better.Treatment > worse.Treatment);
        Assert.True(better.Burden < worse.Burden);
        Assert.True(better.Life > worse.Life);
        Assert.True(better.Mortality < worse.Mortality);
    }

    [Fact]
    public void SouthernAfricaUsesSurveySharesChronicCareAndPartySuccession()
    {
        var country = February.Value.Countries.Single(c => c.Id == "ZAF");
        var economy = country.EconomyReport!;
        Assert.InRange(economy.Households.Gini, .49, .56);
        Assert.InRange(economy.Labour.YouthRate, .41, .46);
        Assert.InRange(economy.Labour.Mismatch, 1, economy.Labour.Unemployed);
        Assert.True(economy.Labour.Discouraged > 0);
        Assert.True(country.Safety!.Months[0].IntentionalHomicideVictims > 0);
        Assert.Equal(.127, country.Progress!.Care!.Hiv, 6);
        Assert.Contains(country.Progress.Minerals, m => m.Mineral == "Platinum group" && m.Extracted > 0);
        var definition = Scenario.Countries.Single(c => c.Id == country.Id);
        var elected = ClosePoliticalMonth(country, definition, new(2000, 7, 1));
        var next = ClosePoliticalMonth(elected, definition, new(2000, 8, 1));
        Assert.Single(next.Politics!.Parties, p => p.Id == "ZA5");
        Assert.DoesNotContain(next.Politics.Parties, p => p.Id == "ZA20");
        Assert.Equal(country.Assembly!.Seats, next.Assembly!.Seats);
        var zimbabwe = February.Value.Countries.Single(c => c.Id == "ZWE");
        Assert.Equal(0, SouthernAfrica.Disruption(zimbabwe));
        Assert.Equal(SouthernAfrica.Disruption(zimbabwe), SouthernAfrica.Disruption(zimbabwe with { Id = "AAA" }));
        Assert.Equal(0, SouthernAfrica.Disruption(country));
    }
}
