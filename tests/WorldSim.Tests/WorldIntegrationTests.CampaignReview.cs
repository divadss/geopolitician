using System.Collections.Immutable;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Theory]
    [InlineData(2)]
    [InlineData(16)]
    [InlineData(197)]
    public void BilateralSurveyRespectsDirectionFirstEntryAndReplacement(int count)
    {
        var entries = Enumerable.Range(0, count)
            .Select(i => new BilateralRelationship(i.ToString(System.Globalization.CultureInfo.InvariantCulture), i, -i))
            .ToImmutableArray();
        var last = entries[^1];
        var revised = last with { FromPartner = 90, TowardPartner = -70 };
        var surveys = new Dictionary<string, ImmutableArray<BilateralRelationship>>
        {
            ["A"] = [.. entries, revised],
            ["B"] = [revised, .. entries],
            ["empty"] = [],
            ["unknown"] = default
        };
        var rules = Scenario.Security! with { OpeningRelationships = surveys };
        Assert.Same(last, BilateralDiplomacy.Opening(rules, "A", last.PartnerId));
        Assert.Same(revised, BilateralDiplomacy.Opening(rules, "B", last.PartnerId));
        Assert.Null(BilateralDiplomacy.Opening(rules, last.PartnerId, "A"));
        Assert.Null(BilateralDiplomacy.Opening(rules, "A", "other"));
        Assert.Null(BilateralDiplomacy.Opening(rules, "empty", "A"));
        Assert.Null(BilateralDiplomacy.Opening(rules, "unknown", "A"));
        surveys["A"] = surveys["B"];
        Assert.Same(revised, BilateralDiplomacy.Opening(rules, "A", last.PartnerId));
    }

    [Fact]
    public void NationalProposalsShareOneMorningRosterAndRespectWithdrawalsAndCouncilVotes()
    {
        var date = February.Value.Date;
        var forces = February.Value.Security!.Defense.ToDictionary(f => f.CountryId);
        foreach (var (id, size) in new[] { ("USA", 5), ("CAN", 7), ("CHN", 11), ("IND", 13), ("BRA", 17) })
            forces[id] = forces[id] with { ActivePersonnel = size };
        var front = new BattleState("front", "US-AK", "USA", date, 0, 0, 0, 0, [0]);
        var war = new DisputeState("war", "war", "USA", "CHN", "", "", 0, 0, date, null, null, "",
            [front, front with { Score = 50 }], Initiator: "CHN")
        {
            Partners = [new("IND", "CHN", "CHN", date, "Joint declaration", true),
                new("BRA", "USA", "USA", date, "Defensive pact", false, LeftOn: date)],
            Councils = [new("pact", date, "USA", true, [
                new("CAN", "USA", WarCoalition.Military, "Treaty", date, 0),
                new("BRA", "USA", WarCoalition.Military, "Treaty", date, 0)])]
        };
        var morning = new ForcePlanning.ReviewIndex([war], forces);
        Assert.Same(front, morning.Battles(war)![front.Id]);
        Assert.Equal(24d, morning.Opponents(war, "USA"));
        Assert.Equal(24d, morning.Opponents(war, "CAN"));
        Assert.Equal(12d, morning.Opponents(war, "IND"));
        Assert.Equal(0d, morning.Opponents(war, "BRA"));
        forces["CAN"] = forces["CAN"] with { ActivePersonnel = 3 };
        var next = new ForcePlanning.ReviewIndex([war], forces);
        Assert.Equal(8d, next.Opponents(war, "CHN"));
        Assert.Equal(12d, morning.Opponents(war, "CHN"));
    }

    [Fact]
    public void CampaignReviewKeepsLocalVictoriesSeparateByDayAndFrontLine()
    {
        var date = Scenario.Start.AddDays(100);
        var prior = CampaignAfterBattle(date, true, 1);
        var battle = prior.Battles[0] with { LocalParties = new("A", "B") };
        var war = prior with { Battles = [battle, battle with { Id = "other", Score = -100, Line = null }] };
        var state = new SecurityState([], [war]);
        var day = new MovementDay(Scenario, state, new Dictionary<string, CountryState>(), date, null, null);
        var closures = day.Yesterday(state, date);
        Assert.Contains((battle.Id, "A"), closures.WonOnLine);
        Assert.DoesNotContain((battle.Id, prior.SideA), closures.Won);
        Assert.Contains(("other", "B"), closures.Won);
        Assert.DoesNotContain(("other", "B"), closures.WonOnLine);
        Assert.Empty(day.Yesterday(state with { Disputes = [war with { PeaceOn = date }] }, date).Closed);
        Assert.Empty(day.Yesterday(state, date.AddDays(1)).Closed);
        Assert.Equal(2, day.Yesterday(state, date).Closed.Count);
    }

    [Fact]
    public void OccupiedPortsAreUnavailableToPatrolsUntilControlReturns()
    {
        var pier = new CivilTerminal("pier", "Pier", "port", "coast", 0, 0, new(1, 1, 1));
        var second = pier with { Id = "south", RegionId = "south" };
        var third = pier with { Id = "island", RegionId = "island" };
        var ports = new Dictionary<string, CivilTerminal[]> { ["A"] = [pier, second], ["B"] = [third] };
        var controls = new Dictionary<string, string> { ["coast"] = "B" };
        var held = ConflictRecoveryCalendar.ControlledPorts(ports, controls);
        Assert.Equal(second, Assert.Single(held["A"]));
        Assert.Same(ports["B"], held["B"]);
        controls["island"] = "A";
        controls["south"] = "B";
        held = ConflictRecoveryCalendar.ControlledPorts(ports, controls);
        Assert.Empty(held["A"]);
        Assert.Empty(held["B"]);
        controls.Clear();
        Assert.Same(ports, ConflictRecoveryCalendar.ControlledPorts(ports, controls));
        Assert.Equal([pier, second], ports["A"]);
    }

    [Fact]
    public void NavalSupportRequiresTheCurrentHostForPatrolsLandingsAndLongVoyages()
    {
        var date = Scenario.Start;
        var site = new Station("port", "A", "coast", "B", MilitaryBranch.Navy, 100, 40, 0,
            .9, "Active", false, 0, 0, 0, 50, []);
        var agreement = new StationAgreement("A", "B", "coast", date, date.AddDays(1), "Test", null, 50, 0);
        var register = new StationRegister([site, site with { Country = "other" }, site with { Condition = 0 },
            site with { Permanent = 0 }, site with { Branch = MilitaryBranch.Air }], [agreement], []);
        var day = new MovementDay(Scenario, new([], []), new Dictionary<string, CountryState>(), date, null, null);
        Assert.Equal(site, Assert.Single(day.NavalSites(register, "A", date)));
        Assert.Empty(day.NavalSites(register, "A", agreement.Until));
        Assert.Empty(day.NavalSites(register, "other", date));
        var controllers = new Dictionary<string, string> { ["coast"] = "C" };
        Assert.Empty(MovementDay.NavalAccess(register, controllers, date));
        var revised = register with { Sites = [site with { Host = "C" }] };
        Assert.Empty(day.NavalSites(revised, "A", date));
        var renewed = revised with { Agreements = [agreement with { Host = "C" }] };
        Assert.Equal("C", Assert.Single(day.NavalSites(renewed, "A", date)).Host);
        Assert.Equal("C", Assert.Single(MovementDay.NavalAccess(renewed, controllers, date)["A"]).Host);
        var home = revised with { Sites = [site with { Country = "C", Host = "C" }], Agreements = [] };
        Assert.Single(day.NavalSites(home, "C", date));
        Assert.Empty(MovementDay.NavalAccess(home, new Dictionary<string, string> { ["coast"] = "B" }, date));
        var enemy = new DisputeState("war", "", "A", "B", "", "", 0, 0, date, null, null, "", []);
        var hostile = new SecurityState([], [enemy]);
        Assert.Empty(MovementDay.NavalAccess(register, new Dictionary<string, string>(), date, hostile));
        Assert.Empty(MovementDay.NavalAccess(register, new Dictionary<string, string>(), date,
            hostile with { Disputes = [], BufferRegions = ["coast"] }));
    }

    [Theory]
    [InlineData("GBR", "GB-LONDON", "USA", "US-NY")]
    [InlineData("USA", "US-NY", "GBR", "GB-LONDON")]
    public void ConvoyRequiresAReachableBaseAndSpendsTimeOnBothLegs(string country, string origin, string opponent, string coast)
    {
        var date = Scenario.Start;
        const string hub = "IS-1";
        var site = new Station("port", country, hub, "ISL", MilitaryBranch.Navy, 100, 40, 0,
            .9, "Active", false, 0, 0, 0, 50, []);
        var permit = new StationAgreement(country, site.Host, hub, date, date.AddDays(30), "Treaty", null, 50, 0);
        var stations = new StationRegister([site], [permit], []);
        MovementDay Access(DateOnly on) => new(Scenario, new([], [], Stations: stations),
            new Dictionary<string, CountryState>(), on, null, null);
        var calendar = new OverseasCalendar(Scenario);
        var routes = new FormationRoutes(Scenario, Scenario.Security!.FormationNetwork!);
        var direct = routes.SailingDistance(origin, coast);
        var first = routes.SailingDistance(origin, hub);
        var second = routes.SailingDistance(hub, coast);
        Assert.True(Math.Max(first, second) < direct);
        var deck = new OverseasCalendar.Projection((Math.Max(first, second) + direct) / 2, 20, 40000, 1);
        var km = routes.Distance(origin, coast);
        var valid = Access(date).NavalSites(stations, country, date);
        var expired = Access(permit.Until).NavalSites(stations, country, permit.Until);
        Assert.Equal(double.PositiveInfinity, calendar.ApproachKm([origin], coast, deck, expired, km));
        Assert.Equal(double.PositiveInfinity, calendar.ApproachKm([origin], coast, deck, [site with { Condition = .4 }], km));
        Assert.Equal(double.PositiveInfinity, calendar.ApproachKm([origin], coast, deck, [site with { Region = "FLK" }], km));
        Assert.Equal(first + second, calendar.ApproachKm([origin], coast, deck, valid, km));
        var path = calendar.Voyage(origin, coast, deck, valid);
        Assert.Equal(hub, path.Stop);
        Assert.Equal(Math.Max(first, second), path.Longest);
        Assert.Equal(3 + (int)Math.Ceiling(first / 650) + (int)Math.Ceiling(second / 650), path.Days);
        Assert.Null(calendar.Voyage(origin, coast, deck with { RangeKm = direct + 1 }, valid).Stop);
        var call = new NavalStop(hub, path.DepartureDay);
        var later = path.Days - call.DepartureDay;
        SeaPosition Position(int left) => AirCampaignCalendar.AtSea(origin, coast, left, path.Days, call);
        Assert.Equal(origin, Position(path.Days).From);
        Assert.Equal(hub, Position(path.Days).To);
        Assert.Equal(new SeaPosition(origin, hub, 1), Position(later + 1));
        Assert.Equal(hub, Position(later).From);
        Assert.Equal(new SeaPosition(hub, coast, 1), Position(0));
        var lift = new OverseasLift("port", "origin", 10, 100, path.Days) { VoyageDays = path.Days, Refuelling = call };
        var expedition = new OverseasCampaign("sea", opponent, [country], [], []) { Destination = coast, Operation = "Amphibious" };
        Assert.True(calendar.Reception(country, expedition, lift, Access(date)));
        Assert.False(calendar.Reception(country, expedition, lift, Access(permit.Until)));
        Assert.True(calendar.Reception(country, expedition, lift with { Remaining = later }, Access(permit.Until)));
        Assert.False(calendar.Reception(country, expedition, lift with { Remaining = 0 }, Access(permit.Until), resupply: true));
    }

    [Fact]
    public void AWithdrawnLandingReleasesTheCoastButAnAlliedReliefColumnKeepsItOpen()
    {
        var world = February.Value;
        var state = world.Security!;
        var date = world.Date;
        var side = SuppliedLine();
        var battle = new BattleState("beach", "US-AK", "USA", date, 0, 12, 0, 0, [0],
            Suspended: true, Dynamic: true, PauseReason: WarEffort.AwaitingForces)
        { Line = new(date, "Holding", 0, 100, .4, 1, .2, .55, side, side, [new(.4, .4, 0, 0)], 0, 0, 0) };
        var campaign = new OverseasCampaign("invasion", "USA", ["RUS", "CHN"], [], [])
        {
            Theatre = new("US-AK"),
            LandingBattle = battle.Id,
            Commands = [new ExpeditionCommand("CHN", new("GUM"), new("GUM", true, null), "flank", 3)
                { Dispatch = "other" }]
        };
        var war = new DisputeState("war", "war", "RUS", "USA", "", "", 0, 0, date, null, null, "", [battle],
            Initiator: "RUS", Campaign: campaign);
        var forces = state.Defense.ToDictionary(f => f.CountryId);
        var ally = forces["CHN"];
        var lift = new OverseasLift("port", "departure", 0, 100, 2);
        void Dispatch(string key, OverseasLift passage) => forces["CHN"] = ally with
        {
            Composition = ally.Composition! with
            {
                Formations = [new("guard", "CN-GD", MilitaryBranch.Land, 100,
                    Mission: new(key, "US-AK", false, passage))]
            }
        };
        bool Vacated(int days = 28, BattleState? front = null, SecurityState? control = null) =>
            SecuritySimulation.VacatedLanding(war, front ?? battle, "USA", forces, control ?? state, date.AddDays(days));

        Assert.False(Vacated(27));
        Assert.True(Vacated());
        Assert.False(Vacated(front: battle with { CeasefireUntil = date.AddDays(40) }));
        Assert.False(Vacated(front: battle with { Id = "unrelated" }));
        Assert.False(Vacated(control: state with { Occupations = [new("US-AK", "USA", "RUS", war.Id, war.Id, battle.Id, date)] }));
        Dispatch("other", lift);
        Assert.True(Vacated());
        Dispatch(campaign.Id, lift);
        Assert.False(Vacated());
        Dispatch("relief", lift with { LandingBattle = battle.Id });
        Assert.False(Vacated());
        Dispatch("relief", lift with { LandingBattle = battle.Id, Remaining = 0 });
        Assert.False(Vacated());
        Dispatch("relief", lift with { LandingBattle = battle.Id, Returning = true });
        Assert.True(Vacated());
    }

    [Fact]
    public void CampaignReviewCountsTheGuardAtItsLandingAndNeverAtBothEnds()
    {
        var lift = new OverseasLift("airport", "departure", 0, 100, 0) { LandingBattle = "watch" };
        var unit = new ArmyFormation("guard", "US-GA", MilitaryBranch.Land, 100,
            Mission: new("transport", "GUM", true, lift));
        Assert.Equal("GUM", OverseasCalendar.DefendedRegion(unit));
        Assert.Null(OverseasCalendar.DefendedRegion(unit with
        { Mission = unit.Mission! with { Lift = lift with { Remaining = 2 } } }));
        Assert.Null(OverseasCalendar.DefendedRegion(unit with
        { Mission = unit.Mission! with { Lift = lift with { Returning = true } } }));
        Assert.Equal("US-GA", OverseasCalendar.DefendedRegion(unit with { Mission = null }));
    }

    [Fact]
    public void CampaignReviewCorridorIsBoundToOneLiveFrontAndEndsOnWithdrawal()
    {
        var world = February.Value;
        var date = world.Date;
        var guest = new WarPartner("IND", "RUS", "RUS", date, "Joint declaration", true);
        var host = new WarPartner("BRA", "RUS", "RUS", date, "Joint declaration", true);
        var battle = new BattleState("sector", "FR-GF", "FRA", date, 0, 0, 0, 0, [0],
            LocalParties: new("BRA", "FRA"));
        var war = new DisputeState("war", "", "RUS", "FRA", "", "", 0, 0, date, null, null, "",
            [battle], Initiator: "RUS", Partners: [guest, host]);
        MovementDay Day(DisputeState w, int score = 0)
        {
            var state = world.Security! with
            {
                Disputes = [w],
                DefensePacts = [],
                DiplomaticRelations = ImmutableDictionary<string, BilateralScore>.Empty
                    .Add(BilateralDiplomacy.Key("IND", "BRA"), new(score, score))
            };
            return new(Scenario, state, world.Countries.ToDictionary(c => c.Id), date, null, null);
        }
        var today = Day(war);
        Assert.True(today.CanReinforce("IND", "BRA", battle.Id));
        Assert.Null(today.Permission("IND", "BRA", false, null));
        Assert.Null(today.Permission("IND", "BRA", false, null, "other"));
        Assert.Null(today.Permission("IND", "BRA", true, null, battle.Id));
        Assert.False(today.CanReinforce("IND", "BRA", "other"));
        Assert.True(today.CanReinforce("IND", "BRA", battle.Id));
        Assert.False(Day(war, -30).CanReinforce("IND", "BRA", battle.Id));
        Assert.False(Day(war with { Partners = [guest, host with { LeftOn = date }] }).CanReinforce("IND", "BRA", battle.Id));
        Assert.False(Day(war with { Battles = [battle with { CeasefireUntil = date.AddDays(1) }] })
            .CanReinforce("IND", "BRA", battle.Id));
        Assert.False(today.JointCorridor(war, "IND", "FRA"));
        Assert.False(today.JointCorridor(war with { Partners = [guest, host with { On = date.AddDays(1) }] },
            "IND", "BRA"));

        var second = battle with { Id = "second" };
        var paused = battle with { Id = "paused", CeasefireUntil = date.AddDays(1) };
        var shared = battle with { Id = "shared" };
        var other = battle with { Id = "unrelated" };
        var multiple = new MovementDay(Scenario, world.Security! with
        {
            Disputes = [
                war with { Battles = [battle, second, paused, shared] },
                war with { Id = "other", Battles = [other, shared], Partners = [guest] }
            ],
            DefensePacts = [],
            DiplomaticRelations = ImmutableDictionary<string, BilateralScore>.Empty
                .Add(BilateralDiplomacy.Key("IND", "BRA"), new(0, 0))
        }, world.Countries.ToDictionary(c => c.Id), date, null, null);
        Assert.False(multiple.CanReinforce("IND", "BRA", other.Id));
        Assert.True(multiple.CanReinforce("IND", "BRA", shared.Id));
        Assert.True(multiple.CanReinforce("IND", "BRA", battle.Id));
        Assert.True(multiple.CanReinforce("IND", "BRA", second.Id));
        Assert.False(multiple.CanReinforce("IND", "BRA", paused.Id));
        Assert.Null(multiple.Permission("IND", "BRA", false, null, other.Id));
        Assert.Null(multiple.Permission("IND", "BRA", false, null));
    }

    [Fact]
    public void CampaignReviewMaintainsIslandWatchThroughGapsInIntelligence()
    {
        var world = February.Value;
        var state = world.Security!;
        var date = world.Date;
        var h = new ConflictHistory(date.AddDays(-10), date, "Fighting", 8, 0, 1, 0, 20, 20, 30, [], [],
            SeaContactDays: 4, LastSeaContact: date);
        var war = new DisputeState("war", "", "RUS", "USA", "", "", 0, 0, date.AddDays(-10),
            null, null, "", [], Campaign: new("war", "USA", ["RUS"], [], []), Initiator: "RUS", Chronicle: h);
        var force = state.Defense.Single(f => f.CountryId == "USA") with { AirCampaign = null, Governance = null };
        var calendar = new OverseasCalendar(Scenario);
        FormationFront[] Watch(DisputeState w)
        {
            var day = new MovementDay(Scenario, state with { Disputes = [w] }, world.Countries.ToDictionary(c => c.Id),
                date, null, null);
            return calendar.IslandAlerts(force, [w], day).ToArray();
        }
        var guard = Watch(war);
        Assert.Contains(guard, f => f.RegionId == "GUM");
        Assert.InRange(guard.Sum(f => f.Commitment), 0, .008001);
        var remote = new BattleState("regional", "IN-PB", "IND", Scenario.Start, 0, 20, 0, 0, [0],
            CeasefireUntil: date.AddDays(15), LocalParties: new("PAK", "IND"));
        Assert.Contains(Watch(war with { Battles = [remote] }), f => f.RegionId == "GUM");
        Assert.Empty(Watch(war with { Battles = [remote with { RegionId = "US-AK", Administrator = "USA", LocalParties = null }] }));
        var past = remote with
        {
            RegionId = "GUM",
            Administrator = "USA",
            LocalParties = null,
            CeasefireUntil = null,
            ClosedOn = date.AddDays(-1)
        };
        Assert.Contains(Watch(war with { Battles = [past] }), f => f.RegionId == "GUM");
        Assert.Empty(Watch(war with { Chronicle = h with { LastSeaContact = date.AddDays(1) } }));
        Assert.Empty(Watch(war with { Chronicle = h with { LastSeaContact = date.AddDays(-46) } }));
        Assert.Empty(Watch(war with { PeaceOn = date }));
        Assert.Contains(IslandDefence.Hubs(Scenario), h => h.Country != "USA");
        Assert.True(WarStrategyCalendar.DefenceProgress(.1, .1, 100) < 80);
        Assert.True(WarStrategyCalendar.DefenceProgress(.1, .1, 0) > 99);
    }

    [Fact]
    public void CampaignReviewValuesAnOccupiedHubUntilControlIsRestored()
    {
        var world = February.Value;
        var state = world.Security!;
        var forces = state.Defense.ToDictionary(f => f.CountryId);
        var countries = world.Countries.ToDictionary(c => c.Id);
        var strategy = new WarStrategyCalendar(Scenario);
        var start = Scenario.Start;
        var war = new DisputeState("war", "", "RUS", "USA", "", "", 0, 0, start, null, null, "",
            [], Initiator: "RUS");
        DisputeState Review(DisputeState current, DateOnly on, ImmutableArray<RegionalOccupation> zones) =>
            strategy.Review(current, state with { Disputes = [current], Occupations = zones }, countries,
                forces, on, ImmutableArray.CreateBuilder<WorldEvent>());
        var opened = Review(war, start, []);
        var landing = new BattleState("sector", "GUM", "USA", start.AddDays(1), 100, 20, 10, 10, [0],
            ClosedOn: start.AddDays(21));
        var zone = new RegionalOccupation("GUM", "USA", "RUS", war.Id, war.Id, landing.Id, start.AddDays(22));
        var occupied = Review(opened with { Battles = [landing] }, start.AddMonths(1), [zone]);
        var restored = Review(occupied, start.AddMonths(2), []);
        static WarObjective Goal(DisputeState w) =>
            w.Chronicle!.Strategy!.Members.Single(m => m.Country == "USA").Primary;
        Assert.Equal("Defend territory", Goal(occupied).Goal);
        Assert.InRange(Goal(occupied).Progress, 70, 79);
        Assert.Equal("Defend territory", Goal(restored).Goal);
        Assert.True(Goal(restored).Progress > 99);
    }

    [Fact]
    public void CampaignReviewLowSupportRequiresSustainedFailureAndNoSurvivalThreat()
    {
        Assert.True(WarStrategyCalendar.LostMandate(true, false, 2, .1, 20, 4, 20));
        Assert.False(WarStrategyCalendar.LostMandate(true, false, 1, .1, 20, 4, 20));
        Assert.False(WarStrategyCalendar.LostMandate(true, false, 2, .1, 20, 1, 20));
        Assert.False(WarStrategyCalendar.LostMandate(true, true, 4, .9, 20, 4, 50));
        Assert.False(WarStrategyCalendar.LostMandate(false, false, 2, .1, 20, 4, 20));
    }

    [Fact]
    public void CampaignReviewReservesCanReopenOnlyAfterRecovery()
    {
        var date = Scenario.Start.AddYears(1);
        var previous = CampaignAfterBattle(date, false, 40).Battles.Single();
        Assert.True(FieldOperations.Regrouped([previous], date, 10, 1));
        Assert.False(FieldOperations.Regrouped([previous], date, 10, 0));
        Assert.False(FieldOperations.Regrouped([previous], date, 60, 1));
        Assert.False(FieldOperations.Regrouped([previous with { ClosedOn = null }], date, 0, 1));
    }
}
