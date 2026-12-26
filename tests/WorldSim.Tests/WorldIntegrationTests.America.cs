using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void AmericanStatesPreserveNationalTotalsAndSeparateStatisticalAreas()
    {
        var country = Scenario.Countries.Single(c => c.Id == "USA");
        var regions = country.Regions;
        var states = regions.Where(r => !PopulationScope.Separate(country.Id, r.Id)).ToArray();
        Assert.Equal(51, states.Length);
        Assert.All(states, r => Assert.NotNull(AmericanState.For(r.Id)));
        Assert.True(PopulationScope.Separate(country.Id, "PRI"));
        Assert.False(PopulationScope.Separate(country.Id, "US-DC"));
        Assert.True(PopulationScope.Separate("CHN", "MAC"));
        Assert.False(PopulationScope.Separate("MAC", "MAC"));
        Assert.True(states.Select(r => r.Opening!.Employment).Distinct().Count() > 20);
        Assert.True(states.Select(r => r.Opening!.PurchasingPower).Distinct().Count() > 40);
        Assert.True(states.Select(r => r.IndustrialShare).Distinct().Count() > 30);
        Assert.True(states.Select(r => r.OpeningTechnology).Distinct().Count() > 30);
        Assert.True(AmericanState.For("US-CA")!.Rent > AmericanState.For("US-MS")!.Rent);
        var california = February.Value.Regions.Single(r => r.Id == "US-CA").Housing!;
        var mississippi = February.Value.Regions.Single(r => r.Id == "US-MS").Housing!;
        Assert.True(california.Price > mississippi.Price && california.Rent > mississippi.Rent);
        Assert.NotEqual("Bubble risk", california.Phase);
        Assert.Equal("Vehicles", RegionalProfile.Specialization("US-MI"));
        var jobs = states.Sum(r => r.Population) * country.Opening!.LaborForceShare;
        Assert.Equal(jobs, states.Sum(r => r.Opening!.LaborForceShare * r.Population), 4);
        Assert.Equal(jobs * country.Opening.Employment,
            states.Sum(r => r.Opening!.LaborForceShare * r.Population * r.Opening.Employment), 4);
    }

    [Fact]
    public void AmericanCongressRenewsByClassAndReapportionsAfterCensus()
    {
        var life = February.Value.Countries.Single(c => c.Id == "USA").Politics!;
        var map = life.Congress!;
        var def = Scenario.Countries.Single(c => c.Id == "USA");
        var plan = def.Assembly!.Map!.Federal!;
        var renewal = def.Charter!.Representation!.Renewal!;
        Assert.Equal(50, map.Districts.Count);
        Assert.Equal(435, map.Districts.Values.Sum());
        Assert.Equal(52, map.Districts["US-CA"]);
        Assert.Equal(55, map.Senators.Count(s => s.Party == "US8"));
        Assert.All(map.Districts.Keys, id => Assert.Equal(2, map.Senators.Count(s => s.State == id)));
        var residents = Scenario.Countries.Single(c => c.Id == "USA").Regions.ToDictionary(r => r.Id, r => r.Population);
        var poll = new DateOnly(2000, 11, 7);
        var (seats, ballots) = FederalElections.House(life, map, poll, plan);
        Assert.Equal(435, seats.Values.Sum());
        Assert.Equal(50, ballots.Count);
        var voted = FederalElections.Close(life, new(2000, 12, 1), life.Parties, life.Regions, residents, plan, renewal, 435)!;
        Assert.Same(map.Districts, voted.Districts);
        Assert.Equal(33, voted.Senators.Count(s => s.PollYear == 2000));
        Assert.Equal(map.Senators.Where(s => s.Class != 1), voted.Senators.Where(s => s.Class != 1));
        residents["US-WY"] = residents["US-CA"];
        var next = FederalElections.Close(life with { Congress = voted }, new(2001, 1, 1), life.Parties, life.Regions, residents, plan, renewal, 435)!;
        Assert.Equal(2000, next.CensusYear);
        Assert.True(next.Districts["US-WY"] > 1);
        Assert.Equal(435, next.Districts.Values.Sum());
        Assert.Equal(voted.Senators.ToArray(), next.Senators.ToArray());
        var midterm = FederalElections.Close(life with { Congress = next }, new(2002, 12, 1), life.Parties, life.Regions, residents, plan, renewal, 435)!;
        Assert.Equal(33, midterm.Senators.Count(s => s.PollYear == 2002));
        Assert.Same(next.Districts, midterm.Districts);
    }

    [Fact]
    public void AmericanElectorsCanChooseTheRunnerUpInThePopularVote()
    {
        var state = February.Value.Countries.Single(c => c.Id == "USA");
        var country = Scenario.Countries.Single(c => c.Id == "USA");
        var poll = new DateOnly(2000, 11, 7);
        var plan = country.Assembly!.Map!.Federal!;
        var result = ExecutiveCalendar.Advance(state, country, poll).ExecutiveCycle!.Result!;
        Assert.Equal(538, result.States.Sum(r => r.Electors.Values.Sum()));
        Assert.Equal(3, result.States.Single(r => r.State == "US-DC").Electors.Values.Sum());
        Assert.DoesNotContain(result.States, r => r.State == "PRI");
        Assert.Equal("Al Gore", result.Candidates["US1"]);
        Assert.Equal("George W. Bush", result.Candidates["US8"]);
        Dictionary<string, long> nearTie = new() { ["US1"] = 501, ["US8"] = 499 };
        Assert.Single(FederalElections.Allocate("US-CA", 52, nearTie, poll, plan).Electors);
        Assert.Equal(2, FederalElections.Allocate("US-ME", 2, nearTie, poll, plan).Electors.Count);
        Assert.Equal(2, FederalElections.Allocate("US-NE", 3, nearTie, poll, plan).Electors.Count);
        var life = state.Politics!;
        var test = life with
        {
            Regions = [.. life.Regions.Select(r => r with
            {
                Support = [.. life.Parties.Select(p => p.Id switch
                {
                    "US1" => r.Id is "US-CA" or "US-TX" or "US-NY" ? 0d : 56,
                    "US8" => r.Id is "US-CA" or "US-TX" or "US-NY" ? 100d : 44,
                    _ => 0d
                })]
            })]
        };
        var counted = FederalElections.President(test, poll, [new("A", "US1", "A"), new("B", "US8", "B")], plan);
        Assert.Equal("US1", counted.Winner);
        Assert.True(counted.States.Sum(s => s.Votes.GetValueOrDefault("US1")) < counted.States.Sum(s => s.Votes.GetValueOrDefault("US8")));
    }

    [Fact]
    public void AmericanTravelServesMultipleDestinationsAndConnectsEveryState()
    {
        var states = Scenario.Countries.Single(c => c.Id == "USA").Regions
            .Where(r => AmericanState.For(r.Id) != null).Select(r => r.Id).ToHashSet();
        var domestic = Scenario.Migration!.Routes.Where(r => states.Contains(r.FromRegionId) && states.Contains(r.ToRegionId));
        Assert.True(states.SetEquals(domestic.Select(r => r.FromRegionId)));
        Assert.True(states.SetEquals(domestic.Select(r => r.ToRegionId)));
        var links = Scenario.Tourism!.Links;
        Assert.Contains(links, l => l.FromRegionId == "US-NY" && l.ToRegionId == "US-CA" && l.Mode == "air");
        Assert.Contains(links, l => states.Contains(l.ToRegionId) && l.GatewayRegionId != null &&
            l.GatewayRegionId != l.ToRegionId && states.Contains(l.GatewayRegionId) && l.Mode == "air");
        var visits = February.Value.Tourism!.Flows.Where(f => f.CrossBorder && f.OvernightTrips > 0 && states.Contains(f.ToRegionId));
        Assert.True(visits.Select(f => f.ToRegionId).Distinct().Count() > 30);
    }
}
