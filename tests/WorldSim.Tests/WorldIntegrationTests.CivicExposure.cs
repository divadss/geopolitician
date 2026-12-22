using System.Collections.Immutable;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void MonthlyImportWeightsSurviveTheInvoiceAndMatchTheAssessedDuty()
    {
        var world = February.Value;
        var observed = world.Countries.SelectMany(c => c.EconomyReport!.Suppliers)
            .Where(s => s.Duties?.Basket != null).ToArray();
        Assert.NotEmpty(observed);
        Assert.Contains(observed, x => x.Tariff != (x.Duties!.Value with { Basket = null }).Average);
        foreach (var invoice in observed)
        {
            var rates = invoice.Duties!.Value;
            var w = rates.Basket!.Value;
            var amount = w.Machinery * rates.Machinery + w.Electronics * rates.Electronics +
                w.Metals * rates.Metals + w.Vehicles * rates.Vehicles;
            Assert.Equal(amount / (w.Machinery + w.Electronics + w.Metals + w.Vehicles), invoice.Tariff, 13);
        }
    }

    [Fact]
    public void VisitorMarketsReachDistantOriginsWhileFarmingContinuesOutsideTheHarvest()
    {
        var world = February.Value;
        var incoming = world.Tourism!.Flows.Where(f => f.CrossBorder && f.ToRegionId.StartsWith("IL-", StringComparison.Ordinal)).ToArray();
        Assert.Contains(incoming, f => f.FromRegionId.StartsWith("US-", StringComparison.Ordinal) && f.OvernightTrips > 0);
        Assert.Contains(incoming, f => f.Mode == "road" && f.DayTrips > 0);
        Assert.Contains(incoming, f => f.Purpose == "Pilgrimage");
        Assert.Contains(world.Tourism.Flows, f => f.Mode == "rail" && f.OvernightTrips > 0);
        var c = world.Countries.Single(c => c.Id == "ISR");
        var singapore = world.Countries.Single(x => x.Id == "SGP");
        Assert.True(singapore.EconomyReport!.Labour.Mobility!.IncomingCommuters > 0);
        var fields = c.EconomyReport!.Industries.Single(x => x.Name == "Agriculture");
        Assert.True(fields.Workers > 0 && fields.Payroll > 0 && fields.ValueAdded > 0);
        var profiles = Scenario.FoodMarket!.Regions.Where(r => r.RegionId.StartsWith("IL-", StringComparison.Ordinal));
        Assert.True(profiles.Sum(p => p.AnnualHarvest) < 12 * profiles.Sum(p => p.MonthlyDemand));
        var ties = c.Society!.Civic!.Relations;
        Assert.Contains(ties, t => t.Partner == "JOR" && t.Accord);
        Assert.Contains(ties, t => t.Partner == "PSX" && t.Contact > 0 && !t.Recognized);
        Assert.All(world.Regions.Where(r => r.Community?.Resilience != null), r =>
        {
            var local = r.Community!.Resilience!;
            Assert.InRange(local.WaterInvestment, 0, r.Community.LocalBudget);
            Assert.InRange(local.Risk, 0, 1);
            Assert.InRange(local.Groundwater, 0, 1);
        });
    }

    [Fact]
    public void DirectPremierBallotKeepsTheAssemblyAndDoesNotPresetTheWinner()
    {
        var c = February.Value.Countries.Single(c => c.Id == "ISR");
        Assert.Equal(1.5, c.Politics!.System.Threshold);
        var amendment = new ElectoralAct(Threshold: 3.25, EffectiveFrom: new(2010, 5, 1));
        Assert.Equal(1.5, PoliticalBallots.Apply(c.Politics.System, amendment, new(2010, 4, 30)).Threshold);
        Assert.Equal(3.25, PoliticalBallots.Apply(c.Politics.System, amendment, new(2010, 5, 1)).Threshold);
        var day = ElectionCalendar.PremierPoll(c.Id)!.Value;
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var newLeader = ElectionCalendar.ElectPremier(c with { GovernmentSupport = 0 }, day, events);
        var retained = ElectionCalendar.ElectPremier(c with { GovernmentSupport = 100 }, day, null);
        Assert.Single(events);
        Assert.Equal(c.Assembly!.Seats, newLeader.Assembly!.Seats);
        Assert.Equal(c.NextElection, newLeader.NextElection);
        Assert.NotEqual(retained.NationalOffice!.Name, newLeader.NationalOffice!.Name);
        Assert.Equal(c.NationalOffice!.Name, retained.NationalOffice.Name);
        Assert.Same(c, ElectionCalendar.ElectPremier(c, day.AddDays(1), null));
    }

    [Fact]
    public void WaterProjectsRequireCoastalAccessFundingAndTime()
    {
        var c = February.Value.Countries.Single(x => x.Id == "ISR");
        var r = February.Value.Regions.Single(x => x.Id == "IL-HA");
        LocalResilience Run(bool coast, double budget)
        {
            LocalResilience? previous = null;
            for (var i = 0; i < 36; i++)
                previous = CivicExposure.Region(c, r, previous, new DateOnly(2000, 2, 1).AddMonths(i), 2000,
                    0, coast, .6, 1, budget, .4, .6);
            return previous!;
        }
        var plant = Run(true, r.NominalOutput);
        Assert.True(plant.Desalination > 0 && plant.ElectricityShare > 0);
        Assert.Equal(0, Run(false, r.NominalOutput).Desalination);
        Assert.Equal(0, Run(true, 0).Desalination);
        Assert.InRange(plant.Groundwater, 0, .999);
    }
}
