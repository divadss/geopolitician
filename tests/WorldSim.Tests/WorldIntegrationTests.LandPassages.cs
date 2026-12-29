using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Theory]
    [InlineData("CZE", "DEU", "BEL")]
    [InlineData("NPL", "IND", "BGD")]
    public void OverlandTransitNeedsTwoOpenBordersAndSharesOneMonthlyLimit(string from, string via, string to)
    {
        var world = February.Value;
        var map = new LandPassages(Scenario);
        var index = world.Countries.Index().ToDictionary(c => c.Item.Id, c => c.Index);
        var a = index[from];
        var b = index[to];
        var v = index[via];
        var wars = new HashSet<string>();
        LandPassages.Month Open() => new(map, world, null, wars);
        var month = Open();
        var outbound = month.Book(a, b, 1);
        Assert.Equal(via, outbound.Via);
        Assert.InRange(outbound.Value, .01, .9);
        var rest = month.Book(b, a, 1e9);
        Assert.Equal(via, rest.Via);
        Assert.Equal(0, month.Book(a, b, 1).Value);
        Assert.Equal(outbound.Value + rest.Value, Open().Book(a, b, 1e9).Value, 6);
        Assert.Equal(outbound, Open().Book(a, b, 1));

        foreach (var pair in new[] { (from, via), (via, to), (from, to) })
        {
            wars.Add(BilateralDiplomacy.Key(pair.Item1, pair.Item2));
            Assert.Null(Open().Book(a, b, 1).Via);
            Assert.Null(Open().Book(b, a, 1).Via);
            wars.Clear();
            Assert.Equal(outbound, Open().Book(a, b, 1));
        }

        // If the transit country ceases to control the corridor, this is a
        // direct land border. Restoring the old map restores the two legs.
        var owners = Scenario.Countries.Index().SelectMany(c => c.Item.Regions.Select(_ => c.Index)).ToArray();
        var changed = map.ForOwners([.. owners.Select(o => o == v ? a : o)]);
        Assert.True(changed.Adjacent(a, b));
        Assert.Null(new LandPassages.Month(changed, world, null, wars).Book(a, b, 1).Via);
        Assert.Same(map, map.ForOwners(owners));
        Assert.Equal(outbound, Open().Book(a, b, 1));
    }

    [Theory]
    [InlineData("KOR", "JPN", false)]
    [InlineData("CHN", "FRA", false)]
    [InlineData("USA", "CAN", true)]
    public void OverlandTransitAvoidsSeaShortcutsAndDirectBorders(string seller, string buyer, bool adjacent)
    {
        var world = February.Value;
        var map = new LandPassages(Scenario);
        var index = world.Countries.Index().ToDictionary(c => c.Item.Id, c => c.Index);
        var month = new LandPassages.Month(map, world, null, new HashSet<string>());
        Assert.Equal(adjacent, map.Adjacent(index[seller], index[buyer]));
        Assert.Null(month.Book(index[seller], index[buyer], 1).Via);
    }
}
