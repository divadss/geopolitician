using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Theory]
    [InlineData("PRT", "PT-20", "PT-30")]
    [InlineData("USA", "US-HI", "US-AK")]
    [InlineData("ESP", "ES-TF", "ES-GC")]
    [InlineData("CAN", "CA-NU", "CA-NT")]
    public void IsolatedRegionsReconcileBothRegionalOutputAndNationalFuel(string id, string one, string two)
    {
        var grid = February.Value.Power!.Countries[id];
        Assert.Equal(grid.Generation, grid.Plants.Sum(p => p.Output), 8);
        Assert.Equal(grid.Generation, grid.Regions.Sum(r => r.Generation), 8);
        Assert.Equal(grid.Demand, grid.Regions.Sum(r => r.Demand), 8);
        Assert.Equal(grid.Generation + grid.Imports + grid.Storage.Sum(s => s.Discharge),
            grid.Used + grid.Lost + grid.Spill + grid.Exports + grid.Storage.Sum(s => s.Charge), 8);
        foreach (var region in new[] { one, two })
        {
            var local = Assert.Single(grid.Regions, r => r.Region == region);
            Assert.Equal(0, local.NetIn);
            Assert.True(local.Demand - local.Unserved + local.Lost <= local.Generation + 1e-8);
        }
        foreach (var f in grid.Fuels)
            Assert.Equal(f.Opening + f.Production + f.Imports, f.Used + f.Exports + f.Closing, 8);
    }
}
