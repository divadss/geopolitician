using System.Collections.Immutable;
using System.Text.Json;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Theory]
    [InlineData("CZE", ConsentBasis.Joint)]
    [InlineData("RUS", ConsentBasis.Upper)]
    [InlineData("DEU", ConsentBasis.Chamber)]
    [InlineData("GBR", ConsentBasis.Executive)]
    [InlineData("CHN", ConsentBasis.Committee)]
    [InlineData("CHE", ConsentBasis.Committee)]
    public void DeploymentConsentFollowsConstitutionAcrossIdentifiers(string id, ConsentBasis basis)
    {
        var c = RegimeCountry(id) with { Id = "XYZ", GovernmentSupport = 100 };
        var g = c.Institutions!.Government!;
        var date = g.Reviewed;
        var consent = DeploymentAuthorization.Decide(c, null, date, DeploymentMission.Expedition)!;
        Assert.Equal("XYZ", consent.Country);
        Assert.True(consent.Permitted);
        Assert.Equal(basis, consent.Basis);
        Assert.Equal(ConsentStatus.Granted, consent.Status);
        Assert.Equal(consent, JsonSerializer.Deserialize<DeploymentConsent>(JsonSerializer.Serialize(consent)));
        if (basis is ConsentBasis.Chamber or ConsentBasis.Joint) Assert.True(consent.Votes > consent.Seats / 2);
        if (basis is ConsentBasis.Upper or ConsentBasis.Joint) Assert.True(consent.UpperVotes > consent.UpperSeats / 2);
        Assert.NotNull(consent.ReviewOn);
        var threatened = WithOrder(c with { GovernmentSupport = 0 }, g with { Authority = RegimeState.Interim });
        var denied = DeploymentAuthorization.Decide(threatened, null, date, DeploymentMission.Expedition)!;
        Assert.False(denied.Permitted);
        Assert.Equal(ConsentBasis.NoAuthority, denied.Basis);
        var defence = DeploymentAuthorization.Decide(threatened, null, date, DeploymentMission.Defence)!;
        Assert.True(defence.Permitted);
        Assert.Null(defence.ReviewOn);
        Assert.Equal(ConsentStatus.Defence, defence.Status);
    }

    [Fact]
    public void DeploymentConsentRequiresEachAuthorizedChamberAndExcludesVacancies()
    {
        var c = RegimeCountry("CZE");
        var party = c.Politics!.Parties[0];
        var quiet = party with { Program = party.Program with { Defence = 10 } };
        var hawk = quiet with { Id = "majority", Program = quiet.Program with { Defence = 90 } };
        c = c with
        {
            GovernmentSupport = 49,
            Assembly = new(c.Assembly!.Election, new Dictionary<string, int>
            { [hawk.Id] = 81, [quiet.Id] = 19, ["vacant"] = 20 }, [hawk.Id]),
            Politics = c.Politics with
            {
                Parties = [hawk, quiet],
                Senate = new Dictionary<string, int> { [quiet.Id] = 77, ["vacant-seats"] = 4 }
            }
        };
        var g = c.Institutions!.Government!;
        g = g with { GoverningParty = hawk.Id, Influence = null };
        c = WithOrder(c, g);
        var vote = DeploymentAuthorization.Decide(c, null, g.Reviewed, DeploymentMission.Expedition)!;
        Assert.Equal(100, vote.Seats);
        Assert.Equal(77, vote.UpperSeats);
        Assert.True(vote.Votes > 50);
        Assert.InRange(vote.UpperVotes, 0, 38);
        Assert.False(vote.Permitted);
        var supported = DeploymentAuthorization.Decide(c with { GovernmentSupport = 88 }, null, g.Reviewed,
            DeploymentMission.CollectiveDefence)!;
        Assert.True(supported.Permitted);
        var caretaker = c with { Assembly = c.Assembly! with { Caretaker = true }, GovernmentSupport = 100 };
        Assert.Equal(ConsentBasis.Caretaker, DeploymentAuthorization.Decide(caretaker, null, g.Reviewed, DeploymentMission.Expedition)!.Basis);
    }

    [Fact]
    public void DeploymentConsentReviewCanExpireBetweenStrategyMeetingsWithoutForcingPeace()
    {
        var world = February.Value;
        var date = world.Date.AddDays(6);
        var forces = world.Security!.Defense.ToDictionary(f => f.CountryId);
        var governments = world.Countries.ToDictionary(c => c.Id);
        var c = governments["USA"];
        var first = DeploymentAuthorization.Decide(c, null, date, DeploymentMission.Expedition)!;
        Assert.Equal(ConsentStatus.Provisional, first.Status);
        Assert.Equal(date.AddDays(60), first.ReviewOn);
        Assert.False(DeploymentAuthorization.Due(c, first, date.AddDays(59)));
        Assert.True(DeploymentAuthorization.Due(c, first, date.AddDays(60)));
        Assert.True(DeploymentAuthorization.Due(c with { GovernmentTerm = c.GovernmentTerm + 1 }, first, date.AddDays(8)));
        var denied = DeploymentAuthorization.Decide(c, null, date.AddDays(60), DeploymentMission.Expedition,
            first, 3, 92, 0)!;
        Assert.Equal(ConsentStatus.Withdrawn, denied.Status);
        var council = new WarStrategy(date.AddDays(59), [
            DelegateFor("USA", "USA") with { Consent = first, Support = 3, Exhaustion = 92, OpenToPeace = false },
            DelegateFor("RUS", "RUS") with { Consent = DeploymentAuthorization.Decide(governments["RUS"], null, date, DeploymentMission.Defence) }
        ], []);
        var history = new ConflictHistory(date, date, "Fighting", 60, 60, 60, 3, 50, 50, 5, [], []) { Strategy = council };
        var campaign = new OverseasCampaign("convoy", "RUS", ["USA"], [], []);
        var war = new DisputeState("campaign", "", "USA", "RUS", "", "", 0, 0, date, null, null, "", [],
            Initiator: "USA", Campaign: campaign, Chronicle: history, ActiveWarId: "consent-test");
        var calendar = new WarStrategyCalendar(Scenario);
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var next = calendar.Review(war, world.Security, governments, forces, date.AddDays(60), events);
        Assert.Null(next.PeaceOn);
        Assert.Single(events, e => e.Type == "war_consent" && e.CountryId == c.Id);
        Assert.True(DeploymentAuthorization.Restricted(next, "USA"));
        Assert.False(DeploymentAuthorization.Restricted(next, "RUS"));
        Assert.True(CampaignViability.GroundClosed(next, "USA"));
        Assert.False(DeploymentAuthorization.CanOpenAbroad(next, c, null, false));
        var foreign = new BattleState("regional", "area", "RUS", date, 0, 15, 0, 0, [0]);
        Assert.True(DeploymentAuthorization.MayResume(war, foreign, "RUS"));
        Assert.False(DeploymentAuthorization.MayResume(next, foreign, "RUS"));
        Assert.True(DeploymentAuthorization.MayResume(next, foreign, "USA"));
        var unrelated = foreign with { LocalParties = new("A", "B") };
        Assert.True(DeploymentAuthorization.MayResume(next, unrelated, "A"));
        Assert.False(CampaignCommand.CanExpand(next, forces["USA"]));
        var day = new MovementDay(Scenario, world.Security with { Disputes = [next] }, governments, date.AddDays(60), null, null);
        Assert.False(day.CanDispatch(campaign, "USA"));
        Assert.True(day.CanDispatch(campaign, "RUS"));
        Assert.False(day.Paused(campaign));
        var saved = JsonSerializer.Deserialize<DisputeState>(JsonSerializer.Serialize(next))!;
        Assert.True(DeploymentAuthorization.Restricted(saved, "USA"));
        Assert.Same(saved, calendar.Review(saved, world.Security, governments, forces, date.AddDays(60), events));
        Assert.Single(events, e => e.Type == "war_consent");
    }

    [Fact]
    public void EscalationRequiresAReasonToFightAndAFeasibleMandateEvenAtMutualHostility()
    {
        var world = CoalitionWorld(["CZE", "SVK", "FJI"], ("CZE", "SVK", -100));
        var state = world.Security!;
        var date = world.Date;
        var actor = world.Countries.Single(c => c.Id == "CZE");
        var model = new SecuritySimulation(Scenario, Scenario.Security!);
        string? Obstacle(SecurityState security, double reciprocal = -100, DisputeState? dispute = null) =>
            model.EscalationObstacle(actor, "SVK", reciprocal, dispute, security, date);
        Assert.Null(Obstacle(state));
        var pact = new DefensePact("allies", "Allies", date, false, ["SVK", "CZE"], 100, []);
        Assert.NotNull(Obstacle(state with { DefensePacts = [pact] }));
        Assert.Null(Obstacle(state with { DefensePacts = [pact with { DissolvedOn = date }] }));
        Assert.NotNull(Obstacle(state with { Defense = [.. state.Defense.Where(f => f.CountryId != actor.Id)] }));
        Assert.NotNull(model.EscalationObstacle(actor with { GovernmentSupport = 44, Politics = null }, "SVK", -100, null, state, date));
        Assert.Null(model.EscalationObstacle(actor with { GovernmentSupport = 45, Politics = null }, "SVK", -100, null, state, date));
        Assert.NotNull(model.EscalationObstacle(actor, "FJI", -100, null, state, date));
        var island = world.Countries.Single(c => c.Id == "FJI");
        Assert.True(OverseasCalendar.Fleet(state.Defense.Single(d => d.CountryId == island.Id), date) > 0);
        Assert.NotNull(model.EscalationObstacle(island, "CZE", -100, null, state, date));

        var politics = new ConflictPolitics("Border", 75, 3, "", "", [], []);
        var dispute = new DisputeState("border", "Border", "CZE", "SVK", "", "", -100, 0,
            null, null, null, "", [])
        { Politics = politics };
        Assert.NotNull(Obstacle(state, 0, dispute with { Politics = politics with { Months = 2 } }));
        Assert.Null(Obstacle(state, 0, dispute));
        var demand = new DiplomaticDemand(actor.Id, "SVK", "Trade concessions", date, "Pending", .5, .5);
        DisputeState Talks(DiplomaticDemand terms) => dispute with { Politics = politics with { Demand = terms } };
        Assert.NotNull(Obstacle(state, -100, Talks(demand)));
        Assert.NotNull(Obstacle(state, -100, Talks(demand with { Status = "Accepted" })));
        Assert.Null(Obstacle(state, -100, Talks(demand with { Status = "Accepted", Deadline = date.AddMonths(-6) })));
    }

    // Tests of coalition formation require a charter allowing a declaration.
    // Keep every other rule (both chambers, support, review dates) unchanged.
    private static WorldState AllowDeclaration(WorldState world, string id)
    {
        var c = world.Countries.Single(c => c.Id == id);
        var g = c.Institutions!.Government!;
        var charter = g.Charter!;
        var amended = charter with { Articles = charter.Articles! with { DefensiveWarOnly = false } };
        return world with
        {
            Countries = world.Countries.Replace(c, c with
            { Institutions = c.Institutions with { Government = g with { Charter = amended } } })
        };
    }

    [Fact]
    public void DeploymentConsentAtMinusOneHundredStillRequiresALegalMandate()
    {
        var world = CoalitionWorld(["CZE", "SVK"], ("CZE", "SVK", -100));
        var before = world.Countries.Single(c => c.Id == "CZE");
        var caretaker = before with { Assembly = before.Assembly! with { Caretaker = true } };
        world = world with { Countries = world.Countries.Replace(before, caretaker) };
        var open = WorldEngine.BeginCrisis(world, "CZE", "SVK", null);
        var engine = new WorldEngine(Scenario);
        var denied = engine.ReviewCrises(open with { Date = open.Date.AddDays(5) });
        Assert.Null(denied.Security!.OpinionCrises);
        Assert.Single(denied.Events, e => e.Type == "war_consent_denied" && e.CountryId == "CZE");
        Assert.DoesNotContain(denied.Security.Disputes, d => d.Opposes("CZE", "SVK"));
        var resolved = engine.ReviewCrises(denied);
        Assert.Same(denied, resolved);
        world = world with { Countries = world.Countries.Replace(caretaker, before) };
        WorldState Crisis(WorldState at) => engine.ReviewCrises(WorldEngine.BeginCrisis(at, "CZE", "SVK", null) with
        { Date = open.Date.AddDays(5) });
        var constitutional = Crisis(world);
        Assert.DoesNotContain(constitutional.Security!.Disputes, d => d.Opposes("CZE", "SVK"));
        Assert.Contains(constitutional.Events, e => e.Type == "war_consent_denied" && e.CountryId == "CZE");
        var authorized = Crisis(AllowDeclaration(world, "CZE"));
        var war = Assert.Single(authorized.Security!.Disputes, d => d.Opposes("CZE", "SVK"));
        Assert.Equal(ConsentStatus.Granted, war.OpeningConsent!.Status);
        Assert.Equal(war.OpeningConsent, WarStrategyCalendar.Mandate(war.Chronicle!.Strategy, "CZE")!.Consent);
    }

    [Fact]
    public void DeploymentConsentSeparatesForeignExpeditionsFromDefenceAndCivilianControl()
    {
        var home = RegimeCountry("JPN") with { GovernmentSupport = 100 };
        var on = home.Institutions!.Government!.Reviewed;
        Assert.Equal(ConsentBasis.TerritorialLimit,
            DeploymentAuthorization.Decide(home, null, on, DeploymentMission.Expedition)!.Basis);
        Assert.True(DeploymentAuthorization.Decide(home, null, on, DeploymentMission.Defence)!.Permitted);
        var g = home.Institutions.Government!;
        var free = WithOrder(home, g with { Charter = g.Charter! with { Articles = new(Deployment: WarApproval.Executive) } });
        Assert.True(DeploymentAuthorization.Decide(free, g.Charter, on, DeploymentMission.Expedition)!.Permitted);
        var war = new DisputeState("border", "War", "attacker", home.Id, "", "", 0, 0, on, null, null, "", [], Initiator: "attacker");
        Assert.False(DeploymentAuthorization.CanOpenAbroad(war, home, null, false));
        Assert.True(DeploymentAuthorization.CanOpenAbroad(war, free, g.Charter, false));
        Assert.False(DeploymentAuthorization.CanOpenAbroad(war, free, g.Charter, true));
        var military = WithOrder(home, g with { Authority = RegimeState.Junta, ArmyLoyalty = 95 });
        Assert.Equal(ConsentBasis.MilitaryCouncil,
            DeploymentAuthorization.Decide(military, null, on, DeploymentMission.Expedition)!.Basis);
        var open = RegimeCountry("CZE");
        var secret = RegimeCountry("PRK");
        Assert.True(DeploymentAuthorization.CasualtyPressure(open, .1, 0) >
            DeploymentAuthorization.CasualtyPressure(secret, .1, 0));
        Assert.True(DeploymentAuthorization.CasualtyPressure(secret, .1, 90) >
            DeploymentAuthorization.CasualtyPressure(secret, .1, 0));
        Assert.True(DeploymentAuthorization.ReportQuality(80, open) > DeploymentAuthorization.ReportQuality(80, secret));
    }
}
