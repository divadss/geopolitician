using System.Collections.Immutable;
using System.Text.Json;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void DisplacementUsesTheCurrentPopulationLedgersAndExcludesAllVisitingRefugees()
    {
        var date = Scenario.Start;
        var regions = Scenario.Countries.SelectMany(c => c.Regions).Where(r => r.Population > 1000).Take(3).ToArray();
        var origin = regions[0];
        var id = origin.Id;
        var impacts = new ConflictImpacts(Scenario,
            [new(id, 0, 0, 0, "Test", new(regions[1].Id, 500, 0, 500))]);
        var state = new SecurityState([], [],
            [new("front", date, "Active", 0, 0, 1, null, "", Intensity: BattleIntensity.High, RegionId: id)],
            VitalBalances: [new(id, 10, 3, 0, 0, 0, 0, date)]);
        var moves = new MigrationState(date, [new(id, 0, origin.Population - 100, 0, 0)], [],
            [new(regions[1].Id, id, 11, 0, 0), new(regions[2].Id, id, 17, 0, 0)]);
        int Away(SecurityState security, MigrationState? migration)
        {
            var events = ImmutableArray.CreateBuilder<WorldEvent>();
            var result = impacts.Accumulate(security, date, migration, events, security);
            return Assert.Single(result.Displacement!.Value).Away;
        }

        // 100 residents plus seven net births, less two groups of visitors
        // and the one resident kept at home by the displacement model.
        Assert.Equal(78, Away(state, moves));
        Assert.Equal(78, Away(state, moves));
        Assert.Equal(106, Away(state, moves with { Refugees = [] }));
        Assert.Equal(71, Away(state with { VitalBalances = null }, moves));
        Assert.Equal(128, Away(state, moves with { Regions = [moves.Regions[0] with { TotalArrivals = 50 }] }));
        Assert.Equal(500, Away(state, null));
        Assert.Equal(78, Away(state, moves));
    }

    [Fact]
    public void DailyExposureCanKeepAnOlderCauseWithoutChargingThatWarAgain()
    {
        var date = Scenario.Start.AddDays(10);
        var region = Scenario.Countries.Single(c => c.Id == "USA").Regions[0].Id;
        var earlier = new DisputeState("earlier", "", "RUS", "USA", "", "", 0, 0,
            Scenario.Start, null, null, "", []);
        var current = earlier with { Id = "current", SideA = "CHN" };
        var raid = new StrategicIncident("today", date, current.Id, current.SideA, region, StrategicIncidentKind.Bombardment);
        var prior = new StrategicIncident("yesterday", date.AddDays(-1), earlier.Id, earlier.SideA, region, StrategicIncidentKind.Bombardment);
        var state = new SecurityState([], [earlier, current], [],
            CivilianImpacts: [new(region, 2, [], IncidentCauseId: prior.Id)],
            StrategicHistory: [new(prior, prior.Id, AirRaid: new(2, 0, 35)), new(raid, raid.Id, AirRaid: new(2, 1, 35))]);
        var impacts = new ConflictImpacts(Scenario, [new(region, .4, .5, 15, "Test")]);
        var result = impacts.Accumulate(state, date, null, ImmutableArray.CreateBuilder<WorldEvent>(), state);
        var account = Assert.Single(result.CivilianImpacts!.Value);
        Assert.Equal(3, account.WeightedDays);
        Assert.Equal(prior.Id, account.IncidentCauseId);
        var exposure = Assert.Single(account.WarExposure!);
        Assert.Equal(current.Id, exposure.Key);
        Assert.Equal(1, exposure.Value);
    }

    [Fact]
    public void OverseasConflictCreatesRegionalAccountsInOrdinaryWorldSteps()
    {
        var engine = new WorldEngine(Scenario);
        var world = February.Value;
        var security = world.Security!;
        var key = BilateralDiplomacy.Key("USA", "AFG");
        world = world with
        {
            Security = security with
            {
                DiplomaticRelations = (security.DiplomaticRelations ?? ImmutableDictionary<string, BilateralScore>.Empty)
                    .SetItem(key, new(-80, -100)),
                OpinionCrises = [new("USA", "AFG", world.Date.AddDays(-5), "audit")],
                Disputes = [.. security.Disputes.Select(d => BilateralDiplomacy.Key(d.SideA, d.SideB) == key
                    ? d with { AttitudeA = -100, AttitudeB = -100 } : d)]
            }
        };
        var regions = Scenario.Countries.Single(c => c.Id == "AFG").Regions.Select(r => r.Id).ToHashSet();
        var end = world.Date.AddMonths(5);
        while (world.Date < end && world.Security!.CivilConflicts?.Any(c => c.CountryId == "AFG") != true)
            world = engine.Advance(world, true);
        var conflict = Assert.Single(world.Security!.CivilConflicts ?? [], c => c.CountryId == "AFG");
        Assert.Equal("Northern Alliance", conflict.Opposition);
        Assert.Equal(world.Date, conflict.AsOf);
        Assert.Equal(1, world.Date.Day);
        Assert.True(regions.SetEquals(conflict.Regions.Select(r => r.RegionId)));
        Assert.Contains(world.Events, e => e.Type == "civil_conflict_phase" && e.CountryId == "AFG");
        Assert.Contains(world.Regions, r => regions.Contains(r.Id) && r.Accounts!.ConflictCapitalLoss > 0);
        Assert.DoesNotContain(world.Security.Occupations ?? [], o => o.Sovereign == "AFG");
        var restored = JsonSerializer.Deserialize<CivilConflict>(JsonSerializer.Serialize(conflict))!;
        Assert.Equal(conflict.Regions.ToArray(), restored.Regions.ToArray());
        var next = engine.Advance(world with { Security = world.Security with { CivilConflicts = [restored] } }, true);
        Assert.Equal(conflict.AsOf, Assert.Single(next.Security!.CivilConflicts!.Value).AsOf);
    }

    [Fact]
    public void SharedOverseasExposureDoesNotDoubleChargeThePopulation()
    {
        var world = February.Value;
        var s = world.Security!;
        var day = world.Date.AddDays(1);
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var policy = new ConflictImpacts(Scenario, Scenario.Security!.CivilianImpacts!.Value);
        var campaign = new OverseasCampaign("one", "AFG", ["USA"], [], ["USA", "AFG"]);
        var d = new DisputeState("remote", "Remote", "USA", "AFG", "", "", 0, 0,
            world.Date, null, null, "", [], Initiator: "USA", Campaign: campaign);
        var prior = s with { Disputes = [d], BattleUpdates = [], CivilianImpacts = [], CivilianCasualties = [], Displacement = [] };
        var once = policy.Accumulate(prior, day, null, events, prior);
        var twice = policy.Accumulate(prior with { Disputes = [d, d with { Id = "second" }] }, day, null, events, prior);
        Assert.NotEmpty(once.Displacement!.Value);
        Assert.Equal(once.Displacement.Value.ToArray(), twice.Displacement!.Value.ToArray());
        Assert.Equal(once.CivilianCasualties!.Value.ToArray(), twice.CivilianCasualties!.Value.ToArray());
        var quiet = policy.Accumulate(prior with { Disputes = [d with { Campaign = campaign with { Engaged = [] } }] },
            day, null, events, prior);
        Assert.Empty(quiet.CivilianImpacts!.Value);
        var sea = policy.Accumulate(prior with { Disputes = [d with { Campaign = campaign with { MaritimeDays = 1 } }] },
            day, null, events, prior);
        Assert.Empty(sea.CivilianCasualties!.Value);
    }

    [Fact]
    public void LocalTransferPreservesForeignAdministrationAndRequiresSustainedLossOfAuthority()
    {
        var date = new DateOnly(2001, 12, 1);
        var people = new Dictionary<string, long> { ["a"] = 90, ["b"] = 10 };
        CivilConditions weak = new(20, 20, 20, 20, 20, 80, 10, 30);
        LocalAuthority a = new("a", 70, 0, 25, 10, 10, 90, 60);
        LocalAuthority b = a with { RegionId = "b", Opposition = 0, Foreign = 100 };
        CivilConflict state = new("home", "episode", "other", date, date, "Party", CivilTransition.Change,
            15, 50, CivilTransition.Active, [a, b], 0, 0);
        CivilConflict Next(CivilConflict c, bool allow = true) => CivilTransition.Settle(c, c.AsOf.AddMonths(1),
            weak, c.Regions, people, true, allow, 0);
        var first = Next(state);
        Assert.Null(first.TransferOn);
        Assert.Null(Next(first, false).TransferOn);
        var second = Next(first);
        Assert.Equal(second.AsOf, second.TransferOn);
        Assert.Equal(CivilTransition.Interim, second.Phase);
        Assert.Equal(70, second.Regions[0].Government);
        Assert.Equal(100, second.Regions[1].Foreign);
        Assert.Same(second, CivilTransition.Settle(second, second.AsOf, weak, [a, b], people, true, true, 0));
        Assert.Equal(second.TransferOn, Next(second).TransferOn);
        Assert.Equal(100, CivilTransition.Viability(100, new(100, 100, 100, 100, 0, 0, 0, 0), 100));
    }

    [Fact]
    public void FormerMovementCanReturnOnlyAfterPeaceAndAnotherSustainedCrisis()
    {
        var date = new DateOnly(2002, 7, 1);
        var people = new Dictionary<string, long> { ["region"] = 100 };
        CivilConditions weak = new(10, 10, 10, 20, 20, 90, 10, 40);
        LocalAuthority area = new("region", 85, 0, 15, 20, 10, 30, 55);
        CivilConflict state = new("host", "episode", "other", date.AddMonths(-12), date, "Former government",
            CivilTransition.Stabilize, 50, 20, CivilTransition.CivilWar, [area], 2, 0, date.AddMonths(-6));
        var review = date.AddMonths(1);
        Assert.Null(CivilTransition.Settle(state, review, weak, [area], people, true, true, 0).RestorationOn);
        var restored = CivilTransition.Settle(state, review, weak, [area], people, false, true, 0);
        Assert.Equal(review, restored.RestorationOn);
        Assert.Equal(CivilTransition.Restoration, restored.Phase);
        Assert.Equal(85, restored.Regions[0].Government);
        Assert.Equal(state.TransferOn, restored.TransferOn);
    }

    [Fact]
    public void CivilObjectiveChangesNegotiationsWithoutGrantingPeace()
    {
        var world = February.Value;
        var d = new DisputeState("remote", "Remote", "USA", "AFG", "", "", 0, 0,
            world.Date, null, null, "", [], Initiator: "USA",
            Campaign: new("one", "AFG", ["USA"], [], []),
            Politics: new("test", 0, 1, CivilTransition.Change, "Preserve civil authority", [], []),
            Chronicle: new(world.Date, world.Date, "Interrupted", 10, 0, 0, 2, 30, 30, 20, [], []));
        var model = new ConflictEvolution(Scenario);
        var a = world.Countries.Single(c => c.Id == "USA");
        var b = world.Countries.Single(c => c.Id == "AFG");
        var prior = model.Negotiate(d, world.Date.AddMonths(1), a, b);
        var later = model.Negotiate(d with
        {
            Politics = d.Politics! with
            { GoalA = CivilTransition.Stabilize, GoalB = "Seek a settlement" }
        }, world.Date.AddMonths(1), a, b);
        Assert.True(later.Chronicle!.ConsentA > prior.Chronicle!.ConsentA);
        Assert.True(later.Chronicle.ConsentB > prior.Chronicle.ConsentB);
        Assert.Null(later.PeaceOn);
    }

    [Fact]
    public void RecoveryPreservesCivilAdministrationThroughTheFollowingPoliticalReview()
    {
        var engine = new WorldEngine(Scenario);
        var world = February.Value;
        var host = world.Countries.Single(c => c.Id == "AFG");
        var areas = Scenario.Countries.Single(c => c.Id == host.Id).Regions
            .Select(r => new LocalAuthority(r.Id, 0, 0, 80, 80, 90, 90, 0)).ToImmutableArray();
        var date = world.Date;
        var conflict = new CivilConflict(host.Id, "ended", "USA", date.AddMonths(-10), date, "Taliban",
            CivilTransition.Stabilize, 80, 80, CivilTransition.Recovery, areas, 0, 5, date.AddMonths(-7));
        world = world with
        {
            Countries = world.Countries.Replace(host, host with
            {
                NationalOffice = new("Civil caretaker", date.AddMonths(-7), CivilTransition.Interim)
            }),
            Security = world.Security! with { CivilConflicts = [conflict] }
        };
        for (var month = 1; month <= 2; month++)
        {
            while (world.Date < date.AddMonths(month)) world = engine.Advance(world, true);
            var result = world.Countries.Single(c => c.Id == host.Id);
            Assert.Equal(date.AddMonths(1), Assert.Single(world.Security!.CivilConflicts!.Value).ResolvedOn);
            Assert.Equal(CivilTransition.Civilian, result.NationalOffice!.Affiliation);
            Assert.Equal(CivilTransition.Civilian, result.Politics!.Power.Regime);
            Assert.Equal("Civil caretaker", result.Politics.Power.Leader.Name);
            Assert.Equal(host.GovernmentTerm, result.GovernmentTerm);
        }
    }

    [Fact]
    public void PeaceAloneDoesNotResolveDomesticConflictAndRecoveryTakesSixQuietMonths()
    {
        var date = new DateOnly(2002, 1, 1);
        var people = new Dictionary<string, long> { ["a"] = 100 };
        CivilConditions good = new(80, 80, 80, 80, 80, 20, 90, 90);
        LocalAuthority area = new("a", 40, 0, 35, 40, 20, 80, 60);
        CivilConflict state = new("home", "episode", "other", date.AddMonths(-12), date, "Party",
            CivilTransition.Stabilize, 50, 50, CivilTransition.Interim, [area], 0, 0, date.AddMonths(-6));
        state = CivilTransition.Settle(state, date.AddMonths(1), good, [area], people, false, true, 0);
        Assert.Equal(CivilTransition.Uprising, state.Phase);
        var recovered = area with { Intensity = 0, Opposition = 10 };
        for (var i = 1; i <= 6; i++)
        {
            Assert.Null(state.ResolvedOn);
            state = CivilTransition.Settle(state, state.AsOf.AddMonths(1), good, [recovered], people, false, true, 0);
        }
        Assert.Equal(state.AsOf, state.ResolvedOn);
        Assert.Equal(CivilTransition.Stable, state.Phase);
    }
}
