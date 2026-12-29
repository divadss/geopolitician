using WorldSim.Simulation;
using static WorldSim.Simulation.SeaPassages.Basin;

namespace WorldSim.Tests;

public sealed class FreightCourseTests
{
    private static readonly DateOnly Month = new(2000, 1, 1);

    [Fact]
    public void DetoursReachCapeHornFromTheAtlanticAndUseTheSameGeometryInReverse()
    {
        var caribbean = new FreightCourse.Point(-71.6, 10.63);
        var cape = new FreightCourse.Point(-67, -56.75);
        var route = FreightChart.Sail(caribbean, cape);
        var reverse = FreightChart.Sail(cape, caribbean);
        Assert.Equal(route.Km, reverse.Km);
        Assert.InRange(route.Km, 10_000, 13_000);
        Assert.Contains(route.Turns, p => p.Longitude > -45 && Math.Abs(p.Latitude) < 15);
        Assert.DoesNotContain(route.Turns, p => p.Longitude < -77);
        for (var i = 0; i <= 8; i++)
        {
            var outbound = route.Position(caribbean, cape, i / 8d);
            var inbound = reverse.Position(cape, caribbean, 1 - i / 8d);
            Assert.InRange(FreightCourse.Distance(outbound, inbound), 0, .001);
        }
    }

    [Fact]
    public void OpposingShoresOfTheMalayPeninsulaDoNotConnectThroughKra()
    {
        var strait = new FreightCourse.Point(101.4, 3);
        var gulf = new FreightCourse.Point(100.5, 13.75);
        var route = FreightChart.Sail(strait, gulf);
        Assert.InRange(route.Km, 1650, 2350);
        Assert.Contains(route.Turns, p => p.Latitude < 2 && p.Longitude >= 103);
    }

    [Fact]
    public void PortsOnDifferentShoresOfOnePeninsulaRequireRealSailingTime()
    {
        var west = new FreightCourse.Point(72.8, 18.9);
        var east = new FreightCourse.Point(80.3, 13.1);
        var cargo = new SeaPassages.Voyage(west, east, "industry");
        var sea = new SeaPassages(Month, new Dictionary<string, double>());
        var scheduled = Assert.Single(sea.Book(Indian, Indian, 10, cargo));
        Assert.Empty(scheduled.Via);
        var physical = FreightChart.Sail(west, east);
        Assert.InRange(physical.Km, 1900, 2650);
        Assert.True(physical.Position(west, east, .5).Latitude < 10);
        Assert.Equal(2 + physical.Km / (19 * 1.852 * 24), scheduled.Days, 7);
    }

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
