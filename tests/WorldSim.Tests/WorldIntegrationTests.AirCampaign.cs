using System.Collections.Immutable;
using System.Text.Json;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void InterceptionUsesTheFightersThatCanLaunchAndReachTheRaidTogether()
    {
        var routes = new FormationRoutes(Scenario, Scenario.Security!.FormationNetwork!);
        var target = new AirCampaignCalendar.TargetRange(routes, "US-CA", null);
        static AirCampaignCalendar.FlightPool Wing(string site, int available, double range, bool deck = false) =>
            new(site, new(EquipmentType.Fighters, available, 50), null, false, deck, available)
            { WithoutTanker = range };
        var damaged = Wing("US-CA", 40, 1000);
        var inland = Wing("US-NV", 8, routes.Distance("US-NV", "US-CA"));
        var remote = Wing("US-NY", 60, 10);
        var deck = Wing("US-WA", 20, 10000, deck: true);
        var runways = new Dictionary<string, int> { ["US-CA"] = 1, ["US-NV"] = 9, ["US-NY"] = 60 };
        List<AirCampaignCalendar.FlightPool> fighters = [damaged, inland, remote];
        Assert.Equal(8, AirCampaignCalendar.SelectCover(fighters, runways, target, 12, out var cover));
        Assert.Same(inland, cover);
        Assert.Equal(1, AirCampaignCalendar.SelectCover(fighters, runways, target, 1, out cover));
        Assert.Same(damaged, cover);
        runways["US-CA"] = 14;
        Assert.Equal(12, AirCampaignCalendar.SelectCover(fighters, runways, target, 12, out cover));
        Assert.Same(damaged, cover);
        Assert.Equal(0, AirCampaignCalendar.SelectCover(fighters, runways, target, 0, out cover));
        Assert.Null(cover);
        Assert.Equal(4, AirCampaignCalendar.SelectCover([deck], runways, target, 12, out cover));
        Assert.Same(deck, cover);
    }

    [Fact]
    public void FighterEscortsUseOnlyRemainingTankersAndPreferUnassistedFlights()
    {
        static AirCampaignCalendar.FlightPool Wing(int level, int free) =>
            new("base", new(EquipmentType.Fighters, free, level), null, false, false, free)
            {
                WithoutTanker = AirCapabilities.Range(StrikePlatform.Fighter, level, false),
                WithTanker = AirCapabilities.Range(StrikePlatform.Fighter, level, true)
            };
        var shortRange = Wing(40, 20);
        var longRange = Wing(80, 4);
        var slots = 2;
        var distance = shortRange.WithTanker;
        Assert.True(longRange.WithoutTanker >= distance);
        Assert.Equal(4, AirCampaignCalendar.AssignEscorts([shortRange, longRange], distance, 6, ref slots));
        Assert.Equal(2, slots);
        Assert.Equal(0, longRange.Free);
        Assert.Equal(20, shortRange.Free);

        Assert.Equal(0, AirCampaignCalendar.AssignEscorts([shortRange], Math.BitIncrement(distance), 6, ref slots));
        Assert.Equal(2, slots);
        Assert.Equal(2, AirCampaignCalendar.AssignEscorts([shortRange], distance, 6, ref slots));
        Assert.Equal(0, slots);
        Assert.Equal(18, shortRange.Free);
        Assert.Equal(0, AirCampaignCalendar.AssignEscorts([shortRange], distance, 1, ref slots));
        Assert.Equal(3, AirCampaignCalendar.AssignEscorts([shortRange], shortRange.WithoutTanker, 3, ref slots));
        Assert.Equal(15, shortRange.Free);
        Assert.Equal(0, slots);

        slots = 4;
        var alternative = Wing(80, 2);
        Assert.Equal(2, AirCampaignCalendar.AssignEscorts([shortRange, alternative], distance, 2, ref slots));
        Assert.Equal(4, slots);
        Assert.Equal(0, alternative.Free);
    }

    [Fact]
    public void FurtherRaidsCannotShortenSuppressionOrDispersal()
    {
        var date = new DateOnly(2000, 3, 5);
        var group = new ArmyFormation("column", "front", MilitaryBranch.Land, 3500);
        Assert.Same(group, StrikeOperations.Disrupt(group, date, 0, .1));
        var first = StrikeOperations.Disrupt(group, date, 4, .2);
        var second = StrikeOperations.Disrupt(first, date, 1, .1);
        var reverse = StrikeOperations.Disrupt(StrikeOperations.Disrupt(group, date, 1, .1), date, 4, .2);
        Assert.Equal(reverse, second);
        Assert.Equal(date.AddDays(2), second.SuppressedUntil);
        Assert.Equal(date.AddDays(3), second.DispersedUntil);
        Assert.False(StrikeOperations.OnDuty(second, date.AddDays(3)));
        Assert.True(StrikeOperations.OnDuty(second, date.AddDays(4)));
        var later = StrikeOperations.Disrupt(second, date.AddDays(2), 1, .1);
        Assert.Equal(date.AddDays(3), later.SuppressedUntil);
        Assert.Equal(date.AddDays(5), later.DispersedUntil);
        var last = StrikeOperations.Disrupt(group, DateOnly.MaxValue, 4, .2);
        Assert.Equal(DateOnly.MaxValue, last.SuppressedUntil);
        Assert.Equal(DateOnly.MaxValue, last.DispersedUntil);
    }

    [Fact]
    public void FlightPrioritiesKeepTheOriginalDatedTargetKey()
    {
        const string observer = "Z/1";
        var prefix = RandomEventCalendar.Hash($"{observer}/");
        string?[] formations = [null, "", "přízemní/2 + 3"];
        foreach (var target in Enum.GetValues<StrikeTarget>().Append((StrikeTarget)999))
        {
            foreach (var formation in formations)
            {
                var contact = new AirContact("war", "B", target, "oblast/1", formation, new(2000, 3, 5), .6, observer);
                var expected = RandomEventCalendar.Hash($"{observer}/{contact.Enemy}/{contact.Region}/{target}/{formation}");
                Assert.Equal(expected, AirCampaignCalendar.TargetKey(prefix, contact));
            }
        }
    }

    [Fact]
    public void AirReportsShareOneActiveRegionAndWaitForShipsToReachIt()
    {
        var date = new DateOnly(2000, 3, 5);
        var coast = new BattleState("beach", "port", "A", date, 0, 0, 0, 0, [0]);
        var war = new DisputeState("war", "War", "A", "B", "", "", 0, 0, date, null, null, "",
            [coast, coast with { Id = "relief" }, coast with { Id = "east", RegionId = "forests" },
                coast with { Id = "former", RegionId = "south", ClosedOn = date },
                coast with { Id = "talks", RegionId = "west", CeasefireUntil = date.AddDays(1) }]);
        var areas = new AirCampaignCalendar.BattleAreas(war);
        var target = new AirContact(war.Id, "A", StrikeTarget.Convoy, "port", "ship", date, .9, "B");
        Assert.Equal(2, areas.Regions.Count);
        Assert.NotEqual(0, areas.FrontRegion(target));
        Assert.NotEqual(0, areas.FrontRegion(target with { Region = "forests" }));
        Assert.Equal(0, areas.FrontRegion(target with { Region = "south" }));
        Assert.Equal(0, areas.FrontRegion(target with { Region = "west" }));
        Assert.False(areas.UnderCeasefire(target));
        Assert.True(areas.UnderCeasefire(target with { Region = "west" }));
        Assert.False(areas.UnderCeasefire(target with { Region = "west", Position = new("origin", "west", .99) }));
        Assert.True(areas.UnderCeasefire(target with { Region = "west", Position = new("origin", "west", 1) }));
        Assert.Equal(0, areas.FrontRegion(target with { Position = new("origin", "port", .99) }));
        Assert.Equal(areas.FrontRegion(target), areas.FrontRegion(target with { Position = new("origin", "port", 1) }));
    }

    [Fact]
    public void SharedSiteNamesStayDistinctAcrossEnemiesAndWars()
    {
        var date = new DateOnly(2000, 3, 5);
        var selection = new AirCampaignCalendar.ContactSelection();
        var port = new AirContact("war", "first", StrikeTarget.Port, "site", null, date, .7, "watch");
        var other = port with { Enemy = "second" };
        selection.Offer(port, date);
        selection.Offer(other, date);
        selection.Offer(port, date, war: "elsewhere");
        selection.Offer(port with { Quality = .8 }, date);
        var reports = selection.Snapshot();
        Assert.Equal(3, reports.Length);
        Assert.Equal(port with { Quality = .8 }, reports[0]);
        Assert.Equal(other, reports[1]);
        Assert.Equal(port with { War = "elsewhere" }, reports[2]);
        selection.Remove(reports[2]);
        selection.Remove(reports[0]);
        Assert.Equal(other, Assert.Single(selection.Snapshot()));
    }

    [Fact]
    public void StagingContactsFollowBothCoalitionsAndTheDateOfEntry()
    {
        var date = Scenario.Start;
        var calendar = new AirCampaignCalendar(Scenario, Scenario.Security!);
        var source = February.Value.Security!.Defense.First(f => f.Composition != null);
        var war = new DisputeState("war", "", "a", "b", "", "", 0, 0, date, null, null, "", [],
            Partners: [new("left", "a", "a", date, "Joint declaration", true),
                new("right", "b", "b", date.AddDays(1), "Joint declaration", true)]);
        bool Seen(string owner, string target, int days, DisputeState conflict)
        {
            var group = new ArmyFormation("troops", "base", MilitaryBranch.Land, 50,
                Mission: new("staging/" + target, "base", false));
            var force = source with { CountryId = owner, Composition = source.Composition! with { Formations = [group] } };
            return calendar.Observe(conflict, force, date.AddDays(days))
                .Any(c => c.Formation == group.Id && c.Target == StrikeTarget.Assembly);
        }

        Assert.True(Seen("left", "b", 0, war));
        Assert.False(Seen("left", "a", 0, war));
        Assert.False(Seen("left", "right", 0, war));
        Assert.True(Seen("left", "right", 1, war));
        Assert.True(Seen("right", "left", 1, war));
        Assert.False(Seen("right", "b", 1, war));
        Assert.False(Seen("a", "right", 2, war with { PeaceOn = date.AddDays(2) }));
    }

    [Fact]
    public void AnOffshoreRaidCannotUseOrDisruptTheDestinationAirDistrict()
    {
        var date = Scenario.Start;
        var source = February.Value.Security!.Defense[0] with { AirDistricts = null };
        var defender = source with { CountryId = "defender", AirDistricts = [new("port", date, .5, .2, .4)] };
        var contact = new AirContact("war", defender.CountryId, StrikeTarget.Transport, "port", "ship", date, .9, "wing")
        { Position = new("departure", "port", .99) };
        var raid = new StrategicIncidentRecord(new("action", date, "war", source.CountryId, "port",
            StrategicIncidentKind.Bombardment), "event", new(10, 0, 40))
        {
            Mission = new(contact, StrikePlatform.Fighter, "base", 2, false, false, .9, 4)
            { ElectronicEscort = true }
        };
        Assert.Null(AirBalance.At(defender, contact));
        Assert.Null(AirBalance.Review(source, [raid], date));
        var quiet = Assert.Single(AirBalance.Review(defender, [], date)!.Value);
        Assert.Equal(quiet, Assert.Single(AirBalance.Review(defender, [raid], date)!.Value));

        var docked = contact with { Position = new("departure", "port", 1) };
        var arrival = raid with { Mission = raid.Mission with { Contact = docked } };
        Assert.NotNull(AirBalance.At(defender, docked));
        Assert.True(Assert.Single(AirBalance.Review(source, [arrival], date)!.Value).Control > 0);
        var hit = Assert.Single(AirBalance.Review(defender, [arrival], date)!.Value);
        Assert.True(hit.Control < quiet.Control && hit.Interference > quiet.Interference);
    }

    [Fact]
    public void ReusedAirPictureForgetsThePreviousWingWithoutChangingItsReports()
    {
        var date = new DateOnly(2000, 3, 5);
        var selection = new AirCampaignCalendar.ContactSelection();
        for (var i = 0; i < AirCampaignCalendar.ContactSelection.Limit; i++)
            selection.Offer(new("war", "target", StrikeTarget.Port, $"port-{i}", null, date, .9, "first"), date);
        var first = selection.Snapshot();
        Assert.True(selection.Full);
        selection.Reset();
        Assert.False(selection.Full);
        Assert.Empty(selection.Snapshot());

        var second = first[0] with { Quality = .2, Source = "second" };
        selection.Offer(second, date);
        var retained = selection.Snapshot();
        Assert.Equal(second, Assert.Single(retained));
        selection.Remove(second);
        Assert.Empty(selection.Snapshot());
        selection.Reset();
        selection.Offer(second, date, war: "elsewhere");
        Assert.Equal("elsewhere", Assert.Single(selection.Snapshot()).War);
        Assert.Equal("war", Assert.Single(retained).War);
        Assert.Equal(AirCampaignCalendar.ContactSelection.Limit, first.Length);
        Assert.All(first, c => Assert.Equal("first", c.Source));
    }

    [Fact]
    public void ReplacingTheWeakestReportKeepsTheSameTargetInAnotherWarDistinct()
    {
        var date = new DateOnly(2000, 3, 5);
        var selection = new AirCampaignCalendar.ContactSelection();
        var source = new AirContact("original", "target", StrikeTarget.Port, "port", null, date, .1, "wing");
        selection.Offer(source, date, war: "allied");
        for (var i = 1; i < AirCampaignCalendar.ContactSelection.Limit; i++)
            selection.Offer(source with { Region = $"port-{i}", Quality = .8 }, date);
        var earlier = selection.Snapshot();
        var domestic = source with { Quality = .4 };
        selection.Offer(domestic, date);
        Assert.Equal(domestic, selection.Snapshot()[^1]);
        var shared = source with { Quality = .95 };
        selection.Offer(shared, date, war: "allied");
        selection.Remove(domestic);
        Assert.True(selection.Full);
        var first = selection.Snapshot()[0];
        Assert.Equal(shared with { War = "allied" }, first);
        selection.Remove(first);
        Assert.False(selection.Full);
        Assert.DoesNotContain(selection.Snapshot(), c => c.Region == source.Region);
        Assert.Equal(source with { War = "allied" }, earlier[^1]);
    }

    [Fact]
    public void AFullAirPictureKeepsActionableFrontReportsAtTheirActualConfidence()
    {
        var date = new DateOnly(2000, 3, 5);
        var selection = new AirCampaignCalendar.ContactSelection();
        for (var i = 0; i < AirCampaignCalendar.ContactSelection.Limit; i++)
            selection.Offer(new("war", "target", StrikeTarget.Port, $"port-{i}", null, date, .7, "wing"), date);
        var column = new AirContact("war", "target", StrikeTarget.Column, "front", "march", date, 1, "");
        var report = new AirCampaignCalendar.Observations.Sighting(column, .8, true);
        selection.Prioritize(report, "partner", .68);
        selection.Prioritize(report with { FalseReport = false }, "other", .68);
        var picture = selection.Snapshot();
        Assert.Equal(AirCampaignCalendar.ContactSelection.Limit, picture.Length);
        var contact = Assert.Single(picture, c => c.Target == StrikeTarget.Column);
        Assert.Equal(.8 * .68, contact.Quality);
        Assert.Equal(date, contact.Seen);
        Assert.Equal("partner", contact.Source);
        Assert.True(contact.FalseReport);
        Assert.DoesNotContain(picture, c => c.Region == $"port-{AirCampaignCalendar.ContactSelection.Limit - 1}");
        selection.Remove(contact);
        selection.Prioritize(report with { Quality = .15 }, "weak", 1);
        Assert.DoesNotContain(selection.Snapshot(), c => c.Target == StrikeTarget.Column);
    }

    [Fact]
    public void AirCampaignHonoursEraFundingAndLocalAdoption()
    {
        var force = February.Value.Security!.Defense.First(f => f.CountryId == "USA") with
        { Readiness = 90, ApprovedMonthlyBudget = 5000, Stores = new(0, 0, 0, 0, 1, .9, 0, 0) };
        var first = new DateOnly(2000, 1, 1);
        var usa = AirCapabilities.For(force, first, .9);
        Assert.True(usa.Recon > 0);
        Assert.Equal(0, usa.Armed);
        Assert.Equal(0, usa.Loitering);
        Assert.Equal(0, AirCapabilities.For(force, new(2001, 10, 6), .9).Armed);
        Assert.Equal(0, AirCapabilities.For(force, new(2001, 10, 7), .9).Armed);
        var early = AirCapabilities.For(force with { CountryId = "ISR" }, first, .9);
        Assert.Equal(0, early.Loitering);
        var late = AirCapabilities.For(force with { CountryId = "UGA" }, first, .3);
        Assert.Equal(0, late.Recon + late.Armed + late.Loitering);
        Assert.Equal(0, AirCapabilities.For(force with { ApprovedMonthlyBudget = 0 }, new(2025, 1, 1), .9).Armed);
        var modern = AirCapabilities.For(force with { Refits = new(new(2024, 12, 1), 0, 15, 0) }, new(2025, 1, 1), .9);
        Assert.True(modern.Armed > 0 && modern.Loitering > early.Loitering && modern.Recon > usa.Recon);
        Assert.True(AirCapabilities.Range(StrikePlatform.Bomber, 60, true) > AirCapabilities.Range(StrikePlatform.Bomber, 60, false));
        Assert.Equal(AirCapabilities.Range(StrikePlatform.ArmedDrone, 70, true), AirCapabilities.Range(StrikePlatform.ArmedDrone, 70, false));
    }

    [Fact]
    public void AlliedDetectionMatchesANewCalendarAfterAnObserverLeaves()
    {
        var world = February.Value;
        var today = world.Date;
        var forces = world.Security!.Defense.Where(f => f.Composition != null)
            .OrderByDescending(f => f.ActivePersonnel).Take(24).ToArray();
        var a = forces[0].CountryId;
        var b = forces[1].CountryId;
        var region = Scenario.Countries.Single(c => c.Id == b).Regions.MaxBy(r => r.Population)!.Id;
        var partners = forces.Skip(2).Select((f, i) =>
        {
            var ally = i % 2 == 0 ? a : b;
            return new WarPartner(f.CountryId, ally, ally, today, "Joint declaration", true);
        }).ToImmutableArray();
        var war = new DisputeState("air", "", a, b, "", "", 0, 0, today, null, null, "",
            [new("front", region, b, today, 0, 0, 0, 0, [0])], Partners: partners);
        var state = world.Security! with
        {
            Defense = [.. forces.Select(f => f with { AirCampaign = null })],
            Disputes = [war],
            StrategicHistory = []
        };
        var calendar = new AirCampaignCalendar(Scenario, Scenario.Security!);
        var first = calendar.Advance(state, today.AddDays(1), ImmutableArray.CreateBuilder<WorldEvent>());
        Assert.Contains(first.Defense, f => f.AirCampaign?.Contacts.Any(c => c.War == war.Id) == true);
        var next = first with
        {
            Defense = [.. first.Defense.Reverse()],
            Disputes = [war with { Partners = partners.RemoveAt(0) }]
        };
        var actualEvents = ImmutableArray.CreateBuilder<WorldEvent>();
        var expectedEvents = ImmutableArray.CreateBuilder<WorldEvent>();
        var actual = calendar.Advance(next, today.AddDays(2), actualEvents);
        var expected = new AirCampaignCalendar(Scenario, Scenario.Security!).Advance(next, today.AddDays(2), expectedEvents);
        Assert.Equal(JsonSerializer.Serialize(expected.Defense.Select(f => f.AirCampaign)),
            JsonSerializer.Serialize(actual.Defense.Select(f => f.AirCampaign)));
        Assert.Equal(JsonSerializer.Serialize(expected.StrategicHistory), JsonSerializer.Serialize(actual.StrategicHistory));
        Assert.Equal(JsonSerializer.Serialize(expectedEvents), JsonSerializer.Serialize(actualEvents));
    }

    [Fact]
    public void AirCampaignLaterTechnologyEnablesUncrewedMissionsWithoutChargingPilots()
    {
        // Upgrade both air forces while keeping the opening geography and force sizes.
        var scenario = Scenario with { EventSeed = 17 };
        var engine = new WorldEngine(scenario);
        var world = engine.Declare(engine.Create(), "RUS", "UKR", null);
        var war = WorldEngine.Pair(scenario, world.Security!, "RUS", "UKR")!;
        var sample = world.Security! with
        {
            Disputes = [war],
            Defense = [.. world.Security!.Defense.Select(f => f.CountryId is "RUS" or "UKR" ? f with
            {
                Readiness = 90, ApprovedMonthlyBudget = 5000, Stores = new(0, 0, 0, 0, 1, .9, 0, 0),
                Refits = new(new(2024, 12, 1), 0, 15, 0)
            } : f)]
        };
        var planner = new AirCampaignCalendar(scenario, scenario.Security!);
        var results = new HashSet<StrikePlatform>();
        for (var i = 0; i < 80; i++)
        {
            var date = new DateOnly(2025, 1, 1).AddDays(i);
            var grounded = sample with
            {
                Defense = [.. sample.Defense.Select(f => f with { Strikes = new(date, 0, 0, 0) })]
            };
            var day = planner.Advance(grounded, date, ImmutableArray.CreateBuilder<WorldEvent>());
            foreach (var r in day.StrategicHistory ?? [])
            {
                if (r.Mission?.Platform is not (StrikePlatform.ArmedDrone or StrikePlatform.Loitering)) continue;
                results.Add(r.Mission.Platform);
                Assert.Equal(0, r.Mission.Escort);
                var actor = day.Defense.Single(f => f.CountryId == r.Incident.CountryId);
                Assert.Equal(new StrikeReserve(date, 0, 0, 0), actor.Strikes);
                Assert.Equal(0, actor.AirCampaign!.CrewFatigue);
                Assert.DoesNotContain(actor.AircraftLosses ?? [], loss => loss.IncidentId == r.EventId);
            }
        }
        Assert.Contains(StrikePlatform.ArmedDrone, results);
        Assert.Contains(StrikePlatform.Loitering, results);
    }

    [Fact]
    public void AirCampaignSustainedAllowanceUsesStrikeSortiesOnly()
    {
        // Allied Force, 78 days, approximately one thousand aircraft. This
        // tests a reference ceiling, not the outcome of an individual war.
        var historical = 10484 / 78d;
        Assert.InRange(AirCapabilities.StrikeAllowance(1000, 1, 1), historical * .95, historical * 1.05);
        Assert.True(AirCapabilities.StrikeAllowance(1000, .3, .4) < historical / 2);
        Assert.Equal(0, AirCapabilities.StrikeAllowance(1000, 1, 0));
    }

    [Fact]
    public void AirCampaignMobileReportsExpireFasterAndCannotArriveFromTheFuture()
    {
        var date = Scenario.Start;
        var mobile = new AirContact("war", "target", StrikeTarget.Column, "region", "unit", date, .9, "ally");
        Assert.Equal(0, AirCapabilities.Freshness(mobile, date.AddDays(-1)));
        Assert.Equal(.45, AirCapabilities.Freshness(mobile, date.AddDays(1)), 8);
        Assert.Equal(0, AirCapabilities.Freshness(mobile, date.AddDays(2)));
        Assert.True(AirCapabilities.Freshness(mobile with { Target = StrikeTarget.Airfield }, date.AddDays(2)) > 0);
        Assert.Equal(mobile, JsonSerializer.Deserialize<AirContact>(JsonSerializer.Serialize(mobile)));
    }

    [Fact]
    public void AirCampaignAppliesClaimsToOneMovingOrEmbarkedUnitOnly()
    {
        var one = new ArmyFormation("one", "home", MilitaryBranch.Land, 50,
            new("next", Scenario.Start.AddDays(2), "move", MarchPurpose.Deployment));
        var two = one with
        {
            Id = "two",
            Movement = null,
            Mission = new("war", "shore", false,
            new("port", "berth", 20, 70, 5) { VoyageDays = 10 })
        };
        var groups = ImmutableArray.Create(one, two).ToBuilder();
        var claim = new ConflictRecoveryCalendar.CrewClaim("war", "A", MilitaryBranch.Land, 20, .2,
            Formation: "one", Incident: "raid");
        Assert.Equal(20, ConflictRecoveryCalendar.RemoveCrew(groups, claim));
        Assert.Equal(30, groups[0].Personnel);
        Assert.Equal(50, groups[1].Personnel);
        Assert.Equal(50, ConflictRecoveryCalendar.RemoveCrew(groups, claim with { Formation = "two", Count = 200 }));
        Assert.Equal(0, ConflictRecoveryCalendar.RemoveCrew(groups, claim with { Formation = "two" }));
        Assert.Equal(30, Assert.Single(groups).Personnel);
    }

    [Fact]
    public void AirCampaignLostCargoStaysUnavailableAfterLanding()
    {
        var ship = new OverseasLift("port", "dock", 30, 130, 0) { CargoLossShare = .25, LandingBattle = "front" };
        var unit = new ArmyFormation("deployed", "base", MilitaryBranch.Land, 100,
            Mission: new("war", "shore", false, ship));
        Assert.Equal(.75, FieldOperations.EquipmentShare([unit], 100));
    }

    [Fact]
    public void AirCampaignKeepsPierConvoyDepotAndAirFreightSeparate()
    {
        var date = Scenario.Start;
        var cargo = new FieldCargo(4, 8, 12, 16);
        var depot = CampaignModel.Consume(cargo, default, default, default, default, default, 0) with
        {
            OnRoute = [new(date, cargo) { Shore = "shore" }, new(date.AddDays(1), cargo) { Shore = "shore" },
                new(date.AddDays(1), cargo), new(date.AddDays(1), cargo) { Sea = true }]
        };
        var (pier, waiting) = ConflictRecoveryCalendar.RaidStores(depot, StrikeTarget.Pier, "shore", date, .25);
        Assert.Equal(cargo.Scale(.25), waiting);
        var (convoy, afloat) = ConflictRecoveryCalendar.RaidStores(pier, StrikeTarget.Convoy, "shore", date, .5);
        Assert.Equal(cargo, afloat);
        Assert.Equal(cargo, convoy.OnRoute[2].Cargo);
        Assert.Equal(cargo, convoy.Stock);
        var (final, stored) = ConflictRecoveryCalendar.RaidStores(convoy, StrikeTarget.Depot, "shore", date, .75);
        Assert.Equal(cargo.Scale(.75), stored);
        var available = final.OnRoute.Aggregate(final.Stock, (sum, p) => sum.Plus(p.Cargo));
        Assert.Equal(cargo.Scale(5), available.Plus(stored).Plus(afloat).Plus(waiting));
    }

    [Fact]
    public void AirCampaignDamageRepairsDependOnSupplyAndDoNotCloseOtherSites()
    {
        var force = February.Value.Security!.Defense.First(f => f.CountryId == "CHN");
        var start = Scenario.Start;
        var hit = StrikeOperations.HitLift(StrikeOperations.Disrupt(force, "port", start, true, .5), start, .3);
        var cutoff = hit with { Stores = new(0, 0, 0, 0, 0, 0, 0, 0) };
        Assert.Equal(.5, StrikeOperations.Damage(cutoff, "port", start.AddDays(9)).Port);
        Assert.True(StrikeOperations.Damage(hit, "port", start.AddDays(9)).Port < .5);
        Assert.Equal(0, StrikeOperations.Damage(hit, "other", start).Port);
        Assert.Equal(.7, StrikeOperations.Shipping(hit, start), 8);
        Assert.True(StrikeOperations.Shipping(hit, start.AddDays(9)) > StrikeOperations.Shipping(cutoff, start.AddDays(9)));
    }

    [Theory]
    [InlineData("CHN", "TWN")]
    [InlineData("RUS", "UKR")]
    public void AirCampaignRunsAlongsideLandAndLandingBattles(string attacker, string defender)
    {
        var scenario = Scenario with { EventSeed = 17 };
        var engine = new WorldEngine(scenario);
        var world = engine.Declare(engine.Create(), attacker, defender, null);
        var war = WorldEngine.Pair(scenario, world.Security!, attacker, defender)!.Id;
        for (var i = 0; i < 45; i++) world = engine.Advance(world, true);
        var state = world.Security!;
        var raids = (state.StrategicHistory ?? []).Where(r => r.Mission != null && r.Incident.DisputeId == war).ToArray();
        Assert.NotEmpty(raids);
        Assert.Equal(raids.Length, raids.DistinctBy(r => r.EventId).Count());
        Assert.Contains(raids.GroupBy(r => (r.Incident.On, r.Incident.CountryId)), g => g.Count() > 1);
        Assert.Contains(raids, r => r.Mission!.Hits > 0);
        Assert.All(raids, r =>
        {
            var mission = r.Mission!;
            var outcome = r.AirRaid ?? r.MissileFlight!;
            Assert.InRange(mission.Hits, 0, outcome.Reached);
            Assert.InRange(mission.Killed, 0, mission.Personnel);
            var shotDown = state.Defense.First(f => f.CountryId == r.Incident.CountryId).AircraftLosses ?? [];
            var lost = shotDown.Where(a => a.IncidentId == r.EventId).Sum(a => a.Count);
            var crewed = mission.Platform is not (StrikePlatform.AntiShip or StrikePlatform.Cruise or StrikePlatform.ArmedDrone or StrikePlatform.Loitering);
            Assert.Equal(crewed ? outcome.Intercepted : 0, lost);
            Assert.NotEqual(StrikePlatform.ArmedDrone, mission.Platform);
            if (mission.Contact.FalseReport) Assert.Equal(0, mission.Hits);
            Assert.True(mission.Contact.Seen <= r.Incident.On);
        });
        if (attacker == "CHN")
        {
            Assert.Contains(raids, r => r.Mission!.Contact.Target == StrikeTarget.Landing);
            Assert.Contains(raids, r => AirCampaignCalendar.Maritime(r.Mission!.Contact.Target));
            Assert.Contains(raids, r => r.Mission!.Contact.Target == StrikeTarget.Transport);
        }
        else Assert.Contains(raids, r => r.Mission!.Contact.Target == StrikeTarget.FieldArmy);
        Assert.True(engine.CanRestore(world));
        var restored = JsonSerializer.Deserialize<StrategicIncidentRecord>(JsonSerializer.Serialize(raids[0]));
        Assert.Equal(raids[0].Mission, restored!.Mission);
    }
}
