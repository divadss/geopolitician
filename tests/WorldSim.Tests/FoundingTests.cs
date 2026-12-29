using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class FoundingTests
{
    private static Scenario Scenario => WorldTestData.Opening;
    private static readonly Lazy<WorldState> Start = new(() => new WorldEngine(Scenario).Create());
    private static readonly Lazy<IReadOnlyDictionary<string, RegionPrice>> Prices =
        new(() => StatePrices.Prepare(Scenario, Start.Value));

    [Fact]
    public void EffectiveDateIsAfterCloseAndNeverRequiresMoreThanFortyDays()
    {
        var shortest = 41;
        var longest = 0;
        for (var day = new DateOnly(2000, 1, 1); day.Year < 2400; day = day.AddDays(1))
        {
            var date = FoundingCatalog.EffectiveOn(day);
            int days = date.DayNumber - day.DayNumber;
            shortest = Math.Min(shortest, days);
            longest = Math.Max(longest, days);
            Assert.Equal(2, date.Day);
        }
        Assert.Equal(8, shortest);
        Assert.Equal(38, longest);
        Assert.Equal(new DateOnly(2000, 2, 2), FoundingCatalog.EffectiveOn(new(2000, 1, 1)));
        Assert.Throws<InvalidOperationException>(() => FoundingCatalog.EffectiveOn(new(9999, 12, 1)));
    }

    [Fact]
    public void TariffSeparatesThePortFromTheCoastAndIsIndependentOfLaterDamage()
    {
        var prices = Prices.Value;
        Assert.Equal(Start.Value.Regions.Length, prices.Count);
        Assert.All(prices.Values, p =>
        {
            Assert.True(p.Credits >= 250 && p.Credits % 25 == 0);
            Assert.InRange(p.Factors.Adjustment, -25, 45);
        });
        var capital = prices["CZ-10"];
        Assert.Equal(1000, capital.Credits);
        Assert.Equal(0, capital.Factors.Adjustment);
        Assert.Equal(0, capital.ExternalNeighbours);
        Assert.Equal(.0642, capital.HarvestCover!.Value, 4);
        Assert.Equal("ocean", prices["GB-LONDON"].Port);
        Assert.Equal(0, prices["GB-LONDON"].CoastKm);
        Assert.Equal("inland", prices["AZ-BA"].Port);
        Assert.True(prices["DE-HH"].Factors.Coast > 0);
        Assert.Contains(prices.Values, p => p is { CoastKm: > 0, Port: "none", Factors.Coast: > 0 });
        Assert.Equal(125, StatePrices.Round(112.5));
        Assert.Throws<ArgumentException>(() => StatePrices.Prepare(Scenario, Start.Value with { Revision = 1 }));
        var revised = StatePrices.Prepare(Scenario with { StatePriceReference = "AT-9" }, Start.Value);
        Assert.Equal(1000, revised["AT-9"].Credits);
        Assert.NotEqual(1000, revised["CZ-10"].Credits);
    }

    [Fact]
    public void SameConstitutionIsFreeAndTheRouteDoesNotCompoundTheCharterPremium()
    {
        var parent = Scenario.Countries.Single(c => c.Id == "CZE");
        var government = Start.Value.Countries.Single(c => c.Id == parent.Id).Institutions!;
        var current = FoundingCatalog.Current(parent, government);
        Assert.Equal("parliament", current.Id);
        Assert.Equal(0, current.Premium(1000, current));
        Assert.Equal(27, FoundingCatalog.Routes.Select(x => x.Id).Distinct().Count());
        Assert.Equal(16, FoundingCatalog.Forms.Select(x => x.Id).Distinct().Count());
        Assert.Equal(6, FoundingCatalog.Forms.Count(f => f.Crown.Length > 0));
        Assert.Equal(100, FoundingCatalog.Forms.Single(f => f.Id == "parliamentCrown").Premium(1000, current));
        var dictator = FoundingCatalog.Forms.Single(f => f.Id == "personal");
        var coup = FoundingCatalog.Routes.Single(f => f.Id == "coup");
        Assert.Equal(1750, 1000 + dictator.Premium(1000, current) + coup.Premium(1000));
        Assert.Equal(Power.Decide, dictator.Powers.Budget);
        Assert.Equal(Power.Propose, current.Powers.Budget);
        Assert.Equal(current, FoundingCatalog.Current(parent with { Id = "OTHER" }, government));
    }
}
