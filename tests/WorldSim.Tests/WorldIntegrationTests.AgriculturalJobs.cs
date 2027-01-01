using System.Text.Json;
using WorldSim.Core;
using WorldSim.Data;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Theory]
    [InlineData("USA", "US-MI")]
    [InlineData("DEU", "DE-NW")]
    [InlineData("CAN", "CA-ON")]
    public void IndustrialEmploymentFollowsJobsAndCurrentOrders(string country, string region)
    {
        var world = February.Value;
        var definition = Scenario.Countries.Single(c => c.Id == country).Regions.Single(r => r.Id == region);
        var state = world.Regions.Single(r => r.Id == region);
        var report = world.Countries.Single(c => c.Id == country).EconomyReport!;
        double Change(double coverage, double? jobs)
        {
            var current = report with
            {
                Industries = [],
                External = report.External with { Other = report.External.Other! with { InputCoverage = coverage } }
            };
            var local = definition with { IndustrialShare = .25, Labor = jobs is { } share ? new(share, 160, 1) : null };
            return RegionalBalance.JobTransition(local, state, current, 0);
        }
        var stable = Change(1, .2);
        Assert.True(stable >= 0);
        Assert.Equal(stable, Change(.5, 0), 10);
        Assert.Equal(.06 * .12 * .2 * .46, stable - Change(.5, .2), 10);
        Assert.Equal(Change(.5, .25), Change(.5, null), 10);
    }

    [Fact]
    public void FarmFailuresRespondToMarketedStockAndNetDeliveries()
    {
        var food = new FoodAccounts(10, 0, 0, 0, 10, 40, 1, null);
        var local = PrimarySector.FarmGate(40, food, 1);
        Assert.Equal(local, PrimarySector.FarmGate(42, food with { HouseholdStock = 2 }, 1));
        Assert.Equal(local, PrimarySector.FarmGate(40, food with { Imports = 8, AidReceived = 2, Exports = 10 }, 1));
        Assert.Equal(local, PrimarySector.FarmGate(40, food with { AidSent = 10 }, 1));
        var exporter = PrimarySector.FarmGate(40, food with { Exports = 10 }, 1);
        Assert.True(exporter > local);
        Assert.Equal(PrimarySector.FarmGate(20, food, 1), exporter);
    }

    [Fact]
    public void FarmFailuresCannotEliminateMorePositionsThanFarmsEmploy()
    {
        var farm = February.Value.Regions.First(r => r.RuralLand != null).RuralLand!.Farm;
        Assert.Equal(0, PrimarySector.AffectedJobs(10, 0, 0, 200, 1));
        Assert.Equal(0, PrimarySector.AffectedJobs(10, 40, 80, 200, 0));
        Assert.Equal(2.5, PrimarySector.AffectedJobs(10, 40, 80, 200, .5));
        Assert.Equal(2, PrimarySector.AffectedJobs(1000, 40, 80, 2, 1));
        var shock = farm with { Failures = .5, AffectedJobs = 2.5 };
        Assert.Equal(0, RegionalBalance.FarmHiringLoss(shock, 0));
        Assert.Equal(.0125, RegionalBalance.FarmHiringLoss(shock, 200), 9);
        Assert.Equal(.03, RegionalBalance.FarmHiringLoss(shock, 20), 9);
    }

    [Fact]
    public void FarmFailuresAffectLocalJobsOnceAndLeaveTheUnderlyingTrendIntact()
    {
        const double trend = .004;
        var basis = February.Value;
        var tested = new[] { ("USA", "US-CA"), ("DEU", "DE-BY") };
        var targets = tested.Select(t => t.Item2).ToHashSet();
        var rows = basis.Regions.ToArray();
        foreach (var (i, r) in rows.Index())
        {
            if (!targets.Contains(r.Id) && r.Id != "CZ-10") continue;
            var district = r.RuralLand!;
            var land = r.Id == "CZ-10" ? district.Land with { Fields = 0, Permanent = 0, Pasture = 0 } : district.Land;
            rows[i] = r with
            {
                Community = r.Community! with { EmploymentTrend = trend, EmploymentShift = trend - .03 },
                RuralLand = district with { Land = land, Farm = district.Farm with { Failures = .5, Debt = .9 } }
            };
        }
        var engine = new WorldEngine(Scenario);
        var closed = engine.Advance(basis with { Regions = [.. rows], Date = new(2000, 2, 29) }, true);
        Assert.Equal(0, closed.Regions.Single(r => r.Id == "CZ-10").RuralLand!.Farm.AffectedJobs);
        foreach (var (country, region) in tested)
        {
            var nation = Scenario.Countries.Single(c => c.Id == country);
            var ids = nation.Regions.Select(r => r.Id).ToHashSet();
            var opening = basis.Countries.Single(c => c.Id == country).EconomyReport!;
            var jobs = opening.Industries.Single(b => b.Name == "Agriculture").Workers;
            var c = closed.Countries.Single(c => c.Id == country);
            var affected = closed.Regions.Where(r => ids.Contains(r.Id)).Sum(r => r.RuralLand!.Farm.AffectedJobs);
            Assert.InRange(affected, .01, jobs);
            Assert.Equal(affected, c.Primary!.FarmJobsLost, 6);
            var r = closed.Regions.Single(r => r.Id == region);
            var farm = r.RuralLand!.Farm;
            Assert.True(farm.AffectedJobs > 0);
            var underlying = RegionalBalance.JobTransition(nation.Regions.Single(x => x.Id == region), r, c.EconomyReport!, trend);
            var community = r.Community!;
            Assert.Equal(underlying, community.EmploymentTrend!.Value, 9);
            var loss = underlying - community.EmploymentShift;
            Assert.InRange(loss, double.Epsilon, farm.AffectedJobs / r.Accounts!.LaborForce!.Value + 1e-10);
            var json = JsonSerializer.Serialize(community, ScenarioLoader.JsonOptions);
            Assert.Equal(community.EmploymentTrend, JsonSerializer.Deserialize<Community>(json, ScenarioLoader.JsonOptions)!.EmploymentTrend);
        }
    }

    [Fact]
    public void FarmIncomeAndTheOperatingGapUseTheSameCostShare()
    {
        Assert.Equal(1, PrimarySector.NetFarmReturn(1, 1), 10);
        Assert.Equal(1, PrimarySector.NetFarmReturn(1.11, 1.25), 10);
        Assert.Equal(1.09, PrimarySector.NetFarmReturn(1.20, 1.25), 10);
        Assert.True(PrimarySector.NetFarmReturn(.90, .95) < 1);
        Assert.Equal(.5, PrimarySector.NetFarmReturn(.78, 2.6));
        Assert.Equal(1.4, PrimarySector.NetFarmReturn(2, .64));
    }
}
