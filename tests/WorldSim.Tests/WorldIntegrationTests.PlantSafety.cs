using System.Collections.Immutable;
using System.Text.Json;
using WorldSim.Application;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    private static NuclearStation PlantMonth(NuclearStation site, PlantSafetyCalendar.Exposure exposure,
        double draw = 1, double severity = 0, double release = 1, int month = 0) =>
        PlantSafetyCalendar.Review(site, new DateOnly(2000, 1, 1).AddMonths(month), exposure,
            .8, .8, .9, 0, false, 500000, 1, draw, severity, release);

    [Fact]
    public void NuclearShutdownIsPrecautionaryAndInspectionAllowsRestart()
    {
        var site = new NuclearStation("Station", "district", .5, 15, 54);
        var safe = PlantMonth(site, default);
        var held = PlantMonth(site, new(true, true, false, false, "other", false));
        Assert.True(safe.Output > 0);
        Assert.Equal(0, held.Output);
        Assert.True(held.Safety!.ProtectedZone);
        Assert.Equal("normal", held.Safety.Condition);
        Assert.True(held.Safety.Staffing < safe.Safety!.Staffing);
        Assert.Equal(0, held.Safety.Release);
        var inspected = PlantMonth(held, default, month: 1);
        Assert.True(inspected.Output > 0);
        Assert.False(inspected.Safety!.ProtectedZone);
        Assert.Null(inspected.Safety.Controller);
        Assert.Equal(new DateOnly(2000, 3, 1), inspected.Safety.Inspected);
        Assert.Equal(2, inspected.Safety.History.Length);
        Assert.Equal("occupation", inspected.Safety.History[0].Kind);
    }

    [Fact]
    public void NuclearSafetyUsesConfirmedLocalCombatAndCurrentOccupationsOnly()
    {
        var month = new DateOnly(2000, 2, 1);
        var war = new DisputeState("war", "", "a", "b", "", "", 0, 0, month, null, null, "",
            [new("battle", "front", "b", month, 0, 0, 0, 0, [])]);
        var state = new SecurityState([], [war], Occupations: [new("front", "b", "a", "war", "war", "battle", month)],
            CivilianImpacts: [new("coast", 1, [], Reports: [new(month, "war", "sea", "incident")])]);
        var exposure = PlantSafetyCalendar.Inspect(state, "b", "front", month);
        Assert.True(exposure.Fighting);
        Assert.Equal("a", exposure.Controller);
        Assert.False(PlantSafetyCalendar.Inspect(state, "b", "inland", month).Fighting);
        Assert.True(PlantSafetyCalendar.Inspect(state, "b", "coast", month).Strike);
        var prior = state with { Disputes = [war with { PeaceOn = month.AddDays(1) }] };
        Assert.Equal(default, PlantSafetyCalendar.Inspect(prior, "b", "front", month.AddMonths(1)));
        Assert.False(PlantSafetyCalendar.Inspect(prior, "b", "coast", month.AddMonths(1)).Strike);
    }

    [Fact]
    public void NuclearSafetySeparatesWarDamageFromReleaseAndDestruction()
    {
        var site = new NuclearStation("Station", "district", .5, 35, 54);
        var strike = new PlantSafetyCalendar.Exposure(true, false, true, false, null, false);
        var minor = PlantMonth(site, strike, 0);
        Assert.Equal("minor", minor.Safety!.Condition);
        Assert.Equal(3, minor.RecoveryMonths);
        Assert.Equal(0, minor.Evacuated);
        var modern = PlantMonth(site with { Age = 0 }, strike with { Protected = true }, 0, .6);
        Assert.True(modern.Safety!.Generation > minor.Safety.Generation);
        Assert.True(modern.Safety.Standards > minor.Safety.Standards);
        var severe = PlantMonth(site, strike with { Blast = true }, 0, .2);
        Assert.Equal("serious", severe.Safety!.Condition);
        Assert.Equal(0, severe.Safety.Release);
        Assert.True(severe.Evacuated > 0);
        var lost = PlantMonth(site, strike with { Blast = true }, 0, 1, 0);
        Assert.Equal("destroyed", lost.Safety!.Condition);
        Assert.True(lost.Safety.Release > 0);
        Assert.Equal(0, lost.Capacity);
        for (var m = 1; m <= 130; m++)
        {
            lost = PlantMonth(lost, default, month: m);
            Assert.Equal(0, lost.Safety!.Release);
            Assert.Equal(0, lost.Output);
            Assert.Equal(0, lost.Capacity);
        }
        Assert.Equal(0, lost.RecoveryMonths);
        Assert.Single(lost.Safety!.History, h => h.Release > 0);
    }

    [Fact]
    public void NuclearSpillNeverDuplicatesBlastLossOrShelterAndRecoversOverYears()
    {
        var month = new DateOnly(2000, 2, 1);
        var affairs = new NuclearAffairs(ImmutableDictionary<string, NuclearPosition>.Empty, [], []);
        var blast = NuclearAftermath.Register(affairs, "r", "c", "blast", month, .5);
        var exposure = new PlantExposure(month, "r", .7, .45, .042, 3000);
        NuclearAffairs Apply(NuclearAffairs a) => NuclearAftermath.Spill(a, "r", "c", "spill", month, exposure);
        var combined = Apply(Apply(blast));
        var notice = Assert.Single(combined.Emergencies);
        var area = notice.Aftermath!;
        Assert.Equal("blast", notice.CauseId);
        Assert.Equal(.1, area.CapitalLossThisMonth, 8);
        Assert.Equal(.5, area.AcuteBurden);
        Assert.Equal(.7, area.Contamination);
        Assert.Equal(3000, notice.Plant!.Shelter);
        var reversed = NuclearAftermath.Register(Apply(affairs), "r", "c", "blast", month, .5);
        Assert.Equal(notice, Assert.Single(reversed.Emergencies));
        var harvest = NuclearAftermath.Harvest(combined, 1, new Dictionary<string, int> { ["r"] = 0 }, null);
        Assert.True(harvest![0].LostShare > .65 * area.Contamination);
        var copy = JsonSerializer.Deserialize<CivilEmergency>(JsonSerializer.Serialize(notice))!;
        var map = StrategicSituation.Read(new([], [], NuclearAffairs: combined), month);
        Assert.Equal(copy.Plant, Assert.Single(map!.Areas).Plant);
        for (var m = 1; m <= 12; m++) copy = NuclearAftermath.Recover(copy, month.AddMonths(m), null, false);
        Assert.InRange(copy.Plant!.Land, .35, .69);
        Assert.True(copy.Plant.Water < exposure.Water);
        Assert.True(copy.Plant.Exclusion > 0);
        Assert.True(copy.Burden > 0);
        Assert.Equal(0, copy.Aftermath!.CapitalLossThisMonth);
        Assert.Equal(0, copy.Aftermath.AcuteBurden);
        for (var m = 13; m <= 96; m++) copy = NuclearAftermath.Recover(copy, month.AddMonths(m), null, false);
        Assert.Equal(0, copy.Plant!.Exclusion);
        Assert.Equal(0, copy.Plant.Shelter);
    }
}
