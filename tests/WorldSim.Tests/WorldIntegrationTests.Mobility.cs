using System.Text.Json;
using WorldSim.Core;
using WorldSim.Data;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void LabourMobilityBalancesWorkersWagesAndRecurringTransfersWithoutNewResidents()
    {
        var world = February.Value;
        var engine = new WorldEngine(Scenario);
        var opening = Scenario.Migration!.OpeningCommunities!.Value;
        Assert.Contains(opening, x => x is { Home: "MEX", Host: "USA", Residents: 9245920 });
        long prior = opening.Sum(x => x.Residents);
        for (var month = 1; month <= 2; month++)
        {
            while (world.Date < Scenario.Start.AddMonths(month)) world = engine.Advance(world, true);
            var results = world.Countries.Select(c => c.EconomyReport!.Labour.Mobility!).ToArray();
            var links = world.Countries.SelectMany(c => c.Progress!.Diaspora).ToArray();
            var crossBorder = world.Migration!.Flows.Where(f => f.FromCountryId != f.ToCountryId).Sum(f => (long)f.Moved);
            var stock = links.Sum(x => x.Residents);
            Assert.Equal(prior + crossBorder - 2 * links.Sum(x => x.Returned), stock);
            prior = stock;
            Assert.All(links, link => Assert.InRange(link.TemporaryWorkers + link.PendingReturns, 0, link.Residents));
            Assert.Equal(results.Sum(x => x.TemporaryWorkers), results.Sum(x => x.WorkersAbroad));
            Assert.Equal(results.Sum(x => x.IncomingCommuters), results.Sum(x => x.OutgoingCommuters));
            Assert.Equal(0, results.Sum(x => x.CommuterIncomeUsd), 6);
            Assert.Equal(results.Sum(x => x.RemittancesReceivedUsd), results.Sum(x => x.RemittancesPaidUsd), 6);
            Assert.Contains(results, x => x.VisasIssued > 0 && x.VisasExpired > 0);
            Assert.Contains(results, x => x.IncomingCommuters > 0 && x.CommuterIncomeUsd < 0);
            Assert.True(world.Countries.Single(c => c.Id == "MEX").EconomyReport!.Labour.Mobility!.RemittancesReceivedUsd > 0);
            var island = world.Countries.Single(c => c.Id == "NZL").EconomyReport!.Labour.Mobility!;
            Assert.Equal(0, island.IncomingCommuters + island.OutgoingCommuters);
        }
    }

    [Fact]
    public void LabourMobilityRemittanceLimitPreservesSmallFlowsAndScalesWithoutReversal()
    {
        static double Net(double offer, double spending) => offer * WorldEngine.RemittanceShare(offer, spending, 100);
        Assert.Equal(5, Net(5, 60));
        Assert.InRange(Net(25, 60), 15, 25);
        Assert.InRange(Net(1000, 60), 29, 30);
        Assert.True(Net(25, 30) < Net(25, 60));
        Assert.Equal(0, Net(1000, 0));
    }

    [Fact]
    public void WorkPermitExpiryQueuesReturnsWithoutManufacturingDeparture()
    {
        var old = JsonSerializer.Deserialize<MigrationCommunity>("""{"host":"QAT","residents":12000,"qualified":450}""", ScenarioLoader.JsonOptions)!;
        Assert.Equal(0, old.TemporaryWorkers + old.PendingReturns);
        var stock = old with { TemporaryWorkers = 2400 };
        var closed = WorkPermits.Close(stock, 1000, 0, Scenario.Start);
        Assert.Equal(0, closed.Issued);
        Assert.Equal(100, closed.Expired);
        Assert.Equal(100, closed.Community.PendingReturns);
        Assert.Equal(2300, closed.Community.TemporaryWorkers);
        Assert.Equal(stock.Residents, closed.Community.Residents);
        var open = WorkPermits.Close(stock, 1000, 1, Scenario.Start);
        Assert.InRange(open.Issued, 1, 1000);
        Assert.True(open.Expired < closed.Expired);
        Assert.Equal(open.Community.Residents, stock.Residents);
        var full = WorkPermits.Close(stock with { Residents = 2400 }, 1000, 1, Scenario.Start);
        Assert.Equal(0, full.Issued);
    }
}
