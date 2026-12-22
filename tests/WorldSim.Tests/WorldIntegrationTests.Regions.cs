using System.Text.Json;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void ItalianProvincesRetainNationalLabourTotalsAndLocalDifferences()
    {
        var country = Scenario.Countries.Single(c => c.Id == "ITA");
        var regions = country.Regions;
        var milan = regions.Single(r => r.Id == "IT-MI");
        var naples = regions.Single(r => r.Id == "IT-NA");
        Assert.Equal(110, regions.Length);
        Assert.True(milan.MonthlyOutputMillions / milan.Population > 2 * naples.MonthlyOutputMillions / naples.Population);
        Assert.True(milan.Opening!.Employment > naples.Opening!.Employment + .12);
        Assert.True(milan.Opening.PurchasingPower > naples.Opening.PurchasingPower);
        Assert.NotEqual(milan.IndustrialShare, naples.IndustrialShare);
        var workers = regions.Sum(r => r.Population) * country.Opening!.LaborForceShare;
        Assert.Equal(workers, regions.Sum(r => r.Population * r.Opening!.LaborForceShare), 5);
        Assert.Equal(workers * country.Opening.Employment,
            regions.Sum(r => r.Population * r.Opening!.LaborForceShare * r.Opening.Employment), 5);
        double[] funding = [1, 1];
        RegionalBalance.Equalize([0, 1], funding, i => i == 0 ? 80 : 20, _ => 40);
        Assert.True(funding[0] < 1 && funding[1] > 1);
        Assert.Equal(100, 80 * funding[0] + 20 * funding[1], 9);
    }

    [Fact]
    public void DistributedTravelRespectsRegionalSeasonsIslandAccessAndWorkplaces()
    {
        var tourism = Scenario.Tourism!;
        var foreign = tourism.Links.Where(l => !l.FromRegionId.StartsWith("IT-", StringComparison.Ordinal) &&
            l.ToRegionId.StartsWith("IT-", StringComparison.Ordinal)).ToArray();
        Assert.Equal(110, foreign.Select(l => l.ToRegionId).Distinct().Count());
        Assert.Equal(Exposure.For("ITA").Arrivals!.Value, foreign.Sum(l => l.AnnualOvernightDemand + l.AnnualDayDemand), 4);
        Assert.Equal(RegionalProfile.For("IT-RM")!.NationalVisits!.Value, foreign.Sum(l => l.AnnualOvernightDemand), 4);
        var mountain = tourism.Destinations.Single(d => d.RegionId == "IT-BZ");
        var coast = tourism.Destinations.Single(d => d.RegionId == "IT-RN");
        Assert.True(mountain.SeasonWeights[1] > coast.SeasonWeights[1]);
        Assert.Equal(1, coast.SeasonWeights.Sum(), 9);
        Assert.Contains(tourism.Links, l => l.ToRegionId == "IT-PA" && l.Mode == "air");
        Assert.Contains(tourism.Links, l => l.ToRegionId == "IT-PA" && l.Mode == "sea");
        Assert.Contains(Scenario.FoodMarket!.Links, l => l.ToRegionId == "IT-PA" && l.Shipping != null);
        Assert.Contains(Scenario.Migration!.Routes, l => l.FromRegionId == "IT-PA" && l.ToRegionId == "IT-MI");
        var world = February.Value;
        Assert.Contains(world.Tourism!.Flows, f => f.CrossBorder && f.ToRegionId == "IT-VE" && f.OvernightTrips > 0);
        var venice = world.Regions.Single(r => r.Id == "IT-VE");
        Assert.True(venice.Community!.Resilience!.VisitorWater > 0);
        Assert.True(RegionalBalance.VisitorLoad(venice.Accounts!.Tourism, 1000) > 0);
    }

    [Fact]
    public void ItalianBallotsKeepPartiesSeparateAndUseTheLawAtThePoll()
    {
        var c = February.Value.Countries.Single(c => c.Id == "ITA");
        var life = c.Politics!;
        var definition = life.WithParties(Scenario.Countries.Single(d => d.Id == c.Id));
        var left = life.Parties.Single(p => p.Id == "IT-DS");
        var right = life.Parties.Single(p => p.Id == "IT-FI");
        Assert.NotEqual(left.Program.Market, right.Program.Market);
        Assert.NotEqual(left.Organization!.Bloc, right.Organization!.Bloc);
        Assert.Contains(life.PartiesDetail!.Relations, t => t.Rivalry > 50);
        foreach (var (year, size, districts) in new[] { (2001, 630, 475), (2006, 630, 475), (2018, 630, 475), (2022, 630, 475) })
        {
            var (seats, ballots) = PoliticalBallots.Count(definition, c.Assembly!, life, new(year, 5, 1), false);
            Assert.Equal(size, seats.Values.Sum());
            Assert.Equal(districts, ballots.Sum(b => b.Seats?.Values.Sum() ?? 0));
            Assert.All(ballots, b => Assert.Equal(b.Turnout, b.Votes.Values.Sum()));
        }
    }

    [Fact]
    public void ItalianListThresholdUsesAllValidVotes()
    {
        var life = February.Value.Countries.Single(c => c.Id == "ITA").Politics!;
        var ballot = new Dictionary<string, double>
        {
            ["IT-DS"] = 30,
            ["IT-PPI"] = 2,
            ["IT-VERDI"] = 1,
            ["IT-FI"] = 67
        };
        var running = life.Parties.Where(p => ballot.ContainsKey(p.Id)).ToArray();
        var seats = ElectoralAlliances.ItalianLists(ballot, running, [], 398, "Coalition lists");
        Assert.Equal(398, seats.Values.Sum());
        Assert.False(seats.ContainsKey("IT-PPI"));
        Assert.False(seats.ContainsKey("IT-VERDI"));
        Assert.InRange(seats["IT-DS"], 130, 132);
        ballot["IT-FI"] = 49;
        ballot["IT-DS"] = 48;
        var premium = ElectoralAlliances.ItalianLists(ballot, running, [], 630, "Majority bonus");
        Assert.Equal(340, 630 - premium["IT-FI"]);
    }

    [Fact]
    public void NewIssuesMatureOnlyAtTheirTermAndSurviveSerialization()
    {
        var t = February.Value.Countries.Single(c => c.Id == "ITA").EconomyReport!.Treasury;
        var empty = t with { ShortBonds = 0, MediumBonds = 0, LongBonds = 0 };
        var balances = t with { ShortBonds = 12, MediumBonds = 60, LongBonds = 180 };
        var ladder = BondMaturities.Close(BondMaturities.Close(null, empty, 1), balances, 1);
        ladder = JsonSerializer.Deserialize<BondMaturities>(JsonSerializer.Serialize(ladder))!;
        Assert.Same(ladder, BondMaturities.Reconcile(ladder, balances));
        Assert.Equal(0, BondMaturities.Reconcile(ladder, empty)!.Due);
        Assert.Equal(3, BondMaturities.Reconcile(null, balances)!.Due);
        for (int i = 0; i < 11; i++)
        {
            Assert.Equal(0, ladder.Due);
            ladder = BondMaturities.Close(ladder, balances, 1);
        }
        Assert.Equal(12, ladder.Due);
        Assert.Equal(0, ladder.MediumTerm[0]);
        Assert.Equal(0, ladder.LongTerm[0]);
    }
}
