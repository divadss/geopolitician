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
    public void NuclearOperatingRiskCountsOnlyEligibleMonthsAndObservingDoesNotAffectTheDraw()
    {
        var site = new NuclearStation("Station", "district", 1, 25, 54);
        var observations = new List<PowerMarket.PlantMonth>();
        NuclearStation Review(NuclearStation current, bool maintenance = false, double draw = 0) =>
            PowerMarket.ReviewStation(current, .9, .9, 0, maintenance, draw, 500000, .8, 2, observations.Add);
        var routine = Review(site, draw: 1);
        var sample = Assert.Single(observations);
        Assert.False(sample.Incident);
        Assert.InRange(sample.Risk, .00001, .00002);
        Assert.True(sample.Risk > sample.LegacyRisk);
        Assert.Equal(PowerMarket.ReviewStation(site, .9, .9, 0, false, 1, 500000, .8), routine);
        var outage = Review(site);
        Assert.True(observations[1].Incident);
        Assert.Equal(36, outage.RecoveryMonths);
        Assert.Equal(0, Review(site, true).RecoveryMonths);
        Assert.Equal(0, Review(site with { Capacity = 0 }).RecoveryMonths);
        Assert.Equal(0, Review(site with { Age = 66, Life = 66 }).Capacity);
        for (var m = 0; m < 36; m++) outage = Review(outage);
        Assert.Equal(0, outage.RecoveryMonths);
        Assert.Equal(2, observations.Count);
        Assert.True(outage.Output > 0);
        Assert.Equal(36, Review(outage).RecoveryMonths);
        Assert.Equal(3, observations.Count);
    }

    [Fact]
    public void NuclearOperatingRiskReflectsSafetyStaffAndSiteScale()
    {
        var baseline = PowerMarket.OperatingRisk(.4, .9, 0, .8, 1);
        Assert.True(PowerMarket.OperatingRisk(.8, .9, 0, .8, 1) > baseline);
        Assert.True(PowerMarket.OperatingRisk(.4, .6, 0, .8, 1) > baseline);
        Assert.True(PowerMarket.OperatingRisk(.4, .9, .3, .8, 1) > baseline);
        Assert.True(PowerMarket.OperatingRisk(.4, .9, 0, .5, 1) > baseline);
        Assert.True(PowerMarket.OperatingRisk(.4, .9, 0, .8, .5) < baseline);
        Assert.Equal(PowerMarket.OperatingRisk(.4, .9, 0, .8, 3), PowerMarket.OperatingRisk(.4, .9, 0, .8, 10));
    }

    [Fact]
    public void NuclearOngoingDamageExtendsTheSameAccidentUntilDestruction()
    {
        var site = new NuclearStation("Station", "district", 1, 25, 54);
        var strike = new PlantSafetyCalendar.Exposure(true, false, true, false, null, false);
        var first = PlantMonth(site, strike with { Blast = true }, 0, .2, 0);
        var second = PlantMonth(first, strike, 0, 0, 0, month: 1);
        Assert.True(first.Safety!.Release > 0);
        Assert.True(second.Safety!.WarDamage > first.Safety.WarDamage);
        Assert.Equal(36, second.RecoveryMonths);
        Assert.Equal(0, second.Safety.Release);
        Assert.Single(second.Safety.History, h => h.Kind == "accident");
        Assert.Equal("damage", second.Safety.History.Last().Kind);
        var lost = PlantMonth(second, strike with { Blast = true }, 0, 1, 0, month: 2);
        Assert.Equal("destroyed", lost.Safety!.Condition);
        Assert.Equal(0, lost.Capacity);
        Assert.Equal(120, lost.RecoveryMonths);
    }

    [Fact]
    public void NuclearContainedAccidentDoesNotCreatePersistentRadiologicalBurden()
    {
        var month = new DateOnly(2000, 2, 1);
        var site = new NuclearStation("Station", "district", 1, 25, 54);
        NuclearStation Accident(double severity, double leakage) =>
            PlantSafetyCalendar.Review(site, month, default, .85, .85, .8, 0, false, 500000, 0, 1, severity, leakage);
        var contained = Accident(.3, 1);
        Assert.True(contained.Evacuated > 0);
        Assert.Equal(0, contained.Safety!.Release);
        Assert.Equal(0, PlantMonth(contained, default, month: 2).Evacuated);
        var leak = Accident(.95, 0);
        Assert.True(leak.Safety!.Release > Accident(.2, 0).Safety!.Release);
        Assert.Equal(0, leak.Safety.WarDamage);
        var affairs = new NuclearAffairs(ImmutableDictionary<string, NuclearPosition>.Empty, [], []);
        var load = new PlantExposure(month, "r", 0, 0, 0, contained.Evacuated);
        var local = NuclearAftermath.Spill(affairs, "r", "c", "outage", month, load);
        var recovered = NuclearAftermath.Recover(Assert.Single(local.Emergencies), month.AddMonths(1), null, false);
        Assert.Equal(0, recovered.Burden);
        Assert.Null(recovered.Plant);
        var blast = NuclearAftermath.Register(affairs, "r", "c", "blast", month, .5);
        var combined = NuclearAftermath.Spill(blast, "r", "c", "outage", month, load);
        Assert.True(NuclearAftermath.Recover(Assert.Single(combined.Emergencies), month.AddMonths(1), null, false).Burden > 0);
    }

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
    public void NuclearRegionalCareContinuesWhileReturnsRespectTheRemainingExclusion()
    {
        var month = Scenario.Start;
        var policies = Scenario.Security!.CivilianImpacts!.Value;
        var policy = policies.First(p => p.Displacement is { DailyReturnCapacity: > 0, ShelterCapacity: > 500 } &&
            p.AdditionalCareDemand > 0);
        var region = policy.RegionId;
        var country = ArmyFormations.RegionOwners(Scenario)[region];
        var host = policy.Displacement!.HostRegionId;
        var affairs = new NuclearAffairs(ImmutableDictionary<string, NuclearPosition>.Empty, [], []);
        var spill = NuclearAftermath.Spill(affairs, region, country, "spill", month,
            new(month, region, .5, .3, .018, 200));
        var state = new SecurityState([], [], BattleUpdates: [], NuclearAffairs: spill,
            CivilianImpacts: [new(region, 0, [])],
            Displacement: [new(region, host, 201, LastActiveOn: month.AddYears(-1))]);
        var impacts = new ConflictImpacts(Scenario, policies);
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var (calm, pressure) = impacts.Close(state, month, month.AddMonths(1), events);
        Assert.True(pressure![region].ExtraCareDemand > 0);
        var record = Assert.Single(calm.CivilianImpacts!.Value);
        Assert.Equal(0, record.LastExposure);
        Assert.True(record.ServiceDisruption > 0);
        var permits = new MigrationState(month, [], [],
            MonthlyReturnLimits: ImmutableDictionary<string, int>.Empty.Add(region, 100));
        var day = impacts.Accumulate(calm, month.AddMonths(1), permits, events, calm);
        Assert.Equal(200, Assert.Single(day.Displacement!.Value).Away);
        var next = impacts.Accumulate(day, month.AddMonths(1).AddDays(1), permits, events, day);
        Assert.Equal(200, Assert.Single(next.Displacement!.Value).Away);
        var fighting = state with { CivilianImpacts = [new(region, 10, [])] };
        var (combat, _) = impacts.Close(fighting, month, month.AddMonths(1), events);
        Assert.True(Assert.Single(combat.CivilianImpacts!.Value).LastExposure > .01);
        var blast = NuclearAftermath.Register(spill, region, country, "blast", month, .5);
        var mixed = calm with { NuclearAffairs = blast };
        var blocked = impacts.Accumulate(mixed, month.AddMonths(1), permits, events, mixed);
        Assert.Equal(201, Assert.Single(blocked.Displacement!.Value).Away);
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
