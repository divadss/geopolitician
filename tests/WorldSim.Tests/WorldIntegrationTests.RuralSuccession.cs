using System.Text.Json;
using WorldSim.Core;
using WorldSim.Data;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Theory]
    [InlineData("CZE", "CZ-10")]
    [InlineData("SVK", "SK-NI")]
    public void FarmStoresRemainConservedWhenARegionBecomesIndependent(string country, string area)
    {
        var engine = new WorldEngine(Scenario);
        var opening = February.Value;
        var date = opening.Date.AddDays(1);
        var parent = opening.Countries.Single(c => c.Id == country);
        var politics = parent.Politics!;
        var troubled = parent with { Politics = politics with { Power = politics.Power with { Stability = 12, Legitimacy = 15 } } };
        var national = new CivilConflict(country, "domestic", country, opening.Date, opening.Date, "Challenger",
            CivilTransition.Change, 15, 70, CivilTransition.CivilWar,
            [new(area, 82, 0, 60, 75, 35, 40, 35)], 2, 0);
        var government = new RegionalMovement("REG-" + area, country, area, area, .4, .4, .2, .2, .6,
            78, .05, 79, 6, "Insurgency", null, 0, 180, 0, LocalRevenueUsd: 5);
        var month = opening.International ?? new(opening.Date, null, [], [], [], [], [], [], []);
        var divided = engine.ReviewConstitution(opening with
        {
            Date = date,
            Countries = opening.Countries.Replace(parent, troubled),
            Security = opening.Security! with { CivilConflicts = [national] },
            International = month with { Factions = [new("local-" + area, country, area, .82, 0, null, false)] },
            Constitution = new([], [], []) { Order = TerritorialOrder.Empty with { Movements = [government] } }
        });

        var successor = Assert.Single(divided.Constitution!.States, s => s.Parent == country);
        var child = divided.Countries.Single(c => c.Id == successor.Id);
        Assert.Null(child.Primary);
        var assets = Assert.IsType<RuralInventory>(child.InheritedRural);
        var json = JsonSerializer.Serialize(assets, ScenarioLoader.JsonOptions);
        Assert.Equal(assets, JsonSerializer.Deserialize<RuralInventory>(json, ScenarioLoader.JsonOptions));
        var parentAssets = divided.Countries.Single(c => c.Id == country).InheritedRural!;
        Assert.Equal(parent.Primary!.MillCapacity, assets.MillCapacity + parentAssets.MillCapacity, 6);
        Assert.Equal(parent.Primary.Paper, assets.Paper + parentAssets.Paper, 6);
        Assert.Equal(parent.Primary.Recycled, assets.Recycled + parentAssets.Recycled, 6);
        var close = engine.Advance(divided with { Date = new(2000, 2, 29) }, true);
        Assert.Null(close.Countries.Single(c => c.Id == child.Id).InheritedRural);
        Assert.Null(close.Countries.Single(c => c.Id == country).InheritedRural);
        var oldGoods = parent.EconomyReport!.Merchandise!.Products;
        var home = divided.Countries.Single(c => c.Id == country);
        var allocation = child.InheritedMerchandise;
        Assert.NotEmpty(allocation);
        var copy = JsonSerializer.Serialize(allocation, ScenarioLoader.JsonOptions);
        Assert.Equal<MerchandiseStock>(allocation, JsonSerializer.Deserialize<MerchandiseStock[]>(copy, ScenarioLoader.JsonOptions)!);
        var next = WorldEngine.PartitionMerchandise(home, .1, .2);
        var firstClose = close.Countries.Single(c => c.Id == country);
        var secondClose = close.Countries.Single(c => c.Id == child.Id);
        Assert.True(firstClose.InheritedMerchandise.IsDefaultOrEmpty);
        Assert.True(secondClose.InheritedMerchandise.IsDefaultOrEmpty);
        Assert.Contains(allocation, p => p.Transit > 0 && p.ForeignStock > 0);
        foreach (var (k, last) in oldGoods.Index())
        {
            var a = firstClose.EconomyReport!.Merchandise!.Products[k];
            var b = secondClose.EconomyReport!.Merchandise!.Products[k];
            Assert.Equal(last.Stock, a.Opening + b.Opening, 7);
            Assert.Equal(allocation[k].Stock, b.Opening, 7);
            Assert.Equal(last.Transit + a.Dispatched + b.Dispatched, a.Received + b.Received + a.Transit + b.Transit, 7);
            Assert.Equal(allocation[k].Transit, b.Received + b.Transit - b.Dispatched, 7);
            Assert.Equal(last.Origin, allocation[k].Origin);
            Assert.Equal(last.ForeignStock, next.Retained[k].ForeignStock + next.Released[k].ForeignStock + allocation[k].ForeignStock, 7);
            Assert.Equal(a.Opening, next.Retained[k].Stock + next.Released[k].Stock, 7);
            Assert.Equal(last.Transit, next.Retained[k].Transit + next.Released[k].Transit + allocation[k].Transit, 7);
        }

        var retained = firstClose.Primary!;
        var released = secondClose.Primary!;
        foreach (var read in new Func<RuralReport, RuralGoods>[] { r => r.Nitrogen, r => r.Timber, r => r.Feed })
        {
            var prior = read(parent.Primary!);
            var first = read(retained);
            var second = read(released);
            Assert.Equal(prior.Closing, first.Opening + second.Opening, 6);
            Assert.Equal(first.Opening + first.Produced + first.Imports - first.Used - first.Exports - first.StorageLoss, first.Closing, 6);
            Assert.Equal(second.Opening + second.Produced + second.Imports - second.Used - second.Exports - second.StorageLoss, second.Closing, 6);
        }
    }
}
