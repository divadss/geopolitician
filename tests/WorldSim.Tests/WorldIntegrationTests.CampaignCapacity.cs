using System.Text.Json;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void CampaignCapacityMagazinesCannotSubstituteAndConserveAid()
    {
        var mix = new HeavyRounds(1, 2, 1);
        var first = CampaignCapacityModel.Issue(new(), mix, 40, 0, 40, new(12, 0, 0));
        Assert.Equal(new HeavyRounds(0, 20, 10), first.Magazine);
        Assert.Equal(new HeavyRounds(10, 0, 0), first.Expended);
        Assert.Equal(10d / 12, first.Coverage.Tank);
        var second = CampaignCapacityModel.Issue(first, mix, 15, 0, 40, new(5, 1, 2));
        Assert.Equal(new HeavyRounds(0, 9, 3), second.Magazine);
        Assert.Equal(new HeavyRounds(0, 1, 1), second.Coverage);
        var aid = CampaignCapacityModel.Issue(second, mix, 16, 4, 40, new(3, 0, 0));
        Assert.Equal(new HeavyRounds(2, 0, 0), aid.Expended);
        Assert.Equal(18, aid.Magazine.Total);
        Assert.Equal(2d / 3, aid.Coverage.Tank);
    }

    [Fact]
    public void CampaignCapacityShortageIsLocalToAffectedWeaponClass()
    {
        FieldReport Load(double tank) => FieldOperations.Combine(
            [new("A", "unit", "MainBattleTanks", 50, 20, 0, 0, 3, 1, 0, 0),
             new("A", "unit", "TowedArtillery", 50, 10, 0, 0, 5, 1, 0, 0)],
            [], default, null, 2000, .2, 1, 1, 0, 1, .6, .6, .7, .8, 0, 0, 0, new(tank, 1, 1));
        var empty = Load(0);
        var full = Load(1);
        Assert.True(empty.Armour < full.Armour);
        Assert.Equal(full.Ammunition.Single(a => a.Class == "Artillery"), empty.Ammunition.Single(a => a.Class == "Artillery"));
    }

    [Theory]
    [InlineData("USA")]
    [InlineData("IND")]
    public void CampaignCapacityOrdersSurviveSaveAndReleaseOnlyOnce(string id)
    {
        var force = February.Value.Security!.Defense.Single(d => d.CountryId == id) with
        {
            FieldInventory = [new(EquipmentCategory.Tanks, Scenario.Start, 3, 0, 0, 0, 0, 0, 0, 0)]
        };
        var book = WarProduction.Start(force, Scenario.Security!, Scenario.Start) with { TankOutput = 10, On = Scenario.Start };
        // The dedicated armaments factory already supplies these replacements.
        // The legacy pipeline must only place orders for a save without it.
        Assert.NotNull(force.Armaments);
        var factory = CampaignCapacityModel.Close(force, book, 1, 200, 1, 1500, 900, .7);
        Assert.Empty(factory.Capacity!.Orders);
        force = force with { Armaments = null };
        var ordered = CampaignCapacityModel.Close(force, book, 1, 200, 1, 1500, 900, .7);
        Assert.Equal(0, ordered.TankOutput);
        var saved = JsonSerializer.Deserialize<WarReadiness>(JsonSerializer.Serialize(ordered))!;
        var batch = Assert.Single(saved.Capacity!.Orders);
        Assert.Equal(3, batch.Units);
        Assert.True(batch.Due >= Scenario.Start.AddDays(150));
        var waiting = CampaignCapacityModel.Close(force, saved with { On = batch.Due.AddDays(-1), TankOutput = 10 }, 0, 0, 0, 0, 0, 0);
        Assert.Equal(0, waiting.TankOutput);
        Assert.Single(waiting.Capacity!.Orders);
        var finished = CampaignCapacityModel.Close(force, waiting with { On = batch.Due }, 0, 0, 0, 0, 0, 0);
        Assert.Equal(3, finished.TankOutput);
        Assert.Empty(finished.Capacity!.Orders);
        Assert.True(finished.Capacity.LabourScar > 0 && finished.Capacity.LabourScar < saved.Capacity.LabourScar);
        Assert.True(finished.Capacity.Specialists < 1);
        Assert.True(finished.Capacity.Friction < saved.Capacity.Friction);
        Assert.True(finished.Capacity.MerchantShare < saved.Capacity.MerchantShare);
    }

    [Fact]
    public void CampaignCapacityCannibalizationClosesBothLedgers()
    {
        var row = new FieldInventory(EquipmentCategory.Tanks, Scenario.Start, 0, 3, 0, 0, 0, 0, 0, 0)
        {
            Workshops = [new("MainBattleTanks", 60, Light: 2, Heavy: 1)]
        };
        var after = FieldOperations.SettleLand(row, Scenario.Start.AddDays(1), [], [], 0, .6, 0);
        Assert.Equal(1, after.Cannibalized);
        Assert.Equal(1, after.Destroyed);
        Assert.Equal(2, after.Repaired);
        Assert.Equal(0, after.InRepair);
        Assert.Equal(1, Assert.Single(after.Workshops!.Value).Missing);
        var normal = FieldOperations.SettleLand(row, Scenario.Start.AddDays(1), [], [], 1, .6, 0);
        Assert.Equal(0, normal.Destroyed);
        Assert.Equal(3, normal.Repaired + normal.InRepair);
    }

    [Fact]
    public void CampaignCapacityTreatyScopeFollowsTheatreAndNotIdentity()
    {
        var pact = new DefensePact("test", "test", Scenario.Start, false, ["A", "B"], 1, []) { ExcludedRegions = ["island"] };
        var war = new DisputeState("war", "war", "C", "A", "", "", 0, 0, Scenario.Start, null, null, "",
            [new("one", "island", "A", Scenario.Start, 0, 0, 0, 0, [0])]);
        Assert.False(pact.AppliesTo(war));
        Assert.True((pact with { ExcludedRegions = null }).AppliesTo(war));
        Assert.True(pact.AppliesTo(war with { Battles = war.Battles.Add(war.Battles[0] with { Id = "two", RegionId = "home" }) }));
    }
}
