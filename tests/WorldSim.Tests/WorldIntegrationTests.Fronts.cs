using System.Collections.Immutable;
using System.Text.Json;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void FieldSectorsRemainBoundedUnderRepeatedChangesOfDirection()
    {
        var lane = new ContactSector(1, 0, .1, 0);
        for (int i = 0; i < 2000; i++)
        {
            var motion = 4 * Math.Sin(.07 * i);
            lane = FieldOperations.Shift(lane, motion, motion, .8, .03, .04);
            Assert.InRange(lane.A, 0, 1);
            Assert.InRange(lane.B, 0, 1 - lane.A + 1e-12);
            Assert.InRange(lane.WorksA, 0, 1);
            Assert.InRange(lane.WorksB, 0, 1);
        }
        var overrun = FieldOperations.Shift(lane, 110, 30, 1, 0, 0);
        Assert.Equal(1, overrun.A);
        Assert.Equal(0, overrun.B);
    }

    [Fact]
    public void FieldSupplyNeedsIndependentDepotsAndCorridors()
    {
        var links = new Dictionary<string, (string, double)[]>
        {
            ["front"] = [("north", 1), ("south", 3)],
            ["north"] = [("pass", 2), ("south", 1)],
            ["south"] = [("pass", 2), ("front", 3)],
            ["pass"] = [("base1", 1), ("base2", 1)]
        };
        (int, double) Routes() => new SupplyNetwork([.. links.Keys, "base1", "base2"], id => links.GetValueOrDefault(id, []))
            .Corridors("front", id => id.StartsWith("base", StringComparison.Ordinal), _ => 1, []);
        Assert.Equal((1, 4d), Routes());
        links["south"] = [("base2", 4)];
        Assert.Equal((2, 4d), Routes());
        links["north"] = [];
        Assert.Equal((1, 7d), Routes());
        links["south"] = [];
        Assert.Equal((0, 0d), Routes());
    }

    [Fact]
    public void SupplyNetworkKeepsInputTiesButRechecksTransitAndDepotChanges()
    {
        var network = new SupplyNetwork(["front", "A", "B", "C"], id => id switch
        {
            "front" => [("B", 2), ("A", 2), ("C", 1)],
            "C" => [("B", 1)],
            _ => []
        });
        var paths = new List<string[]>();
        var blocked = "C";
        var stock = new HashSet<string> { "A", "B", "C" };
        (int, double) Routes()
        {
            paths.Clear();
            return network.Corridors("front", stock.Contains, r => r == blocked ? 0 : 1, paths);
        }
        Assert.Equal((2, 2d), Routes());
        Assert.Equal(["B"], paths[0]);
        Assert.Equal(["A"], paths[1]);
        blocked = "B";
        Assert.Equal((2, 1d), Routes());
        Assert.Equal(["C"], paths[0]);
        stock.Remove("C");
        Assert.Equal((1, 2d), Routes());
        Assert.Equal(["A"], Assert.Single(paths));
    }

    [Fact]
    public void FieldBreakthroughConsumesFuelAndCannotErodeWorksAgainstAnImmovableEdge()
    {
        var edge = new ContactSector(1, 0, .8, 0);
        var held = FieldOperations.Shift(edge, 3, 10, .7, 0, 0);
        Assert.Equal(edge, held);
        var retreat = FieldOperations.Shift(edge, -3, -10, .7, 0, 0);
        Assert.True(retreat.WorksA < held.WorksA);
        Assert.True(retreat.Momentum < 0);
        Assert.True(FieldOperations.FuelDemand(.7, Math.Abs(retreat.Momentum), 30, 1000) >
            FieldOperations.FuelDemand(.7, 0, 30, 1000));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void FieldPocketRequiresTwoLostFlanksAndClearsWhenACorridorOpens(bool left)
    {
        var lost = left ? new ContactSector(0, 1, 0, 0) : new ContactSector(1, 0, 0, 0);
        var held = new ContactSector(.45, .5, .2, .4);
        int Days(ContactSector s) => left ? s.PocketA : s.PocketB;
        ImmutableArray<ContactSector> prior = [held, held, held, held, held];
        ImmutableArray<ContactSector> cut = [lost, held, held, lost, held];
        var salient = FieldOperations.Pockets([lost, held, held, held, held], prior, true, true);
        Assert.All(salient, s => Assert.Equal(0, Days(s)));
        var neverHeld = ImmutableArray.Create(lost, held, held, held, held);
        Assert.All(FieldOperations.Pockets(cut, neverHeld, true, true), s => Assert.Equal(0, Days(s)));
        var first = FieldOperations.Pockets(cut, salient, true, true);
        Assert.Equal<int>([0, 1, 1, 0, 0], first.Select(Days));
        var second = FieldOperations.Pockets(cut, first, true, true);
        Assert.Equal<int>([0, 2, 2, 0, 0], second.Select(Days));
        var opened = FieldOperations.Pockets([held, held, held, lost, held], second, true, true);
        Assert.All(opened, s => Assert.Equal(0, Days(s)));
        Assert.All(FieldOperations.Pockets(cut, cut, true, true), s => Assert.Equal(0, Days(s)));
        Assert.All(FieldOperations.Pockets(cut, first, true, false), s => Assert.Equal(0, Days(s)));
        Assert.Equal(second[1], JsonSerializer.Deserialize<ContactSector>(JsonSerializer.Serialize(second[1])));
    }

    [Fact]
    public void FieldParticipationCountsPresentPeopleOnceRegardlessOfSupply()
    {
        var state = new WorldEngine(Scenario).Create().Security!;
        var source = state.Defense.Single(d => d.CountryId == "RUS");
        var unit = new ArmyFormation("deployed", "front", MilitaryBranch.Land, 500, HomeRegionId: "base",
            Mission: new("battle", "front", false), Fatigue: 75);
        var force = source with
        {
            DeploymentSupply = new([new("front", 500, .25, 1, null)], 0),
            Composition = source.Composition! with
            {
                Formations = [unit, unit with { Id = "wrong", RegionId = "base" },
                    unit with { Id = "air", Branch = MilitaryBranch.Air }]
            }
        };
        var entries = ParticipationCalendar.Allocate([new("battle", "front", "RUS", ConflictSide.A, .1, 50)],
            new Dictionary<string, DefenseState> { ["RUS"] = force }, true);
        Assert.Equal(500, Assert.Single(entries["battle"]).DeployedPersonnel);
    }

    [Fact]
    public void ParallelFrontsShareTheLocalReserveAndKeepTheirOwnDetachments()
    {
        var date = new DateOnly(2000, 1, 1);
        var ready = new ArmyFormation("garrison", "front", MilitaryBranch.Land, 90);
        var posted = ready with { Id = "posted", Personnel = 100, Mission = new("A", "front", false) };
        var landing = new OverseasLift("port", "base", 200, 200, 0) { LandingBattle = "B" };
        var landed = ready with
        {
            Id = "landing",
            RegionId = "base",
            Personnel = 200,
            Mission = new("expedition", "front", false, landing)
        };
        var force = new DefenseState("ally", 1000, null, null, 65, Composition: new([], [], null, "test", default,
            Formations: [ready, posted, landed,
                posted with { Id = "not-here", RegionId = "base" },
                landed with { Id = "other-coast", Mission = landed.Mission! with { RegionId = "elsewhere" } },
                posted with { Id = "en-route", Movement = new("front", date.AddDays(1), "deploy") },
                landed with { Id = "at-sea", Mission = landed.Mission! with { Lift = landing with { Remaining = 1 } } },
                landed with { Id = "return", Mission = landed.Mission! with { Lift = landing with { Returning = true } } }]));
        var entries = ParticipationCalendar.Allocate([
            new("empty", "elsewhere", "ally", ConflictSide.B, .1, 50),
            new("A", "front", "ally", ConflictSide.B, .3, 60),
            new("A", "front", "local", ConflictSide.A, .8, 40, 35, "local"),
            new("B", "front", "ally", ConflictSide.A, .6, 55),
            new("B", "front", "inactive", ConflictSide.B, 1, 55)],
            new Dictionary<string, DefenseState>
            {
                ["ally"] = force,
                ["inactive"] = force with { CountryId = "inactive", ActivePersonnel = 0 }
            }, landOnly: true);
        Assert.False(entries.Contains("empty"));
        Assert.Equal(["ally", "local"], entries["A"].Select(p => p.CountryId).ToArray());
        Assert.Equal(130, entries["A"].First().DeployedPersonnel);
        Assert.Equal(260, Assert.Single(entries["B"]).DeployedPersonnel);
        Assert.Null(entries["A"].Last().DeployedPersonnel);
        Assert.Equal(35, entries["A"].Last().Readiness);
    }

    [Fact]
    public void FieldWorkshopCannotRepairOrReplaceMoreThanItLost()
    {
        var date = new DateOnly(2000, 1, 1);
        var row = new FieldInventory(EquipmentCategory.Tanks, date, 0, 0, 0, 0, 0, 0, 0, 0);
        row = FieldOperations.Settle(row, date, 12, 45, 1, 1, 1);
        Assert.Equal(12, row.Destroyed + row.InRepair + row.Abandoned);
        Assert.True(row.Abandoned > 0);
        Assert.Equal(0, row.Repaired + row.Replaced);
        var broken = row.InRepair;
        for (int i = 1; i < 3000; i++) row = FieldOperations.Settle(row, date.AddDays(i), 12, 0, 0, 1, 1);
        Assert.Equal(0, row.InRepair);
        Assert.Equal(broken, row.Repaired);
        Assert.Equal(row.Destroyed + row.Abandoned, row.Replaced);
    }

    [Fact]
    public void FieldStocksRunDownAndRecoverWithinCapacity()
    {
        var stock = .8;
        for (int i = 0; i < 12; i++) stock = FieldOperations.Stock(stock, 0, .8, 9);
        Assert.Equal(0, stock);
        for (int i = 0; i < 12; i++) stock = FieldOperations.Stock(stock, 1, .2, 9);
        Assert.Equal(1, stock);
    }

    [Fact]
    public void FieldOpeningConservesPeopleAndHistoryWithRealGroundContact()
    {
        var engine = new WorldEngine(Scenario);
        var opening = engine.Create();
        var war = WorldEngine.Pair(Scenario, opening.Security!, "ETH", "ERI")!;
        var start = Assert.Single(war.Battles);
        Assert.Null(start.Line);
        Assert.DoesNotContain("\"Line\"", JsonSerializer.Serialize(start));
        foreach (var country in new[] { "ETH", "ERI" })
        {
            var force = opening.Security!.Defense.Single(d => d.CountryId == country);
            var formations = ArmyFormations.For(force.Composition!);
            Assert.Equal(force.ActivePersonnel, formations.Sum(x => x.Personnel));
        }
        var next = engine.Advance(opening, false);
        var day = Assert.Single(next.Security!.BattleUpdates, x => x.BattleId == start.Id);
        var first = Assert.IsType<FieldFront>(day.Line);
        var report = WorldEngine.Pair(Scenario, next.Security!, "ETH", "ERI")!.Chronicle!;
        var month = Assert.Single(report.FrontMonths!.Value, x => x.Battle == start.Id);
        Assert.Equal(first.Sectors.Where(s => s.Hours > 0).Sum(s => s.EngagedA + s.EngagedB), month.PersonDays);
        Assert.Equal(report.ServiceDeaths, month.Killed);
        var supplied = first.Left with
        {
            Rest = 0,
            Fatigue = .1,
            Delivery = .8,
            Isolation = 0,
            Fuel = .7,
            Ammunition = .7,
            Recon = 0,
            Posture = "Probe"
        };
        Assert.Equal("Probe", FieldOperations.Posture(supplied, false, false, true, 6));
        Assert.Equal("Push forward", FieldOperations.Posture(supplied, false, false, true, 7));
        Assert.Equal("Break out", FieldOperations.Posture(supplied, true, true, true, 6));
        Assert.Equal("Entrench", FieldOperations.Posture(supplied, true, false, true, 7));
        Assert.Equal("Conserve", FieldOperations.Posture(supplied with { Ammunition = .02 }, false, true, true, 2));
        Assert.Null(FieldOperations.Posture(supplied, false, false, false, 1));
        Assert.InRange(first.Left.Engaged, 1, first.Left.Committed);
        Assert.InRange(first.Right.Engaged, 1, first.Right.Committed);
        Assert.Equal(1, first.ControlA + first.ControlB + first.Disputed, 10);
        Assert.InRange(first.PopulationA + first.PopulationB, 0, 1.00000001);
        var saved = JsonSerializer.Deserialize<BattleDay>(JsonSerializer.Serialize(day));
        Assert.Equal(first.Sample(), saved!.Line!.Sample());
        var member = day.Participation!.Value.First(p => p.Side == ConflictSide.A);
        var risk = ConflictRecoveryCalendar.Exposure(first, member);
        Assert.True(risk > 0);
        Assert.True(risk > ConflictRecoveryCalendar.Exposure(first with { Intensity = first.Intensity / 2 }, member));
        Assert.Equal(0, ConflictRecoveryCalendar.Exposure(first with { Right = first.Right with { Engaged = 0 } }, member));
        var after = engine.Advance(next, false);
        var latest = Assert.Single(WorldEngine.Pair(Scenario, after.Security!, "ETH", "ERI")!.Battles);
        Assert.Equal(first.Sample(), latest.Track!.Value[0]);
        Assert.Equal(2, latest.Track.Value.Length);
        Assert.Equal(next.Date, first.On);
        Assert.Equal(start.Administrator, latest.Administrator);
    }

    [Fact]
    public void FieldReinforcementsRespectQuotaAndIsolationOnAnyDay()
    {
        var engine = new WorldEngine(Scenario);
        var opening = engine.Declare(engine.Create(), "RUS", "UKR", null);
        var state = opening.Security!;
        var target = WorldEngine.Pair(Scenario, state, "RUS", "UKR")!.Battles.Single();
        var network = Scenario.Security!.FormationNetwork!;
        var owners = ArmyFormations.RegionOwners(Scenario);
        var source = network.Links.Where(l => !l.FleetOnly && !l.SeaCrossing &&
            (l.From == target.RegionId || l.To == target.RegionId))
            .Select(l => l.From == target.RegionId ? l.To : l.From).First(r => owners[r] == "RUS");
        var force = state.Defense.Single(d => d.CountryId == "RUS");
        var group = new ArmyFormation("home", source, MilitaryBranch.Land, 900);
        var present = new ArmyFormation("present", target.RegionId, MilitaryBranch.Land, 100,
            HomeRegionId: source, Mission: new(target.Id, target.RegionId, false));
        force = force with
        {
            ActivePersonnel = 1000,
            ApprovedMonthlyBudget = 10,
            Composition = ArmyFormations.Apply(force.Composition!, [group, present], opening.Date)
        };
        var condition = new FieldForce(100, 100, .8, .8, .8, .8, 0, .5, 0, 0, .5, .5, 0, 0, 0, 0, 1, 50, .5, 0, 0, 0, 0, 0, 0);
        var deployment = new FormationDeployments(Scenario, network);
        ImmutableArray<ArmyFormation> Review(int day, int isolation)
        {
            var date = Scenario.Start.AddDays(day);
            var traffic = new MovementDay(Scenario, state, new Dictionary<string, CountryState>(), date, null, null);
            var front = new FormationFront(target.Id, target.RegionId, "RUS", .3, false, true,
                condition with { Isolation = isolation }, true);
            return ArmyFormations.For(deployment.Advance(force, state, [front], true, date,
                ImmutableArray.CreateBuilder<WorldEvent>(), traffic, null).Composition!);
        }
        Assert.Equal(200, Assert.Single(Review(6, 0), g => g.Movement != null).Personnel);
        Assert.Equal(2, Review(7, 5).Length);
        var after = Review(7, 0);
        Assert.Equal(1000, after.Sum(g => g.Personnel));
        Assert.Equal(200, Assert.Single(after, g => g.Movement != null).Personnel);
        Assert.Equal(300, after.Where(g => g.Mission?.BattleId == target.Id).Sum(g => g.Personnel));
    }

    [Theory]
    [InlineData("IND", "IN-PB", "PK-PB", "Assemble")]
    [InlineData("PAK", "PK-PB", "IN-PB", "Combat")]
    public void FirstScoutPartyDoesNotFillAnEntireRegionalAssignment(
        string country, string origin, string region, string phase)
    {
        var world = February.Value;
        var state = world.Security!;
        var date = world.Date;
        var network = new FormationNetwork([new(origin, region)]);
        var deployments = new FormationDeployments(Scenario, network);
        var initial = state.Defense.Single(d => d.CountryId == country);
        var front = new FormationFront("front", region, country, .535, false, true, Reinforce: true);
        var order = new CampaignOrder(date, date, phase, 533, 0, 0, 0, 0, null);
        var theatre = new TheatreBudget("war", "Major", 535, 535, 0, [new(front.BattleId, 535)], 0, null);
        int Dispatch(FormationFront request, CampaignOrder command, int committed = 2, int capacity = 1000,
            DateOnly? suppressed = null, DateOnly? dispersed = null)
        {
            var guard = new ArmyFormation("guard", origin, MilitaryBranch.Land, 1000 - committed)
            {
                SuppressedUntil = suppressed,
                DispersedUntil = dispersed
            };
            var scouts = new ArmyFormation("scouts", region, MilitaryBranch.Land, committed, HomeRegionId: origin,
                Mission: new(front.BattleId, region, false));
            var force = initial with
            {
                ActivePersonnel = 1000,
                ApprovedMonthlyBudget = 10,
                Composition = ArmyFormations.Apply(initial.Composition!, [guard, scouts], date),
                Deployment = new(0, 0, 0, 535, [theatre with { Order = command }], MovementCapacity: capacity),
                Operations = null
            };
            var traffic = new MovementDay(Scenario, state, world.Countries.ToDictionary(c => c.Id), date, null, null);
            var after = deployments.Advance(force, state, [request], true, date,
                ImmutableArray.CreateBuilder<WorldEvent>(), traffic, null);
            var units = ArmyFormations.For(after.Composition!);
            Assert.Equal(1000, units.Sum(g => g.Personnel));
            Assert.Equal(committed, units.Single(g => g.Id == "scouts").Personnel);
            Assert.InRange(DeploymentLogistics.Dispatched(units, date), 0, capacity);
            return units.Where(g => g.Mission?.BattleId == front.BattleId && g.Movement != null).Sum(g => g.Personnel);
        }
        Assert.Equal(533, Dispatch(front, order));
        Assert.Equal(0, Dispatch(front, order, suppressed: date));
        Assert.Equal(0, Dispatch(front, order, dispersed: date));
        Assert.Equal(533, Dispatch(front, order, dispersed: date.AddDays(-1)));
        Assert.Equal(0, Dispatch(front, order, capacity: 0));
        Assert.Equal(100, Dispatch(front, order, capacity: 115));
        Assert.Equal(0, Dispatch(front, order, 534));
        Assert.Equal(0, Dispatch(front, order with { Phase = "Reorganize" }));
        Assert.Equal(0, Dispatch(front, order with { Shortfall = 0 }));
        Assert.Equal(0, Dispatch(front with { Principal = false }, order));
        Assert.Equal(0, Dispatch(front with { Reinforce = false }, order));
        Assert.Equal(0, Dispatch(front with { Limited = true }, order));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ScoutsWaitForTheMainBodyBeforeOpeningARegionalBattle(bool local)
    {
        var date = Scenario.Start;
        var battle = new BattleState("sector", "PK-PB", "PAK", date, 0, 0, 0, 0, [0],
            LocalParties: local ? new("IND", "PAK") : null);
        var war = new DisputeState("war", "", "IND", "PAK", "", "", 0, 0, date, null, null, "",
            [battle], Initiator: "IND");
        var scout = SuppliedLine() with
        {
            Committed = 2,
            Engaged = 1,
            Report = Kit([]) with
            {
                Units = [new("IND", "first", 0, 3, 0, "land", 2, 0), new("IND", "second", 0, 5, 0, "land", 7, 0)]
            }
        };
        var guard = SuppliedLine();
        var line = new FieldFront(date, "Holding", 0, 100, .1, 1, .2, .8, scout, guard, [new(0, 1, 0, 0)], 0, 0, 0);
        Assert.False(FieldOperations.HasAction(war, battle, line));
        Assert.False(FieldOperations.HasAction(war, battle with { Line = line, ActiveDays = 1 }, line));
        Assert.False(FieldOperations.HasAction(war, battle with { Administrator = "IND", RegionId = "IN-PB" },
            line with { Left = guard, Right = scout }));
        Assert.True(FieldOperations.HasAction(war, battle, line with { Left = scout with { Committed = 10, Engaged = 7 } }));
        Assert.True(FieldOperations.HasAction(war, battle, line with { Left = guard, Right = scout }));
        Assert.True(FieldOperations.HasAction(war, battle, line with { LimitedTheatre = true }));
        Assert.True(FieldOperations.HasAction(war, battle, line with { Left = scout with { Report = Kit([]) } }));
        var foothold = line with { Sectors = [new(.1, .88, 0, 0)] };
        Assert.True(FieldOperations.HasAction(war, battle with { Line = foothold, ActiveDays = 1 }, line));
    }

    [Fact]
    public void VictoriousColumnsShareOneOccupationAndExcessTroopsMarchHome()
    {
        var world = February.Value;
        var initial = world.Security!.Defense.Single(d => d.CountryId == "IND");
        var deployments = new FormationDeployments(Scenario, new FormationNetwork([new("IN-PB", "PK-PB")]));
        var zone = new RegionalOccupation("PK-PB", "PAK", "IND", "war", "war", "front", world.Date.AddDays(-1));
        var required = OccupationSecurity.Required(ScenarioIndex.For(Scenario).Regions[zone.RegionId], zone.Resistance);
        ArmyFormation Unit(string id, int count) =>
            new(id, zone.RegionId, MilitaryBranch.Land, count, HomeRegionId: "IN-PB",
                Mission: new(zone.BattleId, zone.RegionId, false))
            { Establishment = count + 20 };
        DefenseState Advance(DateOnly date, params ArmyFormation[] groups)
        {
            var force = initial with
            {
                ActivePersonnel = groups.Sum(g => g.Personnel),
                ApprovedMonthlyBudget = 10,
                Composition = ArmyFormations.Apply(initial.Composition!, groups, date),
                Deployment = new(0, 0, 0, 0, [], MovementCapacity: 0),
                Operations = null
            };
            var state = world.Security with { Occupations = [zone], Defense = [force], Disputes = [] };
            var traffic = new MovementDay(Scenario, state, world.Countries.ToDictionary(c => c.Id), date, null, null);
            return deployments.Advance(force, state, [], true, date, ImmutableArray.CreateBuilder<WorldEvent>(), traffic, null);
        }

        var after = Advance(world.Date, Unit("first", required - 100), Unit("second", 270), Unit("last", 500));
        var units = ArmyFormations.For(after.Composition!);
        Assert.Equal(required, OccupationSecurity.Present(after, zone.RegionId));
        Assert.Equal(required + 670, units.Sum(g => g.Personnel));
        Assert.Equal(required + 730, units.Sum(g => g.Establishment));
        Assert.Equal(required - 100, units.Single(g => g.Id == "first").Personnel);
        Assert.Equal(100, units.Single(g => g.Id == "second/garrison").Personnel);
        Assert.Equal(670, units.Where(g => g.Movement?.Purpose == MarchPurpose.Return).Sum(g => g.Personnel));
        Assert.All(units, g => Assert.True(g.Personnel >= CampaignModel.SquadSize));

        var posts = units.Where(g => g.Mission != null).ToArray();
        var legacy = Unit("extra/garrison", 1);
        var tomorrow = Advance(world.Date.AddDays(1), [Unit("later", 200), legacy, .. posts]);
        var roster = ArmyFormations.For(tomorrow.Composition!);
        Assert.Equal(required, OccupationSecurity.Present(tomorrow, zone.RegionId));
        Assert.Equal(201, roster.Where(g => g.Movement?.Purpose == MarchPurpose.Return).Sum(g => g.Personnel));
        Assert.Equal(2, roster.Count(g => g.Mission != null));
        var shortfall = Advance(world.Date.AddDays(1), legacy, Unit("understrength", required - 10));
        Assert.Equal(required - 9, OccupationSecurity.Present(shortfall, zone.RegionId));
    }

    [Theory]
    [InlineData(500, 0, 0)]
    [InlineData(500, 1, 10)]
    [InlineData(500, 490, 490)]
    [InlineData(500, 491, 500)]
    [InlineData(500, 800, 500)]
    [InlineData(7, 10, 7)]
    public void OccupationDoesNotSplitOffIsolatedSoldiers(int personnel, int vacancies, int expected)
    {
        Assert.Equal(expected, FormationDeployments.OccupationDetail(personnel, vacancies));
    }

    [Fact]
    public void ZeroTransportStillAllowsTheGarrisonToDefendAndWithdrawnTroopsToReturn()
    {
        var world = February.Value;
        var state = world.Security!;
        var date = world.Date;
        var initial = state.Defense.Single(d => d.CountryId == "IND");
        var deployments = new FormationDeployments(Scenario, new FormationNetwork([new("IN-PB", "IN-RJ")]));
        var front = new FormationFront("defence", "IN-PB", "IND", .5, false, false);
        var guard = new ArmyFormation("guard", "IN-PB", MilitaryBranch.Land, 80);
        var reserve = new ArmyFormation("reserve", "IN-RJ", MilitaryBranch.Land, 200);
        var recalled = new ArmyFormation("recalled", "IN-PB", MilitaryBranch.Land, 30, HomeRegionId: "IN-RJ");
        var force = initial with
        {
            ActivePersonnel = 310,
            ApprovedMonthlyBudget = 10,
            Composition = ArmyFormations.Apply(initial.Composition!, [guard, reserve, recalled], date),
            Deployment = new(0, 0, 0, 155, [], MovementCapacity: 0),
            Operations = null
        };
        var traffic = new MovementDay(Scenario, state, world.Countries.ToDictionary(c => c.Id), date, null, null);
        var after = deployments.Advance(force, state, [front], true, date,
            ImmutableArray.CreateBuilder<WorldEvent>(), traffic, null);
        var units = ArmyFormations.For(after.Composition!);
        Assert.Equal(front.BattleId, units.Single(g => g.Id == "guard").Mission?.BattleId);
        Assert.Equal(MarchPurpose.Return, units.Single(g => g.Id == "recalled").Movement?.Purpose);
        Assert.Null(units.Single(g => g.Id == "reserve").Movement);
        Assert.Equal(0, DeploymentLogistics.Dispatched(units, date));
        Assert.Equal(310, units.Sum(g => g.Personnel));
    }

    [Fact]
    public void FieldExpansionNeedsAdjacentOccupationAndDoesNotGrantSovereignty()
    {
        var engine = new WorldEngine(Scenario);
        var world = engine.Declare(engine.Create(), "RUS", "UKR", null);
        var state = world.Security!;
        var war = WorldEngine.Pair(Scenario, state, "RUS", "UKR")!;
        var first = Assert.Single(war.Battles);
        var date = first.OpenedOn.AddDays(40);
        var attack = war.SideA == first.Administrator ? war.SideB : war.SideA;
        var finished = first with { ClosedOn = date.AddDays(-8), Score = attack == war.SideA ? 100 : -100 };
        var current = war with { Battles = [finished], Politics = new("test", 90, 2, "Control", "Defence", [], []) };
        var network = Scenario.Security!.FormationNetwork!;
        var fields = new FieldOperations(Scenario, network);
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        DisputeState Expand(SecurityState snapshot) => fields.Expand(current, snapshot, date, events,
            new(Scenario, snapshot, world.Countries.ToDictionary(c => c.Id), date, null, null));
        Assert.Same(current, Expand(state));
        var occupied = state with
        {
            Occupations = [new(first.RegionId, first.Administrator, attack, war.Id, war.ActiveWarId ?? war.Id,
                first.Id, date.AddDays(-7))]
        };
        Assert.Same(current, Expand(occupied with
        {
            Occupations = [occupied.Occupations!.Value[0] with { Disrupted = true }]
        }));
        Assert.Same(current, Expand(occupied with
        {
            BufferRegions = [.. Scenario.Countries.Single(c => c.Id == attack).Regions.Select(r => r.Id)]
        }));
        var expanded = Expand(occupied);
        Assert.Equal(2, expanded.Battles.Length);
        var region = expanded.Battles[1].RegionId;
        Assert.Contains(network.Links, link => !link.SeaCrossing && !link.FleetOnly &&
            (link.From == first.RegionId && link.To == region || link.To == first.RegionId && link.From == region));
        Assert.False(FieldOperations.Front(new("test", "test", "A", "B", "", "", 0, 0, null, []), region).AllowCessionInPeace);
        Assert.Same(current, Expand(occupied with
        {
            BufferRegions = [.. Scenario.Countries
            .SelectMany(c => c.Regions).Select(r => r.Id)]
        }));
    }

    [Fact]
    public void FieldAdvanceCannotClaimAnIslandWithOnlySupportPersonnel()
    {
        var engine = new WorldEngine(Scenario);
        var opening = engine.Declare(engine.Create(), "CHN", "TWN", null);
        var war = WorldEngine.Pair(Scenario, opening.Security!, "CHN", "TWN")!;
        var battle = Assert.Single(war.Battles);
        var force = opening.Security!.Defense.Single(d => d.CountryId == "CHN");
        var entry = new BattleParticipation("CHN", war.SideA == "CHN" ? ConflictSide.A : ConflictSide.B,
            .1, 50, 50, null, 100);
        bool CanEnter(MilitaryBranch branch, string region)
        {
            var formation = new ArmyFormation("test", region, branch, 100, Mission: new(battle.Id, battle.RegionId, false));
            var changed = force with { Composition = force.Composition! with { Formations = [formation] } };
            return FieldOperations.CanEnter(war, battle, [entry], new Dictionary<string, DefenseState> { ["CHN"] = changed });
        }
        Assert.False(CanEnter(MilitaryBranch.Air, battle.RegionId));
        Assert.False(CanEnter(MilitaryBranch.Navy, battle.RegionId));
        Assert.False(CanEnter(MilitaryBranch.Land, "other"));
        Assert.True(CanEnter(MilitaryBranch.Land, battle.RegionId));
    }
}
