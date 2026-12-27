using System.Text.Json;
using WorldSim.Core;
using WorldSim.Data;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void RuralLabourAndServicesCloseWithTheNationalLedgers()
    {
        var world = February.Value;
        foreach (var id in new[] { "UGA", "RWA", "TZA", "KEN", "ETH", "BDI", "ZMB", "MWI" })
        {
            var nation = Scenario.Countries.Single(c => c.Id == id);
            var country = world.Countries.Single(c => c.Id == id);
            var jobs = country.EconomyReport!.Industries;
            var basis = RuralProfile.For(id)!;
            var development = country.Development!;
            var rural = development.Rural!;
            Assert.Equal(basis.Farm!.Value, jobs[0].Workers / jobs.Sum(x => x.Workers), 5);
            Assert.Equal(basis.Electricity, rural.Electricity);
            Assert.Equal(basis.Water, rural.DrinkingWater);
            Assert.InRange(rural.UnderFiveDeaths, 1, development.Observation.Deaths);
            Assert.Equal(development.Observation.Population,
                development.Ages.WorkingAge + development.Ages.Seniors + development.Ages.Children);
            Assert.True(nation.Regions.Select(r => Math.Round(r.MonthlyOutputMillions / r.Population, 8)).Distinct().Count() > 1);
            Assert.InRange(rural.OwnConsumption, 0, 1);
        }
        var uganda = world.Countries.Single(c => c.Id == "UGA");
        var services = uganda.Development!.Rural!;
        Assert.Equal(.074, services.Electricity!.Value, 5);
        Assert.Equal(.1439, services.UnderFiveRisk!.Value, 5);
        Assert.NotNull(services.Gateway);
        Assert.True(services.OwnConsumption > 0);
        var saved = JsonSerializer.Serialize(uganda, ScenarioLoader.JsonOptions);
        Assert.Equal(services, JsonSerializer.Deserialize<CountryState>(saved, ScenarioLoader.JsonOptions)!.Development!.Rural);
    }

    [Fact]
    public void RuralHouseholdsCannotSellOrEatTheSameFoodTwice()
    {
        var u = February.Value.Countries.Single(c => c.Id == "UGA");
        foreach (var (available, domestic, donated, cash) in new (double, double, double, double)[]
            { (75, 40, 8, 24), (100, 0, 10, 0), (100, 100, 0, 20), (170, 100, 100, 200), (0, 0, 0, 0) })
        {
            var (report, purchased) = RuralEconomy.Allocate(u, 100, available, domestic, donated, cash, .35);
            var consumed = report.OwnConsumption + purchased + donated;
            Assert.InRange(report.OwnConsumption, 0, domestic);
            Assert.InRange(purchased, 0, cash + 1e-8);
            Assert.InRange(consumed, 0, Math.Min(100, available) + 1e-8);
            Assert.Equal(consumed, 20 * report.Lower + 60 * report.Middle + 20 * report.Upper, 7);
        }
        foreach (var region in February.Value.Regions)
        {
            if (region.Accounts?.Food is not { Access: { } access } food) continue;
            var served = .2 * access.Lower + .6 * access.Middle + .2 * access.Upper;
            Assert.Equal(food.Consumed, served * food.Demand, 7);
            Assert.InRange(access.OwnConsumption, 0, food.Consumed + 1e-8);
        }
        var poor = RuralEconomy.Allocate(u, 100, 100, 0, 0, 45, 0).Access;
        Assert.True(poor.Lower < poor.Upper);
    }

    [Fact]
    public void RuralCalendarPreservesAnnualCropsAcrossBothSeasons()
    {
        var crops = Scenario.FoodMarket!.Regions;
        var central = crops.Single(c => c.RegionId == "UG-CENTRAL");
        var north = crops.Single(c => c.RegionId == "UG-NORTHERN");
        Assert.Collection(central.Harvests(), month => Assert.Equal(6, month), month => Assert.Equal(12, month));
        Assert.Single(north.Harvests());
        Assert.Equal(1, Enumerable.Range(1, 12).Sum(central.Fraction), 10);
        Assert.Equal(5, central.MonthsUntilNext(6));
        Assert.Equal(0, central.MonthsUntilNext(11));
        Assert.InRange(central.OpeningStock / central.MonthlyDemand, 5, 8);
        Assert.True(central.OpeningStock + central.AnnualHarvest >= 17 * central.MonthlyDemand);
        Assert.True(RuralProfile.Season((4, 10), 4) > RuralProfile.Season((4, 10), 7));
    }

    [Fact]
    public void RuralMigrationIncludesEachInhabitedRegionAndOverseasRoutesRespondToPortClosures()
    {
        var routes = Scenario.Migration!.Routes.ToLookup(r => r.FromRegionId);
        foreach (var nation in Scenario.Countries)
        {
            var ids = nation.Regions.Where(r => r.Population > 0).Select(r => r.Id).ToHashSet();
            if (ids.Count < 2) continue;
            foreach (var id in ids)
                Assert.Contains(routes[id], r => ids.Contains(r.ToRegionId) && r.ToRegionId != id && r.MonthlyCapacity > 0);
        }
        var access = new InlandTrade(Scenario);
        var world = February.Value;
        var closed = world with
        {
            CivilTransport = world.CivilTransport! with
            {
                Terminals = [.. world.CivilTransport.Terminals.Select(t => t with { Available = t.Available with { Food = 0 } })]
            }
        };
        Assert.True(access.Overseas("UGA", "USA"));
        Assert.False(access.Overseas("UGA", "UGA"));
        Assert.True(access.Gateway(world, "UGA")!.Value.Availability > 0);
        Assert.Equal(0, access.Gateway(closed, "UGA")!.Value.Availability);
    }

    [Fact]
    public void RuralPresidentialCalendarsUseTheTermRatherThanOriginalAccession()
    {
        var country = Scenario.Countries.Single(c => c.Id == "UGA");
        var current = February.Value.Countries.Single(c => c.Id == "UGA");
        var playable = PoliticalOpening.Prepare(country, Scenario.Start);
        var law = playable.ExecutiveElectionLaw!;
        Assert.Equal(new DateOnly(1996, 5, 9), current.ExecutiveCycle!.LastElection);
        Assert.Equal(new DateOnly(2001, 3, 8), current.ExecutiveCycle.NextElection);
        var projected = current.ExecutiveCycle.NextElection;
        var end = new DateOnly(2001, 5, 12);
        for (var term = 0; term < 20; term++)
        {
            Assert.InRange(end.DayNumber - projected.DayNumber, 61, 90);
            projected = ExecutiveCalendar.ProjectElection(law, projected, law.TermYears);
            end = end.AddYears(law.TermYears);
        }

        // Historical candidate lists are meaningful only in the reference experiment.
        var archive = new WorldEngine(WorldTestData.Reference).Create().Countries.Single(c => c.Id == "UGA");
        var poll = new DateOnly(2001, 3, 12);
        Assert.Equal(poll, archive.ExecutiveCycle!.NextElection);
        var winner = ExecutiveCalendar.Advance(archive with { GovernmentSupport = 20 }, country, poll);
        Assert.Equal("movement-challenger", winner.ExecutiveCycle!.PendingTransition!.Winner!.PartyId);
        var reelected = ExecutiveCalendar.Advance(archive with { GovernmentSupport = 80 }, country, poll);
        Assert.Equal("movement-incumbent", reelected.ExecutiveCycle!.PendingTransition!.Winner!.PartyId);
        Assert.Equal(new DateOnly(2002, 12, 27), Scenario.Countries.Single(c => c.Id == "KEN").ExecutiveElectionLaw!.FirstElection);
    }
}
