using System.Collections.Immutable;
using System.Text.Json;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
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
        forces["RUS"] = forces["RUS"] with { ApprovedMonthlyBudget = 0 };
        Assert.Null(Plan().Campaign!.Commands);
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
        FormationFront[] Alerts(AirContact contact) => calendar.IslandAlerts(force with
        { AirCampaign = new(world.Date, 0, 0, 0, 1, 0, [contact, contact]) }, [war], day).ToArray();
        Assert.Equal("GUM", Assert.Single(Alerts(signal)).RegionId);
        Assert.Empty(Alerts(signal with { Seen = world.Date.AddDays(-8) }));
        Assert.Empty(Alerts(signal with { Enemy = "CAN" }));
        Assert.Empty(Alerts(signal with { Quality = .1 }));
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
