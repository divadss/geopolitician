using System.Collections.Immutable;
using System.Text.Json;
using WorldSim.Application;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    private static FieldForce SuppliedLine() =>
        new(4000, 2500, .68, .87, .8, .8, .2, .5, 0, 0, .5, .5, 0, 0, 0, 0, 2, 50, .5, 0, 0, 0, 0, 0, 0);

    [Fact]
    public void ExpeditionReportsSeparateTheSeaReserveFromTheFrontAndTrackBothRoadLegs()
    {
        var terminals = new Dictionary<string, CivilTerminal>
        {
            ["dock"] = new("dock", "Dock", "port", "harbour", 0, 0, new(100, 0, 0))
        };
        var campaign = new OverseasCampaign("main", "B", ["A", "C"], [], [])
        {
            Theatre = new("coast"),
            Commands = [new("A", new("beach"), new("beach", false, null), null, 0) { Dispatch = "flank" }]
        };
        var operation = campaign.Operations("A").Single(o => o.Id == "flank");
        var voyage = new OverseasLift("port", "dock", 20, 120, 3);
        ExpeditionStatus Report(OverseasLift leg)
        {
            var mission = new FormationMission("flank", leg.LandingBattle == null ? "base" : "beach", false, leg);
            return ExpeditionStatus.For(new("unit", "base", MilitaryBranch.Land, 100, Mission: mission), operation, terminals);
        }

        Assert.Equal(new ExpeditionStatus("approach", "road", "beach"), Report(voyage with { Loaded = 0, Approach = ["road"] }));
        Assert.Equal(new ExpeditionStatus("loading", "harbour", "beach"), Report(voyage with { Loaded = 100 }));
        Assert.Equal(new ExpeditionStatus("transit", null, "beach"), Report(voyage));
        Assert.Equal(new ExpeditionStatus("inland", "hill", "beach"), Report(voyage with { Remaining = 1, Onward = ["hub", "hill"] }));
        Assert.Equal("landing", Report(voyage with { Remaining = 1, Unloaded = 35 }).Stage);
        var reserve = voyage with { Remaining = 0 };
        Assert.True(reserve.Arrived);
        Assert.Equal(new ExpeditionStatus("staged", null, "beach"), Report(reserve));
        Assert.Equal(new ExpeditionStatus("deployed", "beach", "beach"), Report(reserve with { LandingBattle = "line" }));
        Assert.Equal(new ExpeditionStatus("return", null, "base"), Report(voyage with { Returning = true }));
        Assert.DoesNotContain(campaign.Operations("C"), o => o.Id == "flank");
    }

    [Fact]
    public void OffshoreAttacksStayWithTheParticipantsAndMissesDoNotMarkThePort()
    {
        var day = new DateOnly(2000, 1, 4);
        var contact = new AirContact("war", "fleet", StrikeTarget.Convoy, "port", null, day, 1, "wing")
        { Position = new("origin", "port", .25) };
        var mission = new MissionReport(contact, StrikePlatform.Fighter, "base", 0, false, false, 1, 1);
        var incident = new StrategicIncident("raid", day, "war", "wing", "port", StrategicIncidentKind.Bombardment);
        var raid = new StrategicIncidentRecord(incident, incident.Id, new(3, 1, 50)) { Mission = mission };
        var port = new HashSet<string> { "port" };
        Assert.Null(IncidentTimeline.ImpactKind(raid));
        Assert.True(IncidentTimeline.Concerns(raid, "fleet", new HashSet<string>()));
        Assert.True(IncidentTimeline.Concerns(raid, "wing", new HashSet<string>()));
        Assert.False(IncidentTimeline.Concerns(raid, "port", null));
        Assert.False(IncidentTimeline.Concerns(raid, "host", port));
        var arrived = mission with { Contact = contact with { Position = new("origin", "port", 1) } };
        var missed = raid with { Mission = arrived with { Hits = 0 } };
        Assert.True(IncidentTimeline.Concerns(missed, "host", port));
        Assert.True(IncidentTimeline.Concerns(missed, "port", null));
        Assert.Null(IncidentTimeline.ImpactKind(missed));
        Assert.Equal("air", IncidentTimeline.ImpactKind(raid with { Mission = arrived }));
        var intercepted = new AirRaidOutcome(1, 1, 50, [new("route", InterceptionSource.MissileDefense, 70, 50, .5, 1, 1)]);
        var missile = new StrategicIncidentRecord(incident, "missile", MissileFlight: intercepted);
        Assert.True(IncidentTimeline.Concerns(missile, "route", null));
        Assert.Null(IncidentTimeline.ImpactKind(missile));
    }

    [Fact]
    public void IncidentPagesKeepSameDayRaidsDistinctAcrossAppendsAndArchivedViews()
    {
        var date = new DateOnly(2000, 1, 4);
        StrategicIncidentRecord Raid(int id) => new(new($"raid-{id}", id > 30 ? date.AddDays(1) : date,
            "war", "wing", id % 4 == 0 ? "other" : "port", StrategicIncidentKind.Bombardment), $"event-{id}");
        var records = Enumerable.Range(1, 32).Select(Raid).ToImmutableArray();
        var page = IncidentTimeline.Page(records, date, "port", null, limit: 6);
        Assert.True(page.HasOlder);
        Assert.Equal(6, page.Items.Length);
        Assert.Equal("raid-30", page.Items[0].Incident.Id);
        var earlier = IncidentTimeline.Page(records.Add(Raid(33)), date.AddDays(1), "port", null, page.Items[^1].Incident.Id);
        Assert.False(earlier.HasOlder);
        var all = records.Take(30).Where(r => r.Incident.RegionId == "port").Reverse();
        Assert.Equal(all, page.Items.Concat(earlier.Items));
        Assert.Empty(IncidentTimeline.Page(records, date.AddDays(-1), "port", null).Items);
        Assert.Empty(IncidentTimeline.Page(records, date, "port", null, "absent").Items);
    }

    [Fact]
    public void FrontCensusRequiresOpposingTroopsAndActualContactOnTheViewedDay()
    {
        var date = new DateOnly(2000, 6, 30);
        var force = SuppliedLine();
        var lane = new ContactSector(.4, .45, 0, 0);
        var front = new FieldFront(date, "Holding", 0, 20, .1, 1, 0, .5, force, force,
            [lane, lane with { Hours = 1 }], 0, 0, 0);
        Assert.True(front.FoughtOn(date));
        Assert.False(front.FoughtOn(date.AddDays(1)));
        Assert.False((front with { Sectors = [lane] }).FoughtOn(date));
        Assert.False((front with { Phase = "Consolidation" }).FoughtOn(date));
        Assert.False((front with { Left = force with { Engaged = 0 } }).FoughtOn(date));
        Assert.False((front with { Right = force with { Engaged = 0 } }).FoughtOn(date));
    }

    [Fact]
    public void OnlyNeighbouringFrontsThatFoughtYesterdayExertPressure()
    {
        var date = new DateOnly(2000, 7, 1);
        var yesterday = date.AddDays(-1);
        var force = SuppliedLine();
        var sector = new ContactSector(.3, .4, 0, 0) { Hours = 3 };
        var line = new FieldFront(yesterday, "Holding", 0, 20, .1, 1, 0, .5, force, force, [sector], 0, 0, 0);
        var front = new BattleState("front", "a", "A", yesterday, 50, 1, 0, 0, [50]) { Line = line };
        var reverse = front with { Id = "other", RegionId = "b", Score = -25 };
        string[] adjacent = ["a", "b"];
        Assert.Equal(1.5, FieldOperations.NeighbourPressure([front], adjacent, date));
        Assert.Equal(-.75, FieldOperations.NeighbourPressure([reverse], adjacent, date));
        Assert.Equal(.375, FieldOperations.NeighbourPressure([front, reverse], adjacent, date));
        Assert.Equal(0, FieldOperations.NeighbourPressure([front], adjacent, DateOnly.MinValue));
        foreach (var inactive in new[]
        {
            front with { Line = null },
            front with { Line = line with { On = yesterday.AddDays(-1) } },
            front with { Line = line with { On = date } },
            front with { Line = line with { Sectors = [sector with { Hours = 0 }] } },
            front with { Line = line with { Left = force with { Engaged = 0 } } },
            front with { Line = line with { Phase = "Consolidation" } },
            front with { Suspended = true },
            front with { CeasefireUntil = date },
            front with { ClosedOn = yesterday },
            front with { RegionId = "elsewhere" }
        })
        {
            Assert.Equal(0, FieldOperations.NeighbourPressure([inactive], adjacent, date));
            Assert.Equal(-.75, FieldOperations.NeighbourPressure([inactive, reverse], adjacent, date));
        }
    }

    [Fact]
    public void DiversionOrdersUseKnownOpponentsAndReportsWithinTheSameWar()
    {
        var date = new DateOnly(2000, 7, 1);
        var axis = new FormationFront("axis", "a", "A", .5, false, true, SuppliedLine(), Opponent: "B");
        var second = axis with { BattleId = "second", RegionId = "b", Opponent = "D" };
        var third = axis with { BattleId = "third", RegionId = "c" };
        var battle = new BattleState("second", "b", "D", date.AddDays(-1), 0, 1, 0, 0, [0]);
        var war = new DisputeState("war", "war", "A", "B", "", "", 0, 0, date.AddDays(-3), null, null, "",
            [battle, battle with { Id = "third", RegionId = "c" }]);
        var warning = new AirContact(war.Id, "B", StrikeTarget.Column, "b", "unit", date, .8, "Observation");
        FormationFront[] ranked = [axis, third with { BattleId = "another-war" }, second, third];
        Assert.Equal("third", CampaignCommand.SelectDiversion(war, axis, ranked, [], date));
        Assert.Equal("second", CampaignCommand.SelectDiversion(war, axis, ranked, [warning], date));
        Assert.Null(CampaignCommand.SelectDiversion(war, axis with { Principal = false }, ranked, [warning], date));
        foreach (var unreliable in new[]
        {
            warning with { War = "elsewhere" }, warning with { Enemy = "D" }, warning with { Region = "a" },
            warning with { Target = StrikeTarget.Port }, warning with { Seen = date.AddDays(-5) },
            warning with { Seen = date.AddDays(1) }
        })
            Assert.Equal("third", CampaignCommand.SelectDiversion(war, axis, ranked, [unreliable], date));
        foreach (var inactive in new[]
        {
            battle with { Suspended = true }, battle with { ClosedOn = date }, battle with { CeasefireUntil = date }
        })
            Assert.Null(CampaignCommand.SelectDiversion(war with { Battles = [inactive] }, axis, [second], [warning], date));
    }

    [Fact]
    public void AFeintRequiresBothArmiesInTheFieldEvenWhenOtherAlliesLeadTheDiversion()
    {
        var date = new DateOnly(2000, 7, 1);
        FieldForce Present(string country, int people = 500) => SuppliedLine() with
        {
            Report = Kit([]) with { Units = [new(country, "unit", people, 500 - people, 0, "land", 1, 8)] }
        };
        var a = Present("A");
        var b = Present("B");
        var line = new FieldFront(date.AddDays(-1), "Holding", 0, 20, .1, 1, 0, .5, a, b,
            [new ContactSector(.4, .45, 0, 0) { Hours = 1 }], 0, 0, 0);
        var axis = new BattleState("axis", "a", "B", date.AddDays(-8), 0, 1, 0, 0, [0]) { LocalParties = new("A", "B") };
        var second = axis with { Id = "second", RegionId = "b", LocalParties = new("C", "D"), Line = line };
        var war = new DisputeState("war", "war", "C", "D", "", "", 0, 0, axis.OpenedOn, null, null, "", [axis, second]);
        var plan = new CommandCycle(axis.OpenedOn, date.AddDays(10), date, axis.Id, second.Id, "", 1, 1, 0, 0, true);
        double Effect(BattleState other) =>
            CampaignCommand.Feint(plan, war with { Battles = [axis, other] }, axis, a, b, date);
        Assert.Equal(3, Effect(second));
        Assert.Equal(3, Effect(second with { Line = line with { On = date.AddDays(-3) } }));
        Assert.Equal(0, CampaignCommand.Feint(plan with { Diversion = axis.Id }, war, axis, a, b, date));
        Assert.Equal(0, CampaignCommand.Feint(plan, war, axis, a, Present("D"), date));
        Assert.Equal(0, CampaignCommand.Feint(plan with { From = date }, war, axis, a, b, date));
        Assert.Equal(0, CampaignCommand.Feint(plan with { Execute = date.AddDays(1) }, war, axis, a, b, date));
        foreach (var unavailable in new[]
        {
            second with { ClosedOn = date }, second with { Suspended = true }, second with { CeasefireUntil = date },
            second with { Line = line with { On = date } }, second with { Line = line with { On = date.AddDays(-4) } },
            second with { Line = line with { Left = Present("C") } }, second with { Line = line with { Right = Present("B", 0) } },
            second with { Line = line with { Left = b, Right = a } }, second with { Line = line with { Phase = "Unopposed" } }
        })
            Assert.Equal(0, Effect(unavailable));
    }

    [Fact]
    public void BattleTimelineKeepsIncidentsAndSumsOnlyTheDaysArrivalsByCountry()
    {
        var lot = new FieldLot("A", "first", "MainBattleTanks", 1, 21, 4, 3, 5, 1, 0, 0);
        var incident = new FieldIncident("A", lot.Role, 1, null, 2, 1, 3, 0, 0, 1, 0, "B");
        var report = Kit([]) with
        {
            Incidents = [incident],
            Lots = [lot, lot with { Country = "B", Arrived = 3 }, lot with { Formation = "second", Arrived = 5 }],
            Units = [new("B", "third", 500, 60, 10, "land", 1, 8), new("B", "fourth", 400, 55, 12, "land", 2, 9)]
        };
        var line = new FieldFront(FieldDate, "Holding", 0, 20, .1, 1, 0, .5,
            SuppliedLine() with { Report = report }, SuppliedLine(), [new(.25, .5, 0, 0)], 0, 0, 0);
        var day = new BattleDay("front", FieldDate, "Active", 4, 4, 1, null, "hold") { Line = line };
        var entry = BattleTimelineEntry.From(day);
        var changes = Assert.IsType<FieldChanges>(entry.Line!.Left.Report);
        Assert.Null(entry.Line.Right.Report);
        Assert.Equal(incident, Assert.Single(changes.Incidents));
        Assert.Equal(new FieldArrivals("B", 22), Assert.Single(changes.Units));
        Assert.Equal([new FieldArrivals("A", 5), new FieldArrivals("B", 3)], changes.Lots);
        Assert.Equal(3, report.Lots.Length);
    }

    [Fact]
    public void FieldAssaultFollowsReadinessAndDoesNotWaitForCalendar()
    {
        var force = SuppliedLine() with { PreparationDays = 15 };
        Assert.True(WarEffort.Offensive(force, 46, false));
        Assert.False(WarEffort.Offensive(force with { PreparationDays = 2 }, 23, false));
        Assert.False(WarEffort.Offensive(force with { Isolation = 1 }, 23, false));
        Assert.False(WarEffort.Offensive(force with { Rest = 3 }, 23, false));
        Assert.False(WarEffort.Offensive(force with { OffensiveDays = 15 }, 23, false));
        Assert.True(WarEffort.Offensive(force with { Delivery = .32 }, 37, false));
        Assert.False(WarEffort.Offensive(force with { Delivery = .32, Fuel = .4 }, 37, false));
        var refreshed = WarEffort.FrontExhaustion(60, force with { Rotated = 600 }, .6, 1);
        Assert.True(refreshed < 60);
        Assert.True(WarEffort.FrontExhaustion(60, force, .95, 1) > 60);
    }

    [Fact]
    public void FieldSectorContactsConservePersonnelAndVaryByHours()
    {
        var side = SuppliedLine();
        var counts = FieldOperations.Distribute(side.Engaged, 7, 2, 5, 1.5);
        Assert.Equal(side.Engaged, counts.Sum());
        Assert.True(counts[2] > counts[5] && counts[5] > counts[0]);
        Assert.Equal(2, FieldOperations.Distribute(2, 11, 0, 2, 2).Sum());
        var sectors = counts.Select((n, i) => new ContactSector(i == 2 ? .8 : .4, .1, 0, 0)
        { EngagedA = n, EngagedB = n, Intensity = .55, Hours = 4 }).ToImmutableArray();
        var line = new FieldFront(Scenario.Start, "Holding", 0, 100, .4, 1, .2, .55,
            side, side, sectors, 0, 0, 0);
        Assert.InRange(FieldOperations.ContactLength(line, 100, 100), 101, 175);
        var prolonged = line with { Sectors = [.. sectors.Select(s => s with { Hours = 14 })] };
        Assert.True(FieldOperations.ContactRisk(prolonged, ConflictSide.A) >
            FieldOperations.ContactRisk(line, ConflictSide.A));
        var silent = line with { Sectors = [.. sectors.Select(s => s with { Hours = 0 })] };
        Assert.Equal(0, FieldOperations.ContactRisk(silent, ConflictSide.A));
    }

    [Fact]
    public void FieldExposureBuildsOnlyDuringUninterruptedOpposedContact()
    {
        var force = SuppliedLine() with { Committed = 15000, Engaged = 10000, Guns = 100 };
        var day = Scenario.Start;
        var sector = new ContactSector(.5, .5, 0, 0) { Hours = 10, Intensity = .55, EngagedA = 10000, EngagedB = 10000 };
        var line = new FieldFront(day, "Holding", 0, 100, .4, 1, .2, .55, force, force, [sector], 0, 0, 0)
        { ConsecutiveContactDays = 21 };
        var member = new BattleParticipation("A", ConflictSide.A, 1, 60, 60, DeployedPersonnel: 15000);
        var silent = line with { Sectors = [sector with { Hours = 0 }] };
        Assert.Equal(0, ConflictRecoveryCalendar.Exposure(silent, member));
        Assert.Equal(0, FieldOperations.ContactDays(line, day.AddDays(1), silent.Sectors));
        Assert.Equal(1, FieldOperations.ContactDays(line, day.AddDays(2), line.Sectors));
        var restored = JsonSerializer.Deserialize<FieldFront>(JsonSerializer.Serialize(line));
        Assert.Equal(22, FieldOperations.ContactDays(restored, day.AddDays(1), line.Sectors));
        double Risk(int days, bool limited = false) => ConflictRecoveryCalendar.Exposure(line with
        { ConsecutiveContactDays = days, LimitedTheatre = limited }, member);
        // Density affects only the sustained increment. Subtract indirect
        // fire before comparing the direct exposure of the same forces.
        var first = ConflictRecoveryCalendar.Exposure(line with { ConsecutiveContactDays = 1 }, member, out var firstShelling);
        var prolonged = ConflictRecoveryCalendar.Exposure(line with { ConsecutiveContactDays = 22 }, member, out var shelling);
        var added = .003 * (.82 + .18 * (10000d / 15000) * line.Intensity);
        Assert.Equal(1 + added / .0048, (prolonged - shelling) / (first - firstShelling), 10);
        Assert.InRange(prolonged / first, 1.4, 1.63);
        Assert.True(Risk(22) > Risk(11) && Risk(11) > Risk(1));
        Assert.Equal(Risk(22), Risk(365));
        Assert.Equal(Risk(1, true), Risk(365, true));
    }

    [Fact]
    public void FieldRegroupingPreservesOnlyAnExistingInterruptedMandate()
    {
        var side = SuppliedLine();
        var battle = new BattleState("front", "region", "B", Scenario.Start, 0, 12, 0, 0, [0],
            Suspended: true, PauseReason: WarEffort.AwaitingForces)
        { Line = new(Scenario.Start, "Holding", 0, 100, .4, 1, .2, .55, side, side, [new(.4, .4, 0, 0)], 0, 0, 0) };
        Assert.True(WarEffort.Regrouping(battle));
        Assert.Same(battle.Line, WarEffort.PlanningReport(battle, Scenario.Start.AddDays(7)));
        Assert.Null(WarEffort.PlanningReport(battle, Scenario.Start.AddDays(8)));
        var attacker = DelegateFor("A", "A") with { Primary = new("Territorial control", "region", 90, 0), OpenToPeace = false };
        var h = new ConflictHistory(Scenario.Start, Scenario.Start, "Fighting", 50, 50, 1, 4, 50, 50, 20, [], [])
        { Strategy = new(Scenario.Start, [attacker], []) };
        var war = new DisputeState("war", "war", "A", "B", "", "", 0, 0, Scenario.Start, null, null, "", [battle],
            Chronicle: h, Initiator: "A");
        var exhausted = battle with { ExhaustionA = 70, Suspended = false };
        Assert.True(WarEffort.PauseChance(war, exhausted, .25, false) < WarEffort.LocalPause(.25, 70, false));
        Assert.Equal(WarEffort.LocalPause(.25, 70, true), WarEffort.PauseChance(war, exhausted, .25, true));
        Assert.Equal(WarEffort.LocalPause(.25, 70, false), WarEffort.PauseChance(war, exhausted with { RegionId = "other" }, .25, false));
        Assert.False(WarEffort.Regrouping(battle with { ActiveDays = 0 }));
        Assert.False(WarEffort.Regrouping(battle with { CeasefireUntil = Scenario.Start.AddDays(14) }));
        Assert.False(WarEffort.Regrouping(battle with { PauseReason = "Awaiting both government mandates" }));
        Assert.False(WarEffort.Regrouping(battle with { ClosedOn = Scenario.Start }));
    }

    [Fact]
    public void OverseasDamageDoesNotExposeAllCrewsToSinkingMortality()
    {
        var sunk = ConflictRecoveryCalendar.NavalCasualties(200, 1, 0, .5, .15);
        var hit = ConflictRecoveryCalendar.NavalCasualties(200, 0, 2, .5, .15);
        var both = ConflictRecoveryCalendar.NavalCasualties(200, 1, 2, .5, .15);
        Assert.Equal(.545, sunk.FatalShare, 8);
        Assert.Equal(.12, hit.FatalShare);
        Assert.Equal(sunk.Count + hit.Count, both.Count);
        Assert.Equal(sunk.Count * sunk.FatalShare + hit.Count * hit.FatalShare, both.Count * both.FatalShare, 8);
        Assert.Equal(0, ConflictRecoveryCalendar.NavalCasualties(200, 0, 0, .5, .15).Count);
    }

    [Fact]
    public void FieldMonthsSeparateBattlesAndReclassifyOnlyTheOriginalInjury()
    {
        var side = SuppliedLine();
        var month = new DateOnly(2000, 1, 1);
        BattleDay Report(string id) => new(id, month, "Holding", 0, 0, 1, null, "", RegionId: "A")
        {
            Line = new(month, "Holding", 0, 100, .4, 1, .2, .55, side, side,
                [new(.4, .4, 0, 0) { Hours = 12 }], 0, 0, 0)
        };
        var first = FrontReports.Update(null, month, [Report("a"), Report("b")],
            [new("X", "A", null, 2, 8, Battle: "b", Critical: 2, Missing: 3, Captured: 1)]);
        var next = FrontReports.Update(first, month.AddMonths(1), [Report("b")], []);
        var cohort = new ServiceRecoveryCohort("id", "X", "origin", MilitaryBranch.Land,
            month.AddMonths(1), 2, 0, 0, 0, "critical", Battle: "b", InjuryMonth: month);
        var rows = FrontReports.Reclassify(next, [cohort])!.Value;
        Assert.Equal(3, rows.Length);
        Assert.Equal(0, rows[0].Killed);
        Assert.Equal(4, rows[1].Killed);
        Assert.Equal(6, rows[1].Wounded);
        Assert.Equal(0, rows[1].Critical);
        Assert.Equal(3, rows[1].Missing);
        Assert.Equal(1, rows[1].Captured);
        Assert.Equal(0, rows[2].Killed);
        var saved = JsonSerializer.Deserialize<ConflictHistory>(JsonSerializer.Serialize(
            new ConflictHistory(month, month, "Holding", 2, 3, 0, 0, 0, 0, 0, [], []) { FrontMonths = rows }));
        Assert.Equal(rows.ToArray(), saved!.FrontMonths!.Value.ToArray());
    }
}
