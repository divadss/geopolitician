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
        Assert.True(month.GatewayAccess(a, b) > 0);
        Assert.True(month.GatewayAccess(b, a) > 0);
        var outbound = Assert.IsType<TransitDelivery>(month.Book(a, b, 1));
        Assert.Equal(via, outbound.Via);
        Assert.InRange(outbound.ValueUsd, .01, .9);
        var declined = Open();
        Assert.Empty(declined.ReserveTrains((i, j) => i == a && j == b ? 1e9 : 0, .4));
        Assert.Equal(outbound, declined.Book(a, b, 1));
        var shared = Open();
        var room = Open().Book(a, b, 1e9)!.ValueUsd;
        var rail = shared.ReserveTrains((i, j) => i == a && j == b || i == b && j == a ? room : 0, .2);
        Assert.Equal(2, rail.Count);
        Assert.All(rail.Values, trip => Assert.True(trip.ValueUsd > .2 * room));
        Assert.True(rail.Values.Sum(trip => trip.ValueUsd) <= room + 1e-8);
        var unused = shared.Book(a, b, 1e9)?.ValueUsd ?? 0;
        Assert.Equal(room, unused + rail.Values.Sum(trip => trip.ValueUsd), 7);
        var itinerary = Assert.IsType<OverlandJourney>(outbound.Journey);
        Assert.InRange(itinerary.DistanceKm, 1, 1800);
        Assert.InRange(itinerary.Days, 2, 29);
        var poorRoads = Enumerable.Repeat(1d, world.Countries.Length).ToArray();
        poorRoads[v] = 1.5;
        var slow = new LandPassages.Month(map, world, poorRoads, wars).Book(a, b, 1)!;
        Assert.True(slow.Journey!.Days > itinerary.Days);
        Assert.True(slow.ValueUsd < outbound.ValueUsd);
        var countries = Scenario.Countries.SelectMany(c => c.Regions.Select(r => (r.Id, Country: c.Id)))
            .ToDictionary(p => p.Id, p => p.Country);
        var edges = Exposure.LandCrossings(Scenario).ToHashSet();
        Assert.Equal([from, via, to], itinerary.Regions.Select(id => countries[id]).Distinct());
        foreach (var (left, right) in itinerary.Regions.Zip(itinerary.Regions.Skip(1)))
            Assert.True(edges.Contains((left, right)) || edges.Contains((right, left)));
        var rest = Assert.IsType<TransitDelivery>(month.Book(b, a, 1e9));
        Assert.Equal(via, rest.Via);
        Assert.Null(month.Book(a, b, 1));
        Assert.Equal(outbound.ValueUsd + rest.ValueUsd, Open().Book(a, b, 1e9)!.ValueUsd, 6);
        Assert.Equal(outbound, Open().Book(a, b, 1));

        foreach (var pair in new[] { (from, via), (via, to), (from, to) })
        {
            wars.Add(BilateralDiplomacy.Key(pair.Item1, pair.Item2));
            Assert.Equal(0, Open().GatewayAccess(a, b));
            Assert.Equal(0, Open().GatewayAccess(b, a));
            Assert.Null(Open().Book(a, b, 1));
            Assert.Null(Open().Book(b, a, 1));
            wars.Clear();
            Assert.Equal(outbound, Open().Book(a, b, 1));
        }

        // If the transit country ceases to control the corridor, this is a
        // direct land border. Restoring the old map restores the two legs.
        var owners = Scenario.Countries.Index().SelectMany(c => c.Item.Regions.Select(_ => c.Index)).ToArray();
        var changed = map.ForOwners([.. owners.Select(o => o == v ? a : o)]);
        Assert.True(changed.Adjacent(a, b));
        Assert.Null(new LandPassages.Month(changed, world, null, wars).Book(a, b, 1));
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
        Assert.Null(month.Book(index[seller], index[buyer], 1));
    }
}
