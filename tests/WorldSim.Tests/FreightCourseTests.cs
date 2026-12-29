using WorldSim.Simulation;
using static WorldSim.Simulation.SeaPassages.Basin;

namespace WorldSim.Tests;

public sealed class FreightCourseTests
{
    private static readonly DateOnly Month = new(2000, 1, 1);

    [Theory]
    [InlineData(-96.14, 19.2, "Panama")] // Veracruz
    [InlineData(4.1, 51.95, "Suez")] // Rotterdam
    public void SameBasinsCanHaveDifferentNormalRoutesAndClosuresOnlyBillTheDetour(
        double longitude, double latitude, string passage)
    {
        var trip = new SeaPassages.Voyage(new(longitude, latitude), new(139.8, 35.6), "industry");
        var open = new SeaPassages(Month, new Dictionary<string, double>());
        var corridor = SeaPassages.Corridor(Atlantic, EastAsia, trip);
        Assert.Contains(passage, corridor);
        Assert.All(open.Report(), p => Assert.Equal(0, p.Used));
        var direct = Assert.Single(open.Book(Atlantic, EastAsia, 1, trip));
        Assert.False(direct.Rerouted);
        Assert.Equal(corridor, direct.Via);
        var reverse = new SeaPassages.Voyage(trip.To, trip.From, trip.Traffic);
        Assert.Equal(corridor.Reverse(), SeaPassages.Corridor(EastAsia, Atlantic, reverse));

        var blocked = new SeaPassages(Month, new Dictionary<string, double> { [passage] = 1 });
        var alternate = Assert.Single(blocked.Book(Atlantic, EastAsia, 1, trip));
        Assert.True(alternate.Rerouted);
        Assert.DoesNotContain(passage, alternate.Via);
        Assert.Equal(0, blocked.Report().Single(p => p.Id == passage).Used);
        Assert.Equal(alternate.Fees, blocked.Report().Sum(p => p.FeesUsd), 7);
        Assert.True(alternate.Days > direct.Days);
        var restored = new SeaPassages(Month.AddMonths(1), new Dictionary<string, double>());
        Assert.Equal(direct, Assert.Single(restored.Book(Atlantic, EastAsia, 1, trip)));
    }
}
