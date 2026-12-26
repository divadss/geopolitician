using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void OpeningSupportBalancesNationalReturnsWithLocalStrength()
    {
        (string Id, long Residents)[] regions = [("province", 17), ("islands", 9), ("mainland", 74)];
        double[] target = [39, 43, 11, 7];
        PartyBase?[] profiles = [null, null,
            new(new Dictionary<string, double> { ["province"] = 7 }, .002),
            new(new Dictionary<string, double> { ["islands"] = 13 }, .002)];
        var fitted = OpeningSupport.Fit(regions, target, profiles);
        Assert.All(fitted, row => Assert.Equal(100, row.Sum(), 9));
        for (var i = 0; i < target.Length; i++)
        {
            var national = fitted.Select((s, j) => s[i] * regions[j].Residents / 100).Sum();
            Assert.InRange(national, target[i] - .001, target[i] + .001);
        }
        Assert.InRange(fitted[0][2], 63, 65);
        Assert.InRange(fitted[1][3], 76, 78);
        Assert.InRange(fitted[2][2], 0, .1);
        Assert.InRange(fitted[2][3], 0, .1);
        Assert.Equal([39d, 43d, 11d, 7d], target);
        var all = OpeningSupport.Fit([("remote", 0)], [0, 0], [null, null]);
        Assert.Equal([50d, 50d], all[0]);
    }

    [Theory]
    [InlineData("CAN", "CA18", "CA-QC", "CA-ON", 30, 55)]
    [InlineData("GBR", "GB11", "GB-ABD", "GB-CMN", 13, 36)]
    [InlineData("GBR", "GB12", "GB-CMN", "GB-ABD", 6, 21)]
    [InlineData("GBR", "GB17", "GB-BLA", "GB-ABD", 3, 16)]
    [InlineData("ESP", "ES604", "ES-B", "ES-M", 20, 42)]
    [InlineData("ESP", "ES627", "ES-TF", "ES-M", 11, 36)]
    [InlineData("CHE", "CH23", "CH-TI", "CH-BE", 12, 35)]
    [InlineData("ITA", "IT25", "IT-BZ", "IT-AO", 27, 85)]
    [InlineData("ITA", "IT28", "IT-AO", "IT-BZ", 20, 80)]
    public void RegionalPartiesContestTheirOwnElectoratesOnTheOpeningSurvey(
        string code, string party, string area, string outside, double floor, double ceiling)
    {
        var c = RegimeCountry(code);
        var life = c.Politics!;
        var index = life.Parties.ToList().FindIndex(p => p.Id == party);
        Assert.True(index >= 0);
        double In(string id) => life.Regions.Single(r => r.Id == id).Support[index];
        Assert.InRange(In(area), floor, ceiling);
        Assert.InRange(In(outside), 0, .5);
        var p = life.Parties[index];
        Assert.InRange(p.Support, .75 * p.Base, 1.25 * p.Base);
        Assert.All(life.Regions, r => Assert.Equal(100, r.Support.Sum(), 7));
        if (p.Organization?.Home != null) Assert.Equal(area, p.Organization.Home);
    }

    [Fact]
    public void RegionalPartiesRemainViableOutsideParliamentAndBothLanguagesCompeteInTheCapital()
    {
        var b = RegimeCountry("BEL").Politics!;
        var flemish = b.Parties.ToList().FindIndex(p => p.Id == "BE21");
        var french = b.Parties.ToList().FindIndex(p => p.Id == "BE31");
        var brussels = b.Regions.Single(r => r.Id == "BE-BRU");
        Assert.True(brussels.Support[flemish] > 1);
        Assert.True(brussels.Support[french] > 5);
        Assert.True(b.Regions.Single(r => r.Id == "BE-WHT").Support[french] > 10);
        Assert.True(b.Regions.Single(r => r.Id == "BE-VAN").Support[french] < 1);

        var gb = RegimeCountry("GBR");
        Assert.False(gb.Assembly!.Seats.ContainsKey("GB17"));
        var next = ClosePoliticalMonth(gb, Scenario.Countries.Single(c => c.Id == gb.Id), new(2001, 1, 1));
        Assert.Contains(next.Politics!.Parties, p => p.Id == "GB17");
        Assert.False(next.Assembly!.Seats.ContainsKey("GB17"));
    }
}
