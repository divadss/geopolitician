using System.Collections.Immutable;
using System.Text.Json;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void AlliedRaidDebitsOnlyTheDefendingGroundBatteriesOnTheNextReport()
    {
        var start = new DateOnly(2000, 4, 14);
        var today = start.AddDays(3);
        var side = SuppliedLine() with { AirDefenceSystems = 4, AirDefence = 1 };
        var line = new FieldFront(start, "Holding", 0, 50, .4, 1, .2, .5, side, side, [], 0, 0, 0);
        var battle = new BattleState("sector", "port", "host", start, 0, 0, 0, 0, [], LocalParties: new("army", "host"))
        { Line = line };
        var war = new DisputeState("war", "war", "A", "B", "", "", 0, 0, start.AddDays(-2), null, null, "", [battle],
            Partners: [new("army", "A", "A", start, "Joint declaration", true),
                new("ally", "A", "A", start, "Joint declaration", true),
                new("host", "B", "B", start, "Joint declaration", true)]);
        var raid = new StrategicIncident("raid", start, war.Id, "ally", battle.RegionId, StrategicIncidentKind.Bombardment);
        var contact = new AirContact(war.Id, "host", StrikeTarget.Port, battle.RegionId, null, start, 1, "ally");
        var shot = new InterceptionEngagement(battle.RegionId, InterceptionSource.AirDefense, 70, 50, .5, 2, 1);
        var result = new AirRaidOutcome(12, 1, 70, [shot, shot with { Source = InterceptionSource.Fighters, ShotDown = 0 },
            shot with { Source = InterceptionSource.MissileDefense, ShotDown = 0 },
            shot with { RegionId = "elsewhere", ShotDown = 0 }, shot with { Shipborne = true, ShotDown = 0 }]);
        var mission = new MissionReport(contact, StrikePlatform.Fighter, "base", 0, false, false, 1, 0);
        var report = new StrategicIncidentRecord(raid, raid.Id, result) { Mission = mission };
        var reply = raid with { Id = "reply", CountryId = "host", On = start.AddDays(1) };
        ImmutableArray<StrategicIncidentRecord> records =
        [
            report with { Incident = raid with { On = start.AddDays(-1) } },
            report,
            report with { Mission = mission with { Contact = contact with { Target = StrikeTarget.Convoy } } },
            report with { Incident = raid with { DisputeId = "other" } },
            new(reply, reply.Id, new(1, 0, 70, [shot with { Attempts = 1, ShotDown = 0 }])),
            report with { Incident = raid with { On = today } }
        ];
        Assert.Equal((1, 2), FieldOperations.DefensiveFire(war, battle, today, records));
        Assert.Equal((0, 2), FieldOperations.DefensiveFire(war,
            battle with { Line = line with { On = today } }, today.AddDays(1), records));
        Assert.Equal((1, 0), FieldOperations.DefensiveFire(war,
            battle with { Line = line with { Right = side with { AirDefenceSystems = 0 } } }, today, records));
    }

    [Fact]
    public void ShipAndShoreFireRemainDistinctAfterReload()
    {
        var (outcome, _) = InterceptionModel.Resolve("escort", [50, 50, 50, 50],
            [new("bay", InterceptionSource.AirDefense, 60, 2, Shipborne: true),
             new("bay", InterceptionSource.AirDefense, 60, 2)]);
        var saved = JsonSerializer.Serialize(outcome);
        var restored = JsonSerializer.Deserialize<AirRaidOutcome>(saved)!;
        var shots = restored.Engagements!.Value;
        Assert.True(shots[0].Shipborne);
        Assert.False(shots[1].Shipborne);
        Assert.Equal(2, shots[0].Attempts);
        Assert.Equal(2, shots[1].Attempts);
    }

    [Fact]
    public void WarReadinessStocksConserveCategoriesAndPilotsMustGraduate()
    {
        var force = February.Value.Security!.Defense.Single(d => d.CountryId == "USA") with { ApprovedMonthlyBudget = 5000 };
        var day = new DateOnly(2000, 3, 1);
        var opening = WarProduction.Start(force, Scenario.Security!, day);
        var old = opening with { Stock = new(1, 0, 0, 0, 9), ReserveKits = 2 };
        var dry = WarProduction.Produce(force with { ApprovedMonthlyBudget = 0 }, Scenario.Security!,
            day, old, new(5, 1, 2, 0, 3), 1, 5, 1000, 1);
        Assert.Equal(0, dry.Stock.Shells);
        Assert.Equal(6, dry.Stock.Fuel);
        Assert.Equal(0, dry.Stock.Aviation);
        Assert.Equal(0, dry.ReserveKits);
        Assert.Equal(.024, dry.Used.SmallArms, 8);
        Assert.Equal(.2, dry.ShellCoverage, 8);
        Assert.True(dry.Officers < old.Officers);
        Assert.True(dry.Pilots < 1);
        var training = WarProduction.Produce(force, Scenario.Security!, day, dry, default, 1, 0, 0, 0);
        var graduation = Assert.Single(training.Courses).Graduates;
        Assert.Equal(dry.Pilots, training.Pilots);
        var saved = JsonSerializer.Deserialize<WarReadiness>(JsonSerializer.Serialize(training))!;
        var ready = WarProduction.Produce(force, Scenario.Security!, graduation, saved, default, 1, 0, 0, 0);
        Assert.True(ready.Pilots > saved.Pilots);
        Assert.True(ready.TankOutput > 0 && ready.GunOutput > 0 && ready.ArmourOutput > 0);
        Assert.Equal(saved.Stock.Shells + ready.Production.Shells, ready.Stock.Shells, 8);
    }

    [Fact]
    public void AirPatrolsSpendStoresForFightersLaunchedAgainstAircraftAndMissiles()
    {
        var day = new DateOnly(2000, 3, 1);
        DefenseState Ready(string id)
        {
            var force = February.Value.Security!.Defense.Single(d => d.CountryId == id) with
            {
                ApprovedMonthlyBudget = 0,
                AircraftLosses = null,
                Composition = null,
                AirDistricts = null
            };
            var book = WarProduction.Start(force, Scenario.Security!, day) with
            {
                Stock = new(0, 0, 100, 100, 100)
            };
            return force with { Sustainment = book };
        }

        StrategicIncidentRecord Raid(string id, DateOnly on, string sender, string target, bool missile, int fighters)
        {
            var outcome = new AirRaidOutcome(6, 1, 50, [
                new("bay", InterceptionSource.Fighters, 50, 50, .1, fighters, 0),
                new("bay", InterceptionSource.AirDefense, 50, 50, .1, 5, 1)
            ]);
            return new(new(id, on, "war", sender, "bay", StrategicIncidentKind.Bombardment), id,
                missile ? null : outcome, missile ? outcome : null)
            {
                Mission = new(new("war", target, StrikeTarget.Fleet, "bay", null, on, 1, sender),
                    missile ? StrikePlatform.AntiShip : StrikePlatform.Bomber, "base", missile ? 0 : 2, false, false, 1, 0)
            };
        }

        var state = new SecurityState([Ready("USA"), Ready("GBR"), Ready("FRA")], [], [])
        {
            StrategicHistory = [
                Raid("prior", day.AddDays(-1), "GBR", "FRA", false, 5),
                Raid("bombers", day, "USA", "GBR", false, 3),
                Raid("missiles", day, "USA", "GBR", true, 4),
                Raid("return", day, "GBR", "USA", true, 1),
                Raid("later", day.AddDays(2), "FRA", "USA", false, 4)
            ]
        };
        var window = StrategicIncidentCalendar.On(state.StrategicHistory, day);
        Assert.Equal(["bombers", "missiles", "return"], window.ToArray().Select(r => r.EventId));
        Assert.True(StrategicIncidentCalendar.HasFlights(state, day));
        Assert.False(StrategicIncidentCalendar.HasFlights(state, day.AddDays(1)));
        Assert.True(StrategicIncidentCalendar.On(null, day).IsEmpty);
        Assert.True(StrategicIncidentCalendar.On(state.StrategicHistory, day.AddDays(-2)).IsEmpty);
        Assert.True(StrategicIncidentCalendar.On(state.StrategicHistory, day.AddDays(3)).IsEmpty);
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var closed = WarProduction.Close(Scenario, state, day, events);
        foreach (var (id, flights) in new[] { ("USA", 9), ("GBR", 7), ("FRA", 0) })
        {
            var book = closed.Defense.Single(d => d.CountryId == id).Sustainment!;
            Assert.Equal(1.4 * flights, book.Used.Aviation, 8);
            Assert.Equal(3.8 * flights, book.Used.Fuel, 8);
            Assert.Equal(.22 * flights, book.Used.Spares, 8);
            Assert.Equal(100, book.Stock.Aviation + book.Used.Aviation, 8);
            Assert.Equal(1, book.Pilots);
        }
        var again = WarProduction.Close(Scenario, closed, day, events);
        Assert.Equal(closed.Defense.ToArray(), again.Defense.ToArray());
    }

    [Fact]
    public void WarReadinessPortAndAirDisruptionStayLocalAndRecover()
    {
        var day = Scenario.Start;
        var hazard = new MaritimePressure(day, .3, .15)
        {
            Ports = [new("harbour", "bay", .3, .15, -.4, .3, 2000, 1000)]
        };
        Assert.Equal(1, MaritimeTrade.PortAvailability(hazard, "other"));
        Assert.InRange(MaritimeTrade.PortAvailability(hazard, "harbour"), .5, .7);
        var defender = February.Value.Security!.Defense.Single(d => d.CountryId == "USA");
        var report = new StrategicIncidentRecord(new("action", day, "war", "enemy", "bay",
            StrategicIncidentKind.Bombardment), "event", new(10, 0, 40))
        {
            Mission = new(new("war", "USA", StrikeTarget.Airfield, "bay", null, day, 1, "own"),
                StrikePlatform.Bomber, "base", 3, false, false, 1, 5)
            { ElectronicEscort = true }
        };
        var hit = defender with { AirDistricts = AirBalance.Review(defender, [report], day) };
        var bay = AirBalance.At(hit, "bay")!;
        Assert.True(bay.Control < 0 && bay.Suppressed > 0 && bay.Interference > 0);
        Assert.Null(AirBalance.At(hit, "other"));
        var next = Assert.Single(AirBalance.Review(hit, [], day.AddDays(1))!.Value);
        Assert.True(next.Control > bay.Control && next.Suppressed < bay.Suppressed);
    }

    [Fact]
    public void WarReadinessDonatedArmsArriveOnceAndTraineesReturn()
    {
        var date = new DateOnly(2000, 2, 4);
        var engine = new WorldEngine(Scenario);
        var state = engine.Declare(engine.Create(), "RUS", "UKR", null).Security!;
        var war = WorldEngine.Pair(Scenario, state, "RUS", "UKR")!;
        var client = state.Defense.Single(f => f.CountryId == "UKR");
        var book = WarProduction.Start(client, Scenario.Security!, date) with { Stock = default, InTraining = 80 };
        var mission = new SupportMission(war.ActiveWarId ?? war.Id, "FRA", "UKR", date.AddDays(-12), date,
            date.AddDays(90), new(100, 10, 0, 0, 0), 200, 0, 80, .75, true, false);
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var opening = state with
        {
            Defense = state.Defense.Replace(client, client with { Sustainment = book }),
            WarRelations = new([mission], [], [])
        };
        WarReadiness Ledger(SecurityState s) => s.Defense.Single(f => f.CountryId == "UKR").Sustainment!;
        var waiting = WartimeDiplomacy.Advance(Scenario, opening, [war], date.AddDays(-1), events);
        Assert.Equal(0, Ledger(waiting).Stock.Shells);
        var arrived = WartimeDiplomacy.Advance(Scenario, waiting, [war], date, events);
        Assert.Equal(75, Ledger(arrived).Stock.Shells);
        Assert.Equal(150, Ledger(arrived).RestrictedKits);
        Assert.Equal(book.ReserveKits, Ledger(arrived).ReserveKits);
        Assert.False(war.Involves("FRA"));
        var replay = WartimeDiplomacy.Advance(Scenario, arrived, [war], date, events);
        Assert.Equal(75, Ledger(replay).Stock.Shells);
        var finished = WartimeDiplomacy.Advance(Scenario, replay, [war], mission.Release, events);
        Assert.Equal(0, Ledger(finished).InTraining);
        Assert.True(Ledger(finished).Training > 0);
        Assert.Empty(finished.WarRelations!.Missions);
    }

    [Fact]
    public void WarReadinessFieldEngineersAndWeatherAffectMobility()
    {
        var region = new PhysicalRegion(new(new Dictionary<string, double> { ["Continental"] = 1 }, "grid", 8), null);
        Assert.True(TheatreEngineering.Weather(region, 3, 52, 1, .9) < TheatreEngineering.Weather(region, 7, 52, 1, .9));
        Assert.Equal(TheatreEngineering.Weather(region, 3, 52, 1, .9), TheatreEngineering.Weather(region, 9, -52, 1, .9));
        var fort = new TheatreWorks(.8, .7, .4, .4, .9, .9, 0, 0);
        var without = TheatreEngineering.Obstruction(fort, true, true);
        Assert.True(TheatreEngineering.Obstruction(fort with { EngineersA = 1 }, true, true) < without);
        Assert.True(TheatreEngineering.Obstruction(fort, true, false) < without);
        Assert.True(TheatreEngineering.Obstruction(fort with { DepthB = 0 }, true, true) < without);
    }

    [Fact]
    public void WarReadinessAirStagingRequiresContinuingConsent()
    {
        var state = February.Value.Security!;
        var on = February.Value.Date;
        var permit = state.Stations!.Agreements.First(p => p.Guest == "USA" && p.Host == "ITA");
        Assert.True(AirCampaignCalendar.MayStage(state, permit, on));
        Assert.False(AirCampaignCalendar.MayStage(state, permit with { Ended = on }, on));
        Assert.False(AirCampaignCalendar.MayStage(state, permit with { Support = 20 }, on));
        Assert.False(AirCampaignCalendar.MayStage(state, permit, permit.Until));
    }

    [Fact]
    public void WarReadinessReplacesActualConsumptionDuringLimitedOperations()
    {
        Assert.Equal(0, WarProduction.ReplacementPressure(10000, 0, 0));
        Assert.Equal(0, WarProduction.ReplacementPressure(0, 0, 1));
        Assert.True(WarProduction.ReplacementPressure(10000, 0, 2) > 0);
        Assert.True(WarProduction.ReplacementPressure(10000, 100, 0) >
            WarProduction.ReplacementPressure(50000, 100, 0));
        Assert.Equal(.12, WarProduction.ReplacementPressure(10000, 9500, 20));
    }

    [Fact]
    public void WarReadinessCampaignUsesDailyWorldAndSurvivesReload()
    {
        var engine = new WorldEngine(Scenario with { EventSeed = 17 });
        var world = engine.Declare(engine.Create(), "RUS", "UKR", null);
        for (var i = 0; i < 36; i++) world = engine.Advance(world, true);
        var russia = world.Security!.Defense.Single(f => f.CountryId == "RUS");
        Assert.NotNull(russia.Command);
        Assert.True(russia.Command.Until.DayNumber - russia.Command.From.DayNumber >= 75);
        Assert.True(russia.Command.Execute >= russia.Command.From);
        Assert.True(russia.Sustainment!.Conversion > 0);
        Assert.True(russia.Sustainment.Alert > 0);
        var loaded = JsonSerializer.Deserialize<DefenseState>(JsonSerializer.Serialize(russia))!;
        var again = engine.Advance(world with
        {
            Security = world.Security with
            { Defense = world.Security.Defense.Replace(russia, loaded) }
        }, true);
        var next = engine.Advance(world, true);
        string Ledger(WorldState snapshot) => JsonSerializer.Serialize(snapshot.Security!.Defense
            .Single(f => f.CountryId == "RUS").Sustainment);
        Assert.Equal(Ledger(next), Ledger(again));
        Assert.Contains(next.Security!.Disputes.SelectMany(d => d.Battles), b => b.Line?.Works != null);
    }
}
