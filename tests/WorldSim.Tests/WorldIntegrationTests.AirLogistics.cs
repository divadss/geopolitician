using System.Collections.Immutable;
using System.Text.Json;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Theory]
    [InlineData(null, "Military government", false)]
    [InlineData("Single-party state", null, false)]
    [InlineData("Single-party state", "Single-party state", false)]
    [InlineData("Single-party state", "Military government", true)]
    public void WarStrategyOnlyRecognizesObservedRegimeChanges(string? previous, string? current, bool changed) =>
        Assert.Equal(changed, WarStrategyCalendar.ChangedRegime(previous, current));

    [Fact]
    public void WarStrategyFirstPoliticalReportDoesNotReplaceTheGovernment()
    {
        var scenario = Scenario with { EventSeed = 17 };
        var engine = new WorldEngine(scenario);
        var world = engine.Declare(engine.Create(), "PRK", "KOR", null);
        var openingTerm = world.Countries.Single(c => c.Id == "PRK").GovernmentTerm;
        while (world.Date < scenario.Start.AddMonths(2)) world = engine.Advance(world, true);
        var war = WorldEngine.Pair(scenario, world.Security!, "PRK", "KOR")!;
        var mandate = war.Chronicle!.Strategy!.Members.Single(m => m.Country == "PRK");
        Assert.Equal(openingTerm, mandate.Term);
        Assert.NotNull(mandate.Regime);
        Assert.NotEqual("New government", mandate.Position);
    }

    [Fact]
    public void AirCampaignMultipleRaidsCountOnceWithoutCreatingAGroundBattle()
    {
        var world = February.Value;
        var date = world.Date.AddDays(1);
        var war = new DisputeState("air", "", "ISR", "IRN", "", "", 0, 0, world.Date, null, null, "", [], Initiator: "ISR");
        var before = world.Security! with { Disputes = [war], StrategicHistory = [], BattleUpdates = [] };
        StrategicIncidentRecord Raid(string id) =>
            new(new(id, date, war.Id, "ISR", "IRN", StrategicIncidentKind.Bombardment), id, new(3, 0, 0));
        var after = before with { StrategicHistory = [Raid("morning"), Raid("night")] };
        var ledger = new ConflictEvolution(Scenario);
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var result = ledger.Record(before, after, date, events);
        Assert.Single(events, e => e.Type == "war_opened" && e.PartnerCountryId == "IRN");
        var history = Assert.Single(result.Disputes).Chronicle!;
        Assert.Equal(1, history.Days);
        Assert.Equal(0, history.FrontDays);
        Assert.Equal(0, history.QuietDays);
        Assert.Equal(date, history.FirstContact);
        Assert.Equal(ContactKind.Air, history.OpeningActions);
        Assert.True(history.CostUsd > 0);
        var next = ledger.Record(result, result, date.AddDays(1), ImmutableArray.CreateBuilder<WorldEvent>());
        var quiet = Assert.Single(next.Disputes).Chronicle!;
        Assert.Equal(1, quiet.Days);
        Assert.Equal(1, quiet.QuietDays);
        Assert.Equal(history.CostUsd, quiet.CostUsd);
    }

    [Fact]
    public void WarStrategyRecaptureSupersedesTheInitialDefeatForBothSides()
    {
        var world = February.Value;
        var date = world.Date.AddYears(1);
        var state = world.Security!;
        var opening = new BattleState("first", "FLK", "GBR", world.Date, 100, 8, 0, 0, [], ClosedOn: world.Date.AddDays(8));
        var recovery = new BattleState("return", "FLK", "ARG", world.Date.AddDays(9), -100, 12, 0, 0, [],
            ClosedOn: world.Date.AddDays(21));
        var attack = DelegateFor("ARG", "ARG") with
        { Primary = new("Territorial control", "FLK", 68, 0), BestProgress = 100, StalledMonths = 10, OpenToPeace = false };
        var defend = DelegateFor("GBR", "GBR") with { Primary = new("Defend territory", null, 82, 0) };
        var history = new ConflictHistory(world.Date, recovery.ClosedOn, "Frozen", 20, 20, 0, 0, 40, 40, 40, [], [], QuietDays: 300)
        { Strategy = new(world.Date, [attack, defend], []) };
        var war = new DisputeState("islands", "", "ARG", "GBR", "", "", 0, 0, world.Date, null, null, "",
            [opening, recovery], Initiator: "ARG", Chronicle: history);
        var council = new WarStrategyCalendar(Scenario).Review(war, state, world.Countries.ToDictionary(c => c.Id),
            state.Defense.ToDictionary(f => f.CountryId), date, ImmutableArray.CreateBuilder<WorldEvent>()).Chronicle!.Strategy!;
        Assert.Equal(100, council.Members.Single(x => x.Country == "GBR").Primary.Progress);
        var defeated = council.Members.Single(x => x.Country == "ARG");
        Assert.Equal(0, defeated.Primary.Progress);
        Assert.True(defeated.OpenToPeace);
        Assert.False(council.Accepted);
    }

    [Fact]
    public void AirCampaignEscortOnlyProtectsNearbyTrafficOnce()
    {
        Dictionary<string, int> capacity = new() { ["near"] = 2, ["far"] = 4 };
        Assert.Equal(2, AirCampaignCalendar.Escort(capacity, 3, x => x == "near" ? 100 : 4000));
        Assert.Equal(0, AirCampaignCalendar.Escort(capacity, 3, x => x == "near" ? 100 : 4000));
        Assert.Equal(4, capacity["far"]);
    }

    [Fact]
    public void AirCampaignConvoyDamageStaysOnTheSelectedSailingLeg()
    {
        var day = ShoreDay(0);
        var load = new FieldCargo(4, 8, 12, 16);
        ArmyFormation Unit(string dock) => new(dock, "home", MilitaryBranch.Land, 100,
            Mission: new("war", "front", false, new("port", dock, 0, 100, 0)
            { VoyageDays = 6, ReceivingTerminal = "hub", Onward = ["hub", "road"], LandingBattle = "front" }));
        ArmyFormation[] units = [Unit("west"), Unit("east")];
        var pending = ImmutableArray.CreateBuilder<FreightShipment>();
        CampaignFreight.Dispatch(day, "A", units, CampaignFreight.Voyage(units, 200), load, pending);
        Assert.Equal(2, pending.Count);
        Assert.True(pending[0].Afloat(day.Date.AddDays(3)));
        Assert.False(pending[0].Afloat(day.Date.AddDays(4)));
        var depot = CampaignModel.Consume(default, default, default, default, default, default, 0) with
        { OnRoute = pending.ToImmutable() };
        var (later, gone) = ConflictRecoveryCalendar.RaidStores(depot, StrikeTarget.Convoy, "front", day.Date, .5, pending[0].Leg);
        Assert.Equal(load.Scale(.25), gone);
        Assert.Equal(pending[1], later.OnRoute[1]);
        Assert.Equal(load, later.OnRoute[0].Cargo.Plus(gone).Plus(later.OnRoute[1].Cargo));
        Assert.Equal(0, ConflictRecoveryCalendar.RaidStores(later, StrikeTarget.Convoy, "front",
            day.Date.AddDays(5), 1, pending[0].Leg).Lost.Tons);
    }

    [Fact]
    public void AirCampaignTransportCrossesTheOceanBeforeReachingTheReceivingHub()
    {
        var scenario = Scenario;
        var planner = new AirCampaignCalendar(scenario, scenario.Security!);
        var engine = new WorldEngine(scenario);
        var world = engine.Declare(engine.Create(), "RUS", "USA", null);
        var war = WorldEngine.Pair(scenario, world.Security!, "RUS", "USA")! with
        { Campaign = new("fleet", "USA", ["RUS"], [], []) { Destination = "US-SC" } };
        var force = world.Security!.Defense.First(f => f.CountryId == "RUS");
        var owners = ArmyFormations.RegionOwners(scenario);
        CivilTerminal Terminal(string country, string mode) =>
            scenario.CivilTransport!.Terminals.First(t => t.Mode == mode && owners[t.RegionId] == country);
        var from = Terminal("RUS", "port");
        var to = Terminal("USA", "port");
        var home = owners.First(r => r.Value == "RUS" && r.Key != from.RegionId).Key;
        var ship = new OverseasLift("port", from.Id, 0, 100, 22)
        { VoyageDays = 22, ReceivingTerminal = to.Id, Onward = [to.RegionId, "US-SC"] };
        AirContact? At(OverseasLift journey)
        {
            var unit = new ArmyFormation("sailing", home, MilitaryBranch.Land, 100,
                Mission: new(war.Campaign!.Id, "US-SC", false, journey));
            var actor = force with { Composition = force.Composition! with { Formations = [unit] } };
            return planner.Observe(war, actor, world.Date).SingleOrDefault(c => c.Formation == unit.Id);
        }
        var march = At(ship with { Loaded = 0, Approach = [home, from.RegionId] })!;
        Assert.Equal((StrikeTarget.Column, home), (march.Target, march.Region));
        foreach (var people in new[] { 0, 50 })
        {
            var loading = At(ship with { Loaded = people })!;
            Assert.Equal((StrikeTarget.Assembly, from.RegionId), (loading.Target, loading.Region));
        }
        var departure = At(ship)!;
        var approach = At(ship with { Remaining = 3 })!;
        Assert.Equal(StrikeTarget.Transport, departure.Target);
        Assert.Equal(StrikeTarget.Transport, approach.Target);
        Assert.Equal(to.RegionId, approach.Region);
        Assert.True(planner.DistanceTo(to.RegionId, departure) > 5 * planner.DistanceTo(to.RegionId, approach));
        Assert.True(planner.DistanceTo(from.RegionId, departure) < planner.DistanceTo(from.RegionId, approach));
        Assert.Equal(departure, JsonSerializer.Deserialize<AirContact>(JsonSerializer.Serialize(departure)));
        var landed = At(ship with { Remaining = 2 })!;
        Assert.Equal((StrikeTarget.Column, to.RegionId), (landed.Target, landed.Region));
        Assert.Null(landed.Position);
        var airport = Terminal("USA", "airport");
        var origin = Terminal("RUS", "airport");
        var road = At(ship with
        {
            Mode = "airport",
            Terminal = origin.Id,
            ReceivingTerminal = airport.Id,
            Onward = [airport.RegionId, "US-SC"],
            Remaining = 1,
            RoadProgress = .5
        })!;
        Assert.Equal((StrikeTarget.Column, "US-SC"), (road.Target, road.Region));
        Assert.Equal(StrikeTarget.FieldArmy, At(ship with { Remaining = 0, LandingBattle = "front" })!.Target);
        Assert.Null(At(ship with { Remaining = 1, Returning = true }));
    }

    [Fact]
    public void AirCampaignMissilesDoNotRequireOrSpendAirRotations()
    {
        var scenario = Scenario with { EventSeed = 17 };
        var engine = new WorldEngine(scenario);
        var world = engine.Declare(engine.Create(), "CHN", "TWN", null);
        var war = WorldEngine.Pair(scenario, world.Security!, "CHN", "TWN")!;
        var coast = scenario.Countries.Single(c => c.Id == "TWN").Regions[0].Id;
        var campaign = new OverseasCampaign("sea", "TWN", ["CHN"], [], ["CHN", "TWN"]) { Destination = coast };
        var planner = new AirCampaignCalendar(scenario, scenario.Security!);
        var launches = 0;
        for (var i = 1; i <= 45; i++)
        {
            var date = world.Date.AddDays(i);
            var sample = world.Security! with
            {
                Disputes = [war with { Campaign = campaign }],
                Defense = [.. world.Security!.Defense.Where(f => f.CountryId is "CHN" or "TWN").Select(f => f with
                {
                    Readiness = 90, ApprovedMonthlyBudget = 5000, Stores = new(0, 0, 0, 0, 1, .9, 0, 0),
                    Conventional = f.Conventional! with { Stocks = f.Conventional.Stocks.SetItem((int)MissileKind.AntiShip,
                        new(MissileKind.AntiShip, 1, 1, 60, [])) },
                    Strikes = new(date, 1, 0, 0), AirCampaign = new(date, 0, 0, 0, 0, 1, []),
                    Composition = f.Composition! with { Formations = [new("screen", coast, MilitaryBranch.Navy, 5000)] }
                })]
            };
            var result = planner.Advance(sample, date, ImmutableArray.CreateBuilder<WorldEvent>());
            foreach (var raid in result.StrategicHistory ?? [])
            {
                if (raid.Mission?.Platform != StrikePlatform.AntiShip) continue;
                var actor = result.Defense.Single(f => f.CountryId == raid.Incident.CountryId);
                Assert.Equal(new StrikeReserve(date, 1, 0, 0), actor.Strikes);
                Assert.Equal(0, actor.AirCampaign!.AntiShip);
                Assert.Equal(0, actor.Conventional![MissileKind.AntiShip].Quantity);
                Assert.Equal(1, actor.Conventional[MissileKind.AntiShip].Used);
                Assert.Equal(0, actor.AirCampaign.CrewFatigue);
                Assert.Equal(1, raid.MissileFlight!.Committed);
                launches++;
            }
        }
        Assert.True(launches > 0);
    }
}
