using System.Text.Json;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Theory]
    [InlineData("CZE")]
    [InlineData("LSO")]
    public void IncomeStandardFollowsSettledLocalPurchasingPowerWithoutNormalizingDeprivation(string id)
    {
        var district = Scenario.Countries.Single(c => c.Id == id).Regions[0];
        var closed = February.Value.Regions.Single(r => r.Id == district.Id);
        Assert.Equal(1d, closed.IncomeStandard);
        var reference = RegionalEconomy.UpdateIncomeStandard(null, null);
        var immediate = RegionalEconomy.IncomeSatisfaction(2, reference);
        Assert.Equal(40, immediate, 10);
        Assert.Equal(immediate, RegionalEconomy.IncomeSatisfaction(2, 1.15), 10);
        Assert.Equal(6, RegionalEconomy.IncomeSatisfaction(1.15, 1.15), 10);
        Assert.True(RegionalEconomy.IncomeSatisfaction(2, 1.16) < immediate);
        Assert.True(RegionalEconomy.IncomeSatisfaction(2, 2) > 0);
        Assert.Equal(0, RegionalEconomy.IncomeSatisfaction(1, reference));
        Assert.Equal(-20, RegionalEconomy.IncomeSatisfaction(.5, reference), 10);

        // A windfall is not treated as a permanent standard overnight.
        Assert.Equal(RegionalEconomy.UpdateIncomeStandard(1, 2),
            RegionalEconomy.UpdateIncomeStandard(1, 1000));
        for (var month = 0; month < 48; month++)
            reference = RegionalEconomy.UpdateIncomeStandard(reference, 2);
        Assert.Equal(1.5, reference, 10);
        Assert.InRange(RegionalEconomy.IncomeSatisfaction(2, reference), 0, immediate - .1);
        Assert.True(RegionalEconomy.IncomeSatisfaction(1, reference) < 0);
        Assert.Equal(reference, RegionalEconomy.UpdateIncomeStandard(reference, null));
        var stored = closed with { IncomeStandard = reference };
        var restored = JsonSerializer.Deserialize<RegionState>(JsonSerializer.Serialize(stored))!;
        Assert.Equal(reference, restored.IncomeStandard);
        Assert.Equal(closed.PurchasingPower, restored.PurchasingPower);
        var legacy = JsonSerializer.Serialize(closed with { IncomeStandard = null });
        Assert.DoesNotContain("IncomeStandard", legacy);
        Assert.Equal(1, RegionalEconomy.UpdateIncomeStandard(
            JsonSerializer.Deserialize<RegionState>(legacy)!.IncomeStandard, .5));

        for (var month = 0; month < 48; month++)
            reference = RegionalEconomy.UpdateIncomeStandard(reference, .6);
        Assert.Equal(1.25, reference, 10);
        Assert.True(RegionalEconomy.IncomeSatisfaction(.6, reference) < -16);
        Assert.Equal(1, RegionalEconomy.UpdateIncomeStandard(1, .6));
        Assert.Equal(-16, RegionalEconomy.IncomeSatisfaction(.6, 1), 10);
    }
}
