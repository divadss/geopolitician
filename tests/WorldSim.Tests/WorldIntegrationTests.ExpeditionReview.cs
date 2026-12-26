using System.Collections.Immutable;
using System.Text.Json;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void ExpeditionReviewKeepsNationalOrdersSeparateAfterReload()
    {
        var order = new ExpeditionCommand("B", new("island"), new("island", false, null), "landing-B", 12);
        var campaign = new OverseasCampaign("one", "C", ["A", "B", "D"], [], [])
        {
            Theatre = new("main"),
            Site = new("main", true, null),
            LandingBattle = "landing-A",
            Commands = [order],
            LandingDays = 30
        };
        var saved = JsonSerializer.Deserialize<OverseasCampaign>(JsonSerializer.Serialize(campaign))!;
        var primary = saved.ForMember("A");
        var partner = saved.ForMember("B");
        Assert.Equal(primary.Id, partner.Id);
        Assert.Equal("landing-B", partner.LandingBattle);
        Assert.Equal("island", partner.Site!.Region);
        Assert.Equal(12, partner.LandingDays);
        Assert.Equal("B", Assert.Single(partner.Initiators));
        Assert.Equal(["A", "D"], primary.Initiators.ToArray());
        Assert.Equal("landing-A", saved.ForMember("D").LandingBattle);
        Assert.Equal(30, primary.LandingDays);
        Assert.Equal(3, saved.Initiators.Length);
        var legacy = campaign with { Commands = null };
        Assert.Same(legacy, legacy.ForMember("B"));
    }

    [Fact]
    public void LandingChecksMatchTheMainOrderAndEveryIndependentFlank()
    {
        var expedition = new OverseasCampaign("war", "D", ["A", "B", "C"], ["E"], [])
        {
            Theatre = new("main"),
            LandingBattle = "beach",
            Commands =
            [
                new("A", new("north"), new("north", true, null), "north", 2) { Dispatch = "other" },
                new("B", new("east"), new("east", false, null), "east", 1) { Dispatch = "earlier" },
                new("B", new("south"), new("south", true, null), "south", 4),
                new("B", new("west"), new("west", false, null), "west", 1) { Dispatch = "later" },
                new("C", new("waiting"), new("waiting", true, null), null, 0)
            ]
        };
        foreach (var campaign in new[] { expedition, expedition with { Commands = [] }, expedition with { Commands = null } })
            foreach (var id in campaign.Initiators.Concat(campaign.Allies).Append(campaign.Defender))
            {
                var operations = campaign.Operations(id).ToArray();
                Assert.Equal(operations[0].Theatre, campaign.TheatreFor(id));
                foreach (var battle in new[] { "beach", "north", "south", "east", "west", "waiting", "inland" })
                    Assert.Equal(operations.Any(op => op.LandingBattle == battle), campaign.HasLanding(id, battle));
            }
        Assert.False(expedition.HasLanding("C", "beach"));
        Assert.True(expedition.HasLanding("B", "east"));
        Assert.False(expedition.HasLanding("B", "beach"));
    }

    [Fact]
    public void ExpeditionReviewRespectsAnExistingMandateAndRegroupingEvenWhileTalking()
    {
        var world = February.Value;
        var date = new DateOnly(2000, 7, 1);
        var actor = DelegateFor("RUS", "RUS") with { Primary = new("Weaken opponent", null, 80, 5) };
        var council = new WarStrategy(date, [actor, DelegateFor("USA", "USA")], [], Scale: "Major war");
        var history = new ConflictHistory(Scenario.Start, date, "Fighting", 80, 50, 1, 4, 25, 30, 20, [], []) { Strategy = council };
        var theatre = new OverseasTheatre("US-AK") { AuthorizedBy = "RUS" };
        var plan = new OverseasCampaign("war", "USA", ["RUS"], [], [], 40)
        { Theatre = theatre, LandingDays = 50, Site = new("US-AK", true, null) };
        var battle = new BattleState("beach", "US-AK", "USA", Scenario.Start, -100, 50, 0, 0, [0],
            ClosedOn: date.AddDays(-80));
        var war = new DisputeState("war", "", "RUS", "USA", "", "", 0, 0, Scenario.Start,
            null, null, "", [battle], Initiator: "RUS", Campaign: plan, Chronicle: history);
        var forces = world.Security!.Defense.ToDictionary(f => f.CountryId);
        forces["RUS"] = forces["RUS"] with
        {
            Governance = forces["RUS"].Governance! with
            { Authority = MilitaryAuthority.Caretaker, CanAuthorize = false }
        };
        var calendar = new OverseasCalendar(Scenario);
        OverseasTheatre Review(DisputeState w) => calendar.Theatres([w], world.Security!, forces, date,
            ImmutableArray.CreateBuilder<WorldEvent>())[0].Campaign!.Theatre!;
        bool Paused(DisputeState current) => new MovementDay(Scenario, world.Security! with { Disputes = [current] },
            world.Countries.ToDictionary(c => c.Id), date, null, null).Paused(plan);
        Assert.True(actor.OpenToPeace);
        Assert.False(Paused(war));
        Assert.True(Paused(war with { Chronicle = history with { Strategy = council with { FrozenSince = date } } }));
        Assert.True(WarEffort.Unfinished(war) > 0);
        Assert.Equal("Rebuilding landing force", Review(war with
        { Battles = [battle with { ClosedOn = date.AddDays(-40) }] }).Constraint);
        var next = Review(war);
        Assert.Equal("US-AK", next.Coast);
        Assert.Equal(date.AddDays(7), next.ReadyOn);
        Assert.Equal(50, next.PriorLandingDays);
        Assert.Equal("New mandate required", Review(war with
        { Campaign = plan with { Theatre = theatre with { AuthorizedBy = null } } }).Constraint);
        Assert.Equal(theatre, Review(war with { Chronicle = history with { Strategy = council with { Accepted = true } } }));
        Assert.Equal(theatre, Review(war with { Chronicle = history with { Strategy = council with { FrozenSince = date } } }));
    }

    [Fact]
    public void ExpeditionReviewReleasesSurplusWithoutTouchingTheLandingOrLastReserve()
    {
        var date = new DateOnly(2000, 7, 1);
        var source = new TheatreBudget("blocked", "Major", 400, 100, 0, [], 90, "No beachhead");
        var target = new TheatreBudget("active", "Major", 500, 300, 0, [new("battle", 300)], 0, null)
        { Order = new(date, date, "Combat", 300, 0, 0, 0, 0, null) };
        var budget = new ForceBudget(100, 100, 0, 1000, [source, target]);
        ArmyFormation Unit(string key, string? landing = null) => new(key, "home", MilitaryBranch.Land, 100,
            Mission: new("blocked", "home", false, new("port", "dock", 0, 100, 0) { LandingBattle = landing }));
        var first = Unit("A");
        var second = Unit("B");
        var combat = Unit("0", "landing");
        Assert.Equal("A", OverseasCalendar.RecallReserve(budget, [first, second, combat], date));
        Assert.Null(OverseasCalendar.RecallReserve(budget, [first, combat], date));
        Assert.Null(OverseasCalendar.RecallReserve(budget, [first, second, combat], date.AddDays(1)));
        Assert.True(ForcePlanning.ReservePriority(source, false) < ForcePlanning.ReservePriority(source, true));
    }

    [Fact]
    public void ExpeditionReviewBuildsFundedCapacityAndPreservesConcurrentBlockReasons()
    {
        var world = February.Value;
        var force = world.Security!.Defense.Single(d => d.CountryId == "USA");
        var theatre = new TheatreBudget("war", "Major", 500, 400, 0, [new("a", 100)], 1, null, Assigned: 80)
        { LogisticsDays = 90 };
        var budget = new ForceBudget(100, 100, 0, 1000, [theatre]);
        Assert.Equal(91, ForcePlanning.LogisticsDays(theatre, force));
        Assert.Equal(87, ForcePlanning.LogisticsDays(theatre, force with { ApprovedMonthlyBudget = 0 }));
        Assert.Equal(87, ForcePlanning.LogisticsDays(theatre with { Interruption = "Ceasefire" }, force));
        Assert.True(DeploymentLogistics.NetworkGain(force with { Deployment = budget }) > 0);
        var day = new MovementDay(Scenario, world.Security, world.Countries.ToDictionary(c => c.Id), world.Date, null, null);
        day.BlockDispatch("USA", "war", "Port");
        day.BlockDispatch("USA", "a", "Rail");
        day.BlockDispatch("USA", "a", "Rail");
        day.BlockDispatch("USA", "other", "Other");
        day.BlockDispatch("CAN", "a", "Unrelated");
        Assert.Equal(["Rail", "Port"], day.Blocks("USA", theatre).Select(x => x.Reason));
    }
}
