using System.Collections.Immutable;
using System.Text.Json;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void RegionalOrdersCountOnlyPresentNationalContingentsAfterReload()
    {
        var line = SuppliedLine() with
        {
            Contributions = [("own", 0, 0, 0), ("partner", 7, 0, 0), ("support", 10, 0, 0)],
            Report = Kit([]) with
            {
                Units = [
                    new("partner", "engineers", 110, 0, 0, "land", 0, 0),
                    new("own", "guard", 430, 0, 0, "land", 0, 0),
                    new("partner", "brigade", 820, 0, 0, "land", 0, 0),
                    new("support", "battery", 240, 0, 0, "port", 0, 0),
                    new("travelling", "column", 0, 1600, 0, "land", 2, 0)]
            }
        };
        var reloaded = JsonSerializer.Deserialize<FieldForce>(JsonSerializer.Serialize(line))!;
        Assert.Empty(reloaded.Contributions);
        foreach (var flank in new[] { line, reloaded })
        {
            Assert.Equal((430, 2), ForcePlanning.OnLine(flank, "own"));
            Assert.Equal((930, 2), ForcePlanning.OnLine(flank, "partner"));
            Assert.Equal((0, 3), ForcePlanning.OnLine(flank, "travelling"));
        }
    }

    private static BattleState RegionalBattle(string region, double km, int hours)
    {
        var force = SuppliedLine();
        var sector = new ContactSector(.4, .4, .1, .1) { Hours = hours, EngagedA = 100, EngagedB = 80 };
        return new BattleState("battle-" + region, region, "USA", Scenario.Start, 0, 40, 0, 0, [0])
        {
            Line = new(Scenario.Start, "Holding", 0, km, .1, 1, 0, .6, force, force,
                [sector, sector, sector, sector], 0, 0, 0)
        };
    }

    [Fact]
    public void RegionalCommandMergesNeighboursAndSplitsWideLinesWithoutCopyingMen()
    {
        var map = new RegionalOperations(Scenario with
        {
            Security = Scenario.Security! with
            { FormationNetwork = new([new("east", "west"), new("west", "island", true)]) }
        });
        var rows = new[] { RegionalBattle("east", 50, 0), RegionalBattle("west", 70, 5), RegionalBattle("island", 24, 0) };
        var first = map.Map(rows, Scenario.Start).ToArray();
        Assert.Equal(2, first.Length);
        var live = Assert.Single(first, x => x.Active);
        Assert.Equal(120, live.Km, 6);
        Assert.Equal(12, live.Density, 6);
        Assert.DoesNotContain(live.Sections, s => s.Region == "island");
        Assert.All(map.Map(rows, Scenario.Start.AddDays(1)), axis =>
        {
            Assert.False(axis.Active);
            Assert.Equal(0, axis.Density);
        });
        var wide = map.Map([RegionalBattle("east", 480, 4)], Scenario.Start).ToArray();
        Assert.True(wide.Length > 1);
        Assert.Equal(480, wide.Sum(x => x.Km), 6);
        Assert.Equal(4, wide.SelectMany(x => x.Sections).Select(x => (x.Battle, x.Lane)).Distinct().Count());
        Assert.Equal(400, wide.SelectMany(x => x.Sections).Sum(s => s.A));
    }

    [Fact]
    public void RegionalPlansShareGeometryButKeepNationalPrioritiesAndDifferentFronts()
    {
        var map = new RegionalOperations(Scenario with
        {
            Security = Scenario.Security! with
            { FormationNetwork = new([new("east", "west"), new("west", "island", true)]) }
        });
        var today = Scenario.Start.AddDays(1);
        var war = new DisputeState("war", "", "A", "B", "", "", 0, 0, Scenario.Start, null, null, "",
            [RegionalBattle("east", 50, 0), RegionalBattle("west", 70, 5), RegionalBattle("island", 24, 0)]);
        var layouts = new RegionalOperations.Layouts();
        TheatreBudget Plan(string country, string primary, string other, int strength)
        {
            FormationFront Sector(string id) => new("battle-" + id, id, country, .25, false, true, Objective: id == primary);
            FormationFront[] areas = [Sector("east"), Sector(other)];
            var budget = new TheatreBudget("war", "Major", strength, strength, 0,
                [new("battle-" + other, strength - 10), new("battle-east", 10)], 0, null);
            return map.Organize(budget, areas, [war], country, today, 0, layouts);
        }
        var first = Assert.Single(Plan("A", "west", "west", 300).Commands!.Value);
        var second = Assert.Single(Plan("B", "east", "west", 600).Commands!.Value);
        Assert.Equal("battle-west", first.MainBattle);
        Assert.Equal("battle-east", second.MainBattle);
        Assert.Equal(300, first.Personnel);
        Assert.Equal(600, second.Personnel);
        Assert.Equal(120, second.WidthKm, 8);
        var split = Plan("C", "east", "island", 100).Commands!.Value;
        Assert.Equal([10, 90], split.Select(c => c.Personnel).ToArray());
        Assert.Equal([50d, 24d], split.Select(c => c.WidthKm).ToArray());
    }

    [Fact]
    public void MovementUsesFirstSectorAndRechecksRevisedTheatres()
    {
        var world = February.Value;
        var state = world.Security!;
        var day = new MovementDay(Scenario, state, world.Countries.ToDictionary(c => c.Id), world.Date, null, null);
        var sectors = Enumerable.Range(1, 150).Select(i => new SectorBudget("front-" + i, i)).ToImmutableArray();
        var theatre = new TheatreBudget("war", "Major", 12000, 12000, 0,
            sectors.Add(new("front-150", 25)), 0, null);
        var plan = new ForceBudget(100, 20, 0, 500, [theatre, theatre with { War = "other" }]);
        var force = state.Defense[0] with { Deployment = plan, ActivePersonnel = 15000 };
        day.IndexSectors([plan]);
        Assert.Same(theatre, day.Theatre(plan, "front-150"));
        Assert.Equal(.01, ForcePlanning.Share(force, "front-150", .7, day));
        Assert.Equal(.7, ForcePlanning.Share(force, "new", .7, day));
        var changed = theatre with { Sectors = sectors.SetItem(149, new("front-150", 300)) };
        var revised = force with { Deployment = plan with { Theatres = [changed] } };
        Assert.Equal(.02, ForcePlanning.Share(revised, "front-150", .7, day));
        Assert.Equal(.01, ForcePlanning.Share(force, "front-150", .7, day));
    }

    [Fact]
    public void OnlyFullyLoadedTransportsCanReportATravelTime()
    {
        var lift = new OverseasLift("port", "origin", 35, 100, 4) { LandingBattle = "front" };
        int Days(OverseasLift carrier) => DeploymentLogistics.IncomingDays(
            new("unit", "home", MilitaryBranch.Land, 100, Mission: new("lift", "front", false, carrier)), FieldDate);

        Assert.Equal(0, Days(lift));
        Assert.Equal(0, Days(lift with { Loaded = 134 }));
        Assert.Equal(4, Days(lift with { Loaded = 135 }));
        Assert.Equal(0, Days(lift with { Loaded = 135, Returning = true }));
        Assert.Equal(0, Days(lift with { Loaded = 135, Approach = ["hub"] }));
        Assert.Equal(4, Days(lift with { Freight = new("origin", "pier", 0, 6) }));
        Assert.Equal(0, Days(lift with { Loaded = 99, Freight = new("origin", "pier", 35, 6) }));
    }

    [Fact]
    public void IncomingColumnsRetainArrivalOrderAndTheirActualLandingBattle()
    {
        var world = February.Value;
        var country = world.Security!.Defense.First(f => f.Composition != null);
        var road = new ArmyFormation("column", "home", MilitaryBranch.Land, 50,
            new("east", world.Date.AddDays(3), "move"), Mission: new("east", "east", false));
        var lift = new OverseasLift("port", "port", 0, 80, 5) { LandingBattle = "east" };
        var ship = new ArmyFormation("ship", "home", MilitaryBranch.Land, 80,
            Mission: new("campaign", "east", false, lift));
        var force = country with
        {
            Composition = country.Composition! with
            {
                Formations = [road, ship, road with { Id = "halted", Movement = road.Movement! with { Waiting = "traffic" } },
                    ship with { Id = "return", Mission = ship.Mission! with { Lift = lift with { Returning = true } } },
                    road with { Id = "west", Mission = new("west", "west", false) }]
            },
            FieldInventory = [],
            EquipmentPurchases = [],
            SupportWork = [new("tank", 1, Light: 2), new("gun", 1, Heavy: 1), new("tank", 2, Medium: 5)]
        };
        var result = new FieldOperations.Reinforcements(force.CountryId, force, world.Date);
        Assert.Equal(["column", "ship", "halted"], result.Incoming["east"].Select(u => u.Formation).ToArray());
        Assert.Equal([3, 5, 0], result.Incoming["east"].Select(u => u.Days).ToArray());
        Assert.Single(result.Incoming["west"]);
        Assert.False(result.Incoming.ContainsKey("campaign"));
        Assert.Equal([7, 1], result.Workshops.Select(s => s.Repairs).ToArray());
    }

    [Fact]
    public void RegionalCommandRationsTonnageAndReturnsUnusedShares()
    {
        RegionalCommand Order(string region, double tons) => new(region, "guard", "Protect territory",
            [region], 5000, 1, 50, 0, tons);
        var demand = new Dictionary<string, double> { ["east"] = 100, ["west"] = 100, ["port"] = 1 };
        RegionalOperations.Ration(demand, 80, [Order("east", 75), Order("west", 25), Order("port", 10)]);
        Assert.Equal(80, demand.Values.Sum(), 7);
        Assert.Equal(1, demand["port"]);
        Assert.True(demand["east"] > demand["west"]);
        Assert.True(CampaignModel.Dispersion(300, 10000, 0) > CampaignModel.Dispersion(30, 10000, 0));
        Assert.True(CampaignModel.Dispersion(300, 10000, .8) > CampaignModel.Dispersion(300, 10000, 0));
        Assert.True(CampaignModel.FrontLimit(500000, .7, 30, 0) > CampaignModel.FrontLimit(500000, .7, 30, .8));
    }

    [Fact]
    public void RegionalCommandKeepsIndependentConvoysAndMandatesAfterReload()
    {
        var plan = new OverseasCampaign("war", "USA", ["RUS", "CHN"], [], [])
        {
            LandingBattle = "B1",
            Theatre = new("A"),
            Commands =
            [
                new("RUS", new("B"), new("B", false, null), "B2", 5) { Dispatch = "flank" },
                new("CHN", new("C"), new("C", true, null), "B3", 9)
            ]
        };
        var saved = JsonSerializer.Deserialize<OverseasCampaign>(JsonSerializer.Serialize(plan))!;
        var own = saved.Operations("RUS").ToArray();
        Assert.Equal(["war", "flank"], own.Select(p => p.Id));
        Assert.All(own, p => Assert.Equal("RUS", Assert.Single(p.Initiators)));
        Assert.Equal(["B1", "B2"], own.Select(p => p.LandingBattle));
        Assert.Equal("B3", Assert.Single(saved.Operations("CHN")).LandingBattle);
        Assert.True(saved.Owns("flank"));
        Assert.False(saved.Owns(null));
        Assert.False(saved.Owns("other"));
        var roster = ImmutableArray.Create(new ArmyFormation("additional", "home", MilitaryBranch.Land, 50,
            Mission: new("flank", "home", false, new("port", "berth", 15, 100, 0)))).ToBuilder();
        Assert.Equal(12, ConflictRecoveryCalendar.RemoveCrew(roster,
            new("war", "RUS", MilitaryBranch.Land, 12, .5, Campaign: saved.Id) { Dispatches = saved }));
        Assert.Equal(38, roster[0].Personnel);
    }

    [Fact]
    public void RegionalCommandPreparesAnotherLandingWithoutOpeningAnEmptyBattle()
    {
        var state = February.Value.Security!;
        var date = new DateOnly(2000, 6, 1);
        var strategy = new WarStrategy(date, [DelegateFor("RUS", "RUS") with { Support = 70, Exhaustion = 5,
            Primary = new("Weaken opponent", null, 80, 5) }, DelegateFor("USA", "USA")], [], Scale: "Major war");
        var history = new ConflictHistory(Scenario.Start, date, "Fighting", 80, 50, 1, 4, 25, 30, 20, [], []) { Strategy = strategy };
        var beach = RegionalBattle("US-AK", 100, 4);
        var campaign = new OverseasCampaign("war", "USA", ["RUS"], [], [], 40)
        { Theatre = new("US-AK"), LandingBattle = beach.Id, Site = new("US-AK", true, null) };
        var war = new DisputeState("war", "", "RUS", "USA", "", "", 0, 0, Scenario.Start,
            null, null, "", [beach], Initiator: "RUS", Campaign: campaign, Chronicle: history);
        var forces = state.Defense.ToDictionary(f => f.CountryId);
        forces["RUS"] = forces["RUS"] with { Governance = null, Readiness = 100, Stores = null };
        var calendar = new OverseasCalendar(Scenario);
        DisputeState Plan() => calendar.Theatres([war], state, forces, date, ImmutableArray.CreateBuilder<WorldEvent>())[0];
        var next = Plan();
        Assert.Single(next.Battles);
        var extra = Assert.Single(next.Campaign!.Commands ?? []);
        Assert.NotEqual("US-AK", extra.Theatre.Coast);
        Assert.NotNull(extra.Dispatch);
        Assert.Null(extra.Battle);
        var tomorrow = calendar.Theatres([next], state, forces, date.AddDays(1), ImmutableArray.CreateBuilder<WorldEvent>())[0];
        Assert.Equal(extra.Dispatch, Assert.Single(tomorrow.Campaign!.Commands ?? []).Dispatch);
        Assert.Single(tomorrow.Battles);
        var remote = new BattleState("regional", "PK-PB", "PAK", Scenario.Start, 0, 20, 0, 0, [0],
            CeasefireUntil: date.AddDays(15), LocalParties: new("IND", "PAK"));
        war = war with { Battles = [beach, remote] };
        Assert.Equal(extra.Dispatch, Assert.Single(Plan().Campaign!.Commands ?? []).Dispatch);
        war = war with { Battles = [beach with { CeasefireUntil = date.AddDays(15) }] };
        Assert.Null(Plan().Campaign!.Commands);
        war = war with { Battles = [beach] };
        forces["RUS"] = forces["RUS"] with { ApprovedMonthlyBudget = 0 };
        Assert.Null(Plan().Campaign!.Commands);
    }

    [Fact]
    public void RegionalPartnersWaitForTheLocalOpponentOnEitherSideOfTheWar()
    {
        var world = February.Value;
        var date = world.Date;
        var battle = new BattleState("sector", "IN-PB", "IND", date, 0, 0, 0, 0, [0],
            LocalParties: new("IND", "PAK"));
        var war = new DisputeState("war", "", "RUS", "USA", "", "", 0, 0, Scenario.Start,
            null, null, "", [battle], Initiator: "RUS", Partners: [
                new("IND", "RUS", "RUS", date, "Joint declaration", true),
                new("PAK", "USA", "USA", date, "Joint declaration", true)]);
        ParticipationRequest[] roster = [new(battle.Id, battle.RegionId, "IND", ConflictSide.A, .2, 50),
            new(battle.Id, battle.RegionId, "PAK", ConflictSide.B, .2, 50)];
        var forces = world.Security!.Defense.Where(d => d.CountryId is "IND" or "PAK")
            .ToDictionary(f => f.CountryId, f => f with { AirCampaign = null });
        bool Waiting(DisputeState w, BattleState b) => SecuritySimulation.AwaitingThreat(w, b, "IND", roster, forces, date);
        Assert.True(Waiting(war, battle));
        Assert.True(Waiting(war with { Initiator = "USA" }, battle));
        Assert.False(Waiting(war, battle with { ActiveDays = 1 }));

        var enemy = forces["PAK"];
        var march = new FormationMovement(battle.RegionId, date.AddDays(1), "move", MarchPurpose.Deployment);
        var unit = new ArmyFormation("column", "PK-PB", MilitaryBranch.Land, 50, march,
            Mission: new(battle.Id, battle.RegionId, false));
        bool With(ArmyFormation column)
        {
            forces["PAK"] = enemy with { Composition = enemy.Composition! with { Formations = [column] } };
            return Waiting(war, battle);
        }
        Assert.False(With(unit));
        Assert.False(With(unit with { Movement = null, RegionId = battle.RegionId }));
        Assert.True(With(unit with { Movement = march with { WaitingDays = DeploymentLogistics.ReinforcementHorizon } }));
        Assert.True(With(unit with { Personnel = 0 }));
        Assert.True(With(unit with
        {
            Movement = null,
            Mission = new(battle.Id, battle.RegionId, false,
            new("sea", "port", 0, 50, 5, Returning: true))
        }));
        var signal = new AirContact(war.Id, "PAK", StrikeTarget.Column, battle.RegionId, null, date, .7, "ally");
        forces["IND"] = forces["IND"] with { AirCampaign = new(date, 0, 0, 0, 1, 0, [signal]) };
        Assert.False(Waiting(war, battle));
    }

    [Fact]
    public void RegionalCommandReinforcesAnIslandOnlyAfterAnObservedThreat()
    {
        var world = February.Value;
        var state = world.Security!;
        var war = new DisputeState("war", "", "RUS", "USA", "", "", 0, 0, Scenario.Start,
            null, null, "", [], Campaign: new("war", "USA", ["RUS"], [], []), Initiator: "RUS");
        var day = new MovementDay(Scenario, state with { Disputes = [war] }, world.Countries.ToDictionary(c => c.Id),
            world.Date, null, null);
        var calendar = new OverseasCalendar(Scenario);
        var force = state.Defense.Single(f => f.CountryId == "USA") with { Governance = null };
        var signal = new AirContact("war", "RUS", StrikeTarget.Transport, "GUM", null, world.Date, .7, "ally");
        FormationFront[] Alerts(AirContact contact, DisputeState? episode = null) => calendar.IslandAlerts(force with
        { AirCampaign = new(world.Date, 0, 0, 0, 1, 0, [contact, contact]) }, [episode ?? war], day).ToArray();
        var first = Assert.Single(Alerts(signal));
        Assert.Equal("GUM", first.RegionId);
        Assert.Empty(Alerts(signal with { Seen = world.Date.AddDays(-8) }));
        Assert.Empty(Alerts(signal with { Seen = world.Date.AddDays(1) }));
        Assert.Empty(Alerts(signal with { Enemy = "CAN" }));
        Assert.Empty(Alerts(signal with { Quality = .1 }));
        var partner = new WarPartner("BRA", "RUS", "RUS", world.Date, "Agreement", true);
        var ally = signal with { Enemy = partner.CountryId };
        Assert.Single(Alerts(ally, war with { Partners = [partner] }));
        Assert.Empty(Alerts(ally, war with { Partners = [partner with { On = world.Date.AddDays(1) }] }));
        Assert.Empty(Alerts(ally, war with { Partners = [partner with { LeftOn = world.Date }] }));
        Assert.Empty(Alerts(ally, war with { Partners = [partner with { Ally = "USA" }] }));
        var beach = new BattleState(first.BattleId, first.RegionId, "USA", Scenario.Start, 0, 1, 0, 0, [0]);
        Assert.Empty(Alerts(signal, war with { Battles = [beach] }));
        var regrouping = war with { Battles = [beach with { ClosedOn = world.Date.AddDays(-1) }] };
        var guard = Assert.Single(Alerts(signal, regrouping));
        Assert.NotEqual(first.BattleId, guard.BattleId);
        Assert.Equal(OverseasCalendar.NextShoreKey(regrouping, first.RegionId), guard.BattleId);
        Assert.Equal(guard.BattleId, Assert.Single(Alerts(signal with { Seen = world.Date.AddDays(-2) }, regrouping)).BattleId);
        Assert.Empty(war.Battles);
    }

    [Fact]
    public void RegionalCommandRequiresAnObjectiveForAnEmptyIsolatedOutpost()
    {
        var calendar = new OverseasCalendar(Scenario);
        var excluded = Scenario.Countries.Single(c => c.Id == "USA").Regions.Where(r => r.Id != "UMI")
            .Select(r => r.Id).ToHashSet();
        var control = new Dictionary<string, string>();
        Assert.Null(calendar.Coast("USA", ["US-HI"], control, excluded: excluded));
        Assert.Equal("UMI", calendar.Coast("USA", ["US-HI"], control, "UMI", excluded));
    }

    [Theory]
    [InlineData("USA", "FLK", "GB-LONDON")]
    [InlineData("GBR", "US-HI", "US-AK")]
    public void CoastReviewEvaluatesEachEligibleShoreOnceAndKeepsTheNearestOrigin(string defender, string first, string second)
    {
        var calendar = new OverseasCalendar(Scenario);
        var state = February.Value.Security!;
        var controls = new Dictionary<string, string>();
        var survey = new OverseasCalendar.LandingSurvey(calendar, state, February.Value.Date, controls);
        var routes = new FormationRoutes(Scenario, Scenario.Security!.FormationNetwork!);
        var visited = new HashSet<string>();
        double Assess(string region, double km)
        {
            Assert.True(visited.Add(region));
            Assert.Equal(Math.Min(routes.Distance(first, region), routes.Distance(second, region)), km);
            return 0;
        }
        var selected = calendar.Coast(defender, [first, second, first], controls, survey: survey, approach: Assess);
        Assert.NotNull(selected);
        Assert.Contains(selected, visited);
        Assert.Same(survey.At(selected).Site, survey.At(selected).Site);
        Assert.Equal(selected, calendar.Coast(defender, [second, first], controls, survey: survey));
        Assert.Null(calendar.Coast(defender, [first], controls, survey: survey, approach: (_, _) => double.PositiveInfinity));
    }

    [Fact]
    public void RegionalCommandSharesOnlyIdleCapacityWithAnAuthorizedPartner()
    {
        var world = February.Value;
        var state = world.Security!;
        var day = new MovementDay(Scenario, state, world.Countries.ToDictionary(c => c.Id), world.Date, null, null);
        var war = new DisputeState("war", "", "USA", "RUS", "", "", 0, 0, Scenario.Start,
            null, null, "", [], Partners: [new("CAN", "USA", "USA", Scenario.Start, "Treaty", false)]);
        var forces = state.Defense.ToDictionary(f => f.CountryId);
        ForceBudget Budget(int used) => new(100, 20, 0, 500, [new("war", "Major", 400, 350, 0, [], 0, null)], 120, used);
        foreach (var id in new[] { "USA", "CAN", "RUS" })
            forces[id] = forces[id] with { Deployment = Budget(id == "USA" ? 120 : 0), Governance = null };
        var plans = forces.Where(p => p.Key is "USA" or "CAN" or "RUS").ToDictionary(p => p.Key, _ => Budget(0));
        RegionalOperations.ShareTransport(plans, [war], forces, day, _ => 130);
        Assert.Equal(130, plans["USA"].MovementCapacity);
        Assert.Equal(110, plans["CAN"].MovementCapacity);
        Assert.Equal(120, plans["RUS"].MovementCapacity);
        Assert.Equal(0, plans.Values.Sum(p => p.SharedMovement));
    }
}
