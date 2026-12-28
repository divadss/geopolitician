using System.Collections.Immutable;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void NuclearDeliveryRequiresAvailableMeansAndInterceptionMayBePartialOrComplete()
    {
        Assert.Null(NuclearDiplomacy.Delivery(false, false, false, .6));
        Assert.Equal("Bomber", NuclearDiplomacy.Delivery(true, false, false, 0));
        Assert.Equal("Ballistic missile", NuclearDiplomacy.Delivery(false, true, false, .9));
        Assert.Equal("Submarine", NuclearDiplomacy.Delivery(false, false, true, .9));
        Assert.Equal(0, NuclearDiplomacy.Interceptions(1, false, 100, .99));
        Assert.Equal(0, NuclearDiplomacy.Interceptions(1, true, 0, .99));
        Assert.Equal(1, NuclearDiplomacy.Interceptions(1, true, 100, .99));
        Assert.Equal(0, NuclearDiplomacy.Interceptions(3, true, 100, .01));
        Assert.Equal(1, NuclearDiplomacy.Interceptions(3, true, 100, .30));
        Assert.Equal(2, NuclearDiplomacy.Interceptions(3, true, 100, .80));
        Assert.Equal(3, NuclearDiplomacy.Interceptions(3, true, 100, .99));
        Assert.Equal("Intercepted", NuclearDiplomacy.Extent(0, 3, 0));
        Assert.Equal("Local", NuclearDiplomacy.Extent(1, 1, 0));
        Assert.Equal("Regional", NuclearDiplomacy.Extent(1, 2, 0));
        Assert.Equal("National", NuclearDiplomacy.Extent(2, 3, 0));
        Assert.Equal("International", NuclearDiplomacy.Extent(3, 3, 0));
        Assert.Equal("Global", NuclearDiplomacy.Extent(3, 3, 8));
        Assert.Equal(0, new NuclearAction("a", "Bomber", 1, 1, 3, "Intercepted", null).Burden);
        var small = new NuclearAction("a", "Bomber", 1, 0, 1, "Local", "area");
        Assert.True(small.Burden < (small with { Magnitude = 2 }).Burden);
        Assert.True(small.Burden < (small with { Committed = 2 }).Burden);
    }

    [Fact]
    public void NuclearMissileInterceptionRequiresActiveDefencesAndCompleteInterceptionHasNoPhysicalEffects()
    {
        var start = February.Value.Date;
        var governments = February.Value.Countries.ToDictionary(c => c.Id);
        var opening = NuclearWar();
        var defender = opening.Defense.Single(f => f.CountryId == "CZE");
        var initial = opening with { Defense = opening.Defense.Replace(defender, defender with { Readiness = 100 }) };
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        SecurityState Run(int seed, int level)
        {
            events.Clear();
            var rules = Scenario.Security! with { AirDefenses = [new("CZE", "fixture", 1, 100, 1, level)] };
            var model = new NuclearDiplomacy(Scenario with { EventSeed = seed, Security = rules }, rules);
            var diplomacy = new CrisisDiplomacy(Scenario.History, rules);
            var state = initial;
            for (var day = 0; day < 8; day++) state = model.Advance(state, governments, start.AddDays(day), diplomacy, events);
            return state;
        }

        var stopped = Run(13083, 100).NuclearAffairs!;
        var report = Assert.Single(stopped.Reports!.Value);
        Assert.Equal("Ballistic missile", report.Action!.Delivery);
        Assert.Equal(0, report.Action.Reached);
        Assert.Null(report.UsedBy);
        Assert.Null(report.Action.RegionId);
        Assert.Empty(stopped.Emergencies);
        Assert.Equal(0, stopped.ClimateStress);
        Assert.Single(events, e => e.Type == "nuclear_interception");
        Assert.DoesNotContain(events, e => e.Type == "nuclear_use");
        var stock = opening.NuclearAffairs!.Countries["USA"].Doctrine!.Reserve;
        Assert.Equal(stock - 1, stopped.Countries["USA"].Doctrine!.Reserve);
        Assert.Equal(1, stopped.Countries["USA"].Doctrine!.Inventory!.Used);
        Assert.True(stopped.MarketShock > 0);

        var unprotected = Run(13083, 0).NuclearAffairs!;
        var impact = Assert.Single(unprotected.Reports!.Value);
        Assert.Equal(1, impact.Action!.Reached);
        Assert.Single(unprotected.Emergencies);
        Assert.True(unprotected.MarketShock > stopped.MarketShock);

        var complete = Run(21924, 100).NuclearAffairs!;
        Assert.Equal(2, Assert.Single(complete.Reports!.Value).Action!.Stopped);
        Assert.Empty(complete.Emergencies);
        var partial = Run(822, 100).NuclearAffairs!;
        var mixed = Assert.Single(partial.Reports!.Value);
        Assert.Equal(1, mixed.Action!.Stopped);
        Assert.Equal(1, mixed.Action.Reached);
        Assert.Equal(mixed.Action.RegionId, Assert.Single(partial.Emergencies).RegionId);
        Assert.Equal(stock - 2, partial.Countries["USA"].Doctrine!.Reserve);
        Assert.Equal(2, partial.Countries["USA"].Doctrine!.Inventory!.Used);
        Assert.Single(events, e => e.Title == "Partial interception confirmed");
    }

    [Fact]
    public void NuclearBomberDependsOnServiceAvailabilityAndUsesAirDefence()
    {
        var day = February.Value.Date;
        var state = NuclearWar();
        var actor = state.Defense.Single(f => f.CountryId == "USA");
        var model = new NuclearDiplomacy(Scenario, Scenario.Security!);
        Assert.Equal("Bomber", model.Means(actor, day, .9));
        var grounded = actor with { Sustainment = actor.Sustainment! with { AirCoverage = 0 } };
        Assert.NotEqual("Bomber", model.Means(grounded, day, .9));
        var defender = state.Defense.Single(f => f.CountryId == "CZE");
        var active = state with { Defense = state.Defense.Replace(defender, defender with { Readiness = 100 }) };
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var rules = Scenario.Security! with { AirDefenses = [new("CZE", "fixture", 1, 100, 0, 0)] };
        var council = new NuclearDiplomacy(Scenario with { EventSeed = 64, Security = rules }, rules);
        var diplomacy = new CrisisDiplomacy(Scenario.History, rules);
        var governments = February.Value.Countries.ToDictionary(c => c.Id);
        for (var i = 0; i < 4; i++) active = council.Advance(active, governments, day.AddDays(i), diplomacy, events);
        var report = Assert.Single(active.NuclearAffairs!.Reports!.Value);
        Assert.Equal("Bomber", report.Action!.Delivery);
        Assert.Equal(0, report.Action.Reached);
        Assert.Empty(active.NuclearAffairs.Emergencies);
    }

    [Fact]
    public void NuclearOutcomeSeparatesAttemptFromConfirmedImpactInBothHistories()
    {
        var date = February.Value.Date;
        var state = NuclearWar();
        var report = new NuclearCrisisReport("news", "survival", date, date, "USA", "CZE");
        var attempted = new NuclearAction("USA", "Ballistic missile", 2, 2, 2, "Intercepted", null);
        var previous = new StrategicIncident("lab", date, "test", "x", "region", StrategicIncidentKind.NuclearUse);
        state = state with
        {
            NuclearAffairs = state.NuclearAffairs! with
            {
                Reports =
                [
                    report, report with { DiplomaticAlert = true },
                    report with { UsedBy = "USA" },
                    report with { Action = attempted },
                    report with { Action = attempted with { Stopped = 1, Breach = true }, UsedBy = "USA" }
                ]
            },
            StrategicHistory = [new(previous, "impact"), new(previous, "intercept", MissileFlight: new(1, 1, 40))]
        };
        var results = NuclearOutcome.On(state, date).ToArray();
        Assert.Equal(5, results.Length);
        Assert.Equal(3, results.Count(x => x.Confirmed));
        Assert.Equal(2, results.Count(x => !x.Confirmed));
        Assert.True(Assert.Single(results, x => x.Breach).Confirmed);
        Assert.Empty(NuclearOutcome.On(state, date.AddDays(-1)));
        Assert.Empty(NuclearOutcome.On(state, date.AddDays(1)));
    }

    [Fact]
    public void NuclearHealthEffectsEnterExistingCivilianLedgersOnceAndRecoveryIsSlowerDuringCombat()
    {
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var before = NuclearWar("USA", "FRA") with
        {
            BattleUpdates = [],
            StrategicHistory = [],
            CivilianImpacts = [],
            CivilianCasualties = [],
            CivilConflicts = [],
            CivilBulletins = [],
            Displacement = []
        };
        var state = ReviewDays(before, 5727, 0, 4, events);
        var affairs = state.NuclearAffairs!;
        var report = Assert.Single(affairs.Reports!.Value);
        var emergency = Assert.Single(affairs.Emergencies);
        var region = emergency.RegionId;
        Assert.Same(affairs, NuclearAftermath.Register(affairs, region, emergency.CountryId, report.EventId, report.On, 1));
        var impacts = new ConflictImpacts(Scenario, Scenario.Security!.CivilianImpacts!.Value);
        var day = impacts.Accumulate(state, report.On, null, events, before);
        var record = Assert.Single(day.CivilianImpacts!.Value, x => x.RegionId == region);
        Assert.Equal(report.EventId, record.IncidentCauseId);
        Assert.Equal("nuclear", Assert.Single(record.Reports!.Value).Source);
        var casualties = Assert.Single(day.CivilianCasualties!.Value, x => x.RegionId == region);
        Assert.True(casualties.Deaths > 0 && casualties.Injuries > 0);
        Assert.True(Assert.Single(day.Displacement!.Value, d => d.OriginRegionId == region).Away > 0);
        var quiet = impacts.Accumulate(day, report.On.AddDays(1), null, events, day);
        Assert.Equal(casualties.Deaths, quiet.CivilianCasualties!.Value.Single(x => x.RegionId == region).Deaths);
        var month = February.Value.Date;
        var (_, pressure) = impacts.Close(quiet, month, month.AddMonths(1), events);
        Assert.True(pressure![region].ProductionLoss > 0);
        Assert.True(pressure[region].TreatmentLoss > 0);
        Assert.True(pressure[region].ExtraCareDemand > 0);
        Assert.True(pressure[region].CapitalDamageShare > 0);
        var country = February.Value.Countries.Single(c => c.Id == emergency.CountryId);
        var atPeace = NuclearAftermath.Recover(emergency, month.AddMonths(1), country, false);
        var atWar = NuclearAftermath.Recover(emergency, month.AddMonths(1), country, true);
        Assert.True(atWar.Burden < emergency.Burden);
        Assert.True(atPeace.Burden < atWar.Burden);
        Assert.True(atPeace.Aftermath!.Damage < atWar.Aftermath!.Damage);
        Assert.True(atPeace.Aftermath.Contamination < atWar.Aftermath.Contamination);
        Assert.True(atPeace.Aftermath.Recovery > atWar.Aftermath.Recovery);
        Assert.Same(atPeace, NuclearAftermath.Recover(atPeace, month.AddMonths(1), country, false));
    }

    [Fact]
    public void NuclearRepeatedImpactsAccumulateOnlyNewExposureAndCapitalLossInTheSettledPeriod()
    {
        var month = February.Value.Date;
        var first = NuclearAftermath.Register(NuclearWar().NuclearAffairs!, "region", "CZE", "event", month, .5);
        Assert.Same(first, NuclearAftermath.Register(first, "region", "CZE", "event", month, .5));
        var second = NuclearAftermath.Register(first, "region", "CZE", "repeat", month.AddDays(1), .2);
        var emergency = Assert.Single(second.Emergencies);
        Assert.Equal(.6, emergency.Burden, 7);
        Assert.Equal(.2, emergency.Aftermath!.AcuteBurden, 7);
        Assert.Equal(1 - .9 * .96, emergency.Aftermath.CapitalLossThisMonth, 7);
        var third = NuclearAftermath.Register(second, "region", "CZE", "sameDay", month.AddDays(1), .4);
        var multiple = Assert.Single(third.Emergencies).Aftermath!;
        Assert.Equal(1 - .8 * .6, multiple.AcuteBurden, 7);
        Assert.Equal(1 - .9 * .96 * .92, multiple.CapitalLossThisMonth, 7);
        var later = NuclearAftermath.Register(third, "region", "CZE", "later", month.AddMonths(1), .1);
        var fresh = Assert.Single(later.Emergencies).Aftermath!;
        Assert.Equal(.02, fresh.CapitalLossThisMonth, 7);
        Assert.Equal(.1, fresh.AcuteBurden, 7);
        Assert.True(fresh.Contamination > multiple.Contamination);
    }

    [Fact]
    public void NuclearHarvestCombinesExistingLocalAndLaggedGlobalLossWithoutDoubleCounting()
    {
        var day = February.Value.Date;
        var world = NuclearWar().NuclearAffairs!;
        var areas = new Dictionary<string, int> { ["region"] = 0 };
        Assert.Null(NuclearAftermath.Harvest(world, 2, areas, null));
        var local = NuclearAftermath.Register(world, "region", "CZE", "event", day, .5);
        var reduced = NuclearAftermath.Harvest(local, 2, areas, null)!;
        Assert.Single(reduced);
        Assert.Equal(.26, reduced[0].LostShare, 7);
        Assert.Equal("event", reduced[0].CauseId);
        var global = local with
        {
            Reports = [new NuclearCrisisReport("climate", "war", day, day, "USA", "CZE")
            { Action = new("USA", "Bomber", 3, 0, 3, "Global", "region") }],
            ClimateStress = .5
        };
        var (climate, harvest) = NuclearAftermath.Climate(global);
        Assert.InRange(climate, .4, .5);
        Assert.InRange(harvest, .01, .1);
        var combined = NuclearAftermath.Harvest(global with { HarvestLoss = harvest }, 2, areas,
            new() { [0] = new(.25, "previous") })!;
        Assert.Equal(1 - .75 * (1 - harvest) * .74, combined[0].LostShare, 7);
        Assert.Equal("previous", combined[0].CauseId);
        Assert.Equal(harvest, combined[1].LostShare, 7);
        Assert.Equal("climate", combined[1].CauseId);
    }
}
