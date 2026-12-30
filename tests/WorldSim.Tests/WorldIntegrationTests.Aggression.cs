using System.Collections.Immutable;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void AggressionDistinguishesRestorationFromAnnexationAndRepeatedViolations()
    {
        Assert.Equal(0, WarAccountability.Severity("Territorial control", true, false));
        Assert.Equal(0, WarAccountability.Severity("Defend territory", false, false));
        var limited = WarAccountability.Severity("Limited action", false, false);
        Assert.True(limited < WarAccountability.Severity("Territorial control", false, false));
        Assert.True(limited < WarAccountability.Severity("Limited action", false, true));
    }

    [Fact]
    public void AggressionCreatesLimitedClaimsAndPoliticalRiskOnlyForTheResponsibleGovernment()
    {
        var date = Scenario.Start;
        var history = new ConflictHistory(date, date, "Ceasefire", 90, 50, 0, 2, 60, 60, 40, [], [],
            CapitalLossUsd: 90);
        var war = new DisputeState("war", "", "B", "A", "", "", 0, 0, date, null, null, "", [],
            Initiator: "A", Chronicle: history)
        { Responsibility = new(date, "A", "B", "Territorial control", 1, []) };
        var a = DelegateFor("A", "A") with { Support = 20, Killed = 80 };
        var b = DelegateFor("B", "B") with { Support = 20, Killed = 80 };
        var offers = WarStrategyCalendar.Bargain(war, history, new(date, [b, a], []), date.AddDays(90),
            ImmutableArray.CreateBuilder<WorldEvent>());
        var bid = Assert.Single(offers.Bids);
        Assert.Equal("A", bid.Payer);
        Assert.InRange(bid.ReparationsUsd, .01, a.Entry.Output * .03);
        Assert.Equal(0, WarAccountability.Compensation(war, history, a with { OpenToPeace = false }, b));
        Assert.Equal(0, WarAccountability.DefeatPressure(war, b, date));
        Assert.True(WarAccountability.DefeatPressure(war, a, date) > 0);
        Assert.Equal(0, WarAccountability.DefeatPressure(war with { PeaceOn = date }, a, date.AddYears(2)));
    }

    [Fact]
    public void AggressionOutsidePactRequiresMajorityAndPhysicalContactToSuspendCooperation()
    {
        const string actor = "CZE", other = "SVK";
        var world = February.Value;
        var service = new CollectiveDefense(Scenario);
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var pact = service.Open().Single(p => p.Id == "natoTreaty") with { Members = [actor, "DEU", "POL"] };
        var countries = world.Countries.ToDictionary(c => c.Id);
        var war = new DisputeState("test", "", actor, other, "", "", -50, -70, world.Date, null, null, "", [],
            Initiator: actor, Chronicle: new(world.Date, world.Date, "Open conflict", 1, 1, 1, 0, 0, 0, 0, [], []));
        DefensePact Review(ImmutableArray<string> votes, bool combat = true)
        {
            var attack = war with
            {
                Responsibility = new(world.Date, actor, other, "Territorial control", 1, votes),
                Chronicle = combat ? war.Chronicle : null
            };
            var security = world.Security! with { DefensePacts = [pact], Disputes = [attack] };
            return service.Review(security, countries, new(), world.Date.AddDays(1), events).DefensePacts!.Value.Single();
        }
        Assert.Contains(actor, Review(["DEU", "POL"], false).Members);
        Assert.Contains(actor, Review(["DEU"]).Members);
        var result = Review(["DEU", "POL"]);
        Assert.DoesNotContain(actor, result.Members);
        Assert.True(result.Party(actor));
    }

    [Fact]
    public void AggressionSuspendsAnApplicationAtTheNextReviewWithoutPunishingTheVictim()
    {
        var world = February.Value;
        var eu = world.Europe!;
        var war = new DisputeState("war", "", "CZE", "SVK", "", "", 0, 0, world.Date, null, null, "", [], Initiator: "CZE")
        { Responsibility = new(world.Date, "CZE", "SVK", "Territorial control", 1, []) };
        EuropeanUnion Review(DisputeState conflict) => EuropeanIntegration.Close(eu, Scenario,
            world with { Security = world.Security! with { Disputes = [conflict] } }, world.Date.AddMonths(1), null, null,
            ImmutableArray.CreateBuilder<WorldEvent>());
        var response = Review(war);
        Assert.Equal(EuropeanStage.Suspended, response.Countries["CZE"].Stage);
        Assert.Equal(eu.Countries["SVK"].Stage, response.Countries["SVK"].Stage);
        Assert.Equal(eu.Countries["CZE"].Stage, Review(war with { Responsibility = null }).Countries["CZE"].Stage);
    }

    [Fact]
    public void AggressionDoesNotBypassNeutralityWhenDeliveringAmmunition()
    {
        var world = February.Value;
        var state = world.Security!;
        var day = world.Date.AddDays(1);
        var war = new DisputeState("war", "", "CZE", "SVK", "", "", 0, 0, world.Date, null, null, "", [], Initiator: "CZE")
        { Responsibility = new(world.Date, "CZE", "SVK", "Territorial control", 1, ["AUT"]) };
        var mission = new SupportMission(war.Id, "AUT", "SVK", world.Date, day, day.AddDays(30),
            new(100, 0, 0, 0, 0), 50, 0, 0, .8, true, false);
        var opening = state with { Disputes = [war], WarRelations = new([mission], [], []) };
        var governments = world.Countries.ToDictionary(c => c.Id);
        var donor = governments["AUT"];
        SecurityState Review(bool consent)
        {
            governments["AUT"] = donor with { Politics = donor.Politics! with { DefenseMandate = consent } };
            return WartimeDiplomacy.Advance(Scenario, opening, [war], day,
                ImmutableArray.CreateBuilder<WorldEvent>(), governments: governments);
        }
        Assert.Empty(Review(false).WarRelations!.Missions);
        var delivered = Review(true);
        Assert.True(Assert.Single(delivered.WarRelations!.Missions).Delivered);
        Assert.Equal("AUT", Assert.Single(delivered.Disputes.Single().Responsibility!.Suppliers!.Value));
    }

    [Fact]
    public void AggressionMediationCannotEndAnAuthorizedCampaignOnItsOwn()
    {
        var engine = new WorldEngine(Scenario);
        var (world, seat) = CabinetEntry(engine, February.Value, "CZE");
        var target = StateFrontier.Read(Scenario, world, "CZE").With("SVK")!.TerritorialTargets[0];
        var order = new PlayerOrder(Guid.NewGuid(), Guid.NewGuid(), "CZE", world.PlayerStates!.Find("CZE")!.Office!.Leader.Mandate,
            "war", "SVK", "territory", Confirm: true, Region: target, Seat: seat);
        var next = engine.Advance(engine.Govern(world, order).World, true);
        var security = next.Security!;
        var war = Assert.Single(security.Disputes, d => d.Opposes("CZE", "SVK"));
        var calendar = new WarStrategyCalendar(Scenario);
        var date = next.Date.AddDays(43);
        WarMandate Review(string response)
        {
            var state = security with
            {
                NuclearAffairs = security.NuclearAffairs! with { Crises = [new(war.Id, "talks", date, response)] }
            };
            var review = calendar.Review(war, state, next.Countries.ToDictionary(c => c.Id),
                state.Defense.ToDictionary(f => f.CountryId), date, ImmutableArray.CreateBuilder<WorldEvent>());
            Assert.Equal(date, review.Chronicle!.Strategy!.Reviewed);
            return review.Chronicle.Strategy.Members.Single(m => m.Country == "CZE");
        }
        Assert.False(Review("Talks over a treaty compliance allegation").OpenToPeace);
        Assert.False(Review("Mediation after a diplomatic dispute").OpenToPeace);
        Assert.True(Review("Emergency international session").OpenToPeace);
    }

    [Fact]
    public void WithdrawnLinesRequireActualPresenceAndPreserveEarlierCombatHistory()
    {
        var state = February.Value.Security!;
        var start = February.Value.Date;
        var force = state.Defense.Single(f => f.CountryId == "CZE");
        var field = SuppliedLine();
        var line = new FieldFront(start, "Holding", 0, 50, .4, 1, .2, .5, field, field, [new(1, 0, 0, 0)], 0, 0, 0);
        var battle = new BattleState("sector", "SK-TC", "SVK", start, 20, 1, 0, 0, [],
            CeasefireUntil: start.AddDays(30))
        { Line = line, Track = [line.Sample()] };
        var war = new DisputeState("war", "", "CZE", "SVK", "", "", 0, 0, start, null, null, "", [battle]);
        BattleState Review(string region)
        {
            var composition = force.Composition! with { Formations = [new("column", region, MilitaryBranch.Land, 250)] };
            return TerritorialControl.WithdrawnLines(state with
            {
                Disputes = [war],
                Defense = [force with { Composition = composition }]
            }, start.AddDays(1)).Disputes.Single().Battles.Single();
        }
        Assert.Same(line, Review("SK-TC").Line);
        var withdrawn = Review("CZ-80");
        Assert.Null(withdrawn.Line);
        Assert.Equal(0, withdrawn.Score);
        Assert.Equal(1, Assert.Single(withdrawn.Track!.Value).A);
    }
}
