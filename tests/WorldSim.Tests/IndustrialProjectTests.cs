using System.Text.Json;
using WorldSim.Core;
using WorldSim.Data;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed class IndustrialProjectTests
{
    [Fact]
    public void WorldProjectsRequireFundingAndCommissionEachUnitOnce()
    {
        var scenario = ScenarioLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "scenarios", "00-world.json"));
        var engine = new WorldEngine(scenario);
        var world = engine.Create();
        while (world.Date < scenario.Start.AddMonths(1)) world = engine.Advance(world, true);
        foreach (var id in new[] { "GNQ", "BTN", "MOZ" })
        {
            var project = world.Countries.Single(c => c.Id == id).Progress!.Industry!;
            Assert.True(project.InvestmentUsd > 0);
            Assert.Equal(0, project.OperatingShare);
            Assert.Equal(0, project.CapacityGain);
        }
        var chad = world.Countries.Single(c => c.Id == "TCD");
        Assert.Null(chad.Progress!.Industry);
        var power = world.Power!.Countries[chad.Id] with { InvestmentUsd = 5 };
        var development = chad.Development!;
        chad = chad with
        {
            EconomyReport = chad.EconomyReport! with { Funding = null },
            Development = development with { InputCoverage = 1, Observation = development.Observation with { EnergyCoverage = 1 } }
        };
        var start = scenario.Start.AddMonths(6);
        var paused = IndustrialProjects.Settle(chad, start, scenario, 5, power, 1)!;
        Assert.Equal(0, paused.Progress);
        Assert.Equal(0, IndustrialProjects.Settle(chad, start, scenario, 100, power, 0)!.Progress);
        double total = 0, deposit = 0, installed = 0;
        var units = 0;
        IndustrialProject? firstUnit = null;
        for (var month = 0; month < 50; month++)
        {
            var stage = IndustrialProjects.Settle(chad, start.AddMonths(month), scenario, 100, power, 1)!;
            total += stage.InvestmentUsd;
            deposit += stage.NewDepositTwh;
            installed += stage.AddedCapacity;
            if (stage.AddedCapacity > 0)
            {
                firstUnit ??= stage;
                units++;
            }
            Assert.Equal(total, stage.SpentUsd, 7);
            Assert.InRange(stage.SpentUsd, 0, stage.BudgetUsd);
            Assert.Equal(0, stage.CapacityGain); // No actual oil flows in this fixed power account.
            chad = chad with { Progress = chad.Progress! with { Industry = stage } };
        }
        Assert.Equal(4, units);
        Assert.Equal(1530, deposit);
        Assert.Equal(140d / 12, installed, 8);
        var completed = chad.Progress!.Industry!;
        Assert.Equal(1, completed.OperatingShare);
        Assert.Equal(0, completed.InvestmentUsd);
        var json = JsonSerializer.Serialize(completed, ScenarioLoader.JsonOptions);
        Assert.Equal(completed, JsonSerializer.Deserialize<IndustrialProject>(json, ScenarioLoader.JsonOptions));

        // Inject just the completed first stage into the ordinary monthly close.
        // Subsequent production must draw down that field without adding it again.
        var original = world.Countries.Single(c => c.Id == "TCD");
        var ready = original with { Progress = original.Progress! with { Industry = firstUnit } };
        var running = world with { Countries = world.Countries.Replace(original, ready) };
        var reserve = 0d;
        for (var month = 2; month <= 3; month++)
        {
            while (running.Date < scenario.Start.AddMonths(month)) running = engine.Advance(running, true);
            var oil = running.Power!.Countries["TCD"].Fuels[0];
            Assert.Equal(month == 2 ? 1530 : 0, oil.Discovery);
            Assert.Equal(reserve + oil.Discovery, oil.Deposit + oil.Production, 7);
            Assert.InRange(oil.Production, 0, oil.Capacity);
            if (month == 2)
            {
                Assert.True(oil.Production > 0);
                Assert.True(running.Countries.Single(c => c.Id == "TCD").Progress!.Industry!.CapacityGain > 0);
            }
            reserve = oil.Deposit;
        }

        // A seven-commodity save has no phosphate account. Create it from opening
        // estimates while preserving balances for the existing minerals.
        var nauru = world.Countries.Single(c => c.Id == "NRU");
        var index = world.Countries.IndexOf(nauru);
        var opening = nauru.Progress!;
        var legacy = nauru with { Progress = opening with { Minerals = opening.Minerals.RemoveAt(7) } };
        var restored = MaterialMarket.Clear(world with { Countries = world.Countries.SetItem(index, legacy) }, scenario);
        var ore = restored[index][7];
        Assert.Equal("Phosphate rock", ore.Mineral);
        Assert.False(ore.DocumentedOutput);
        Assert.True(ore.Depletion > 0);
        Assert.Equal(1650000, ore.Reserves + ore.Extracted, 6);
        var exhausted = ore with { Reserves = 0, Depletion = 1 };
        var closed = nauru with { Progress = opening with { Minerals = opening.Minerals.SetItem(7, exhausted) } };
        var next = MaterialMarket.Clear(world with { Countries = world.Countries.SetItem(index, closed) }, scenario)[index][7];
        Assert.Equal(0, next.Discovery);
        Assert.Equal(0, next.Extracted);
        Assert.Equal(0, next.Capacity);
        Assert.Equal(1, next.Depletion);
    }
}
