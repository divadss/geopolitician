using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Theory]
    [InlineData("CZE", "SVK")]
    [InlineData("SVK", "CZE")]
    public void CabinetStartsTerritorialWarOnTheChosenLiveBorder(string id, string opponent)
    {
        var engine = new WorldEngine(Scenario);
        var (world, seat) = CabinetEntry(engine, February.Value, id);
        var frontier = StateFrontier.Read(Scenario, world, id);
        var targets = frontier.With(opponent)!.TerritorialTargets;
        Assert.NotEmpty(targets);
        var order = new PlayerOrder(Guid.NewGuid(), Guid.NewGuid(), id, world.PlayerStates!.Find(id)!.Office!.Leader.Mandate,
            "war", opponent, "territory", Confirm: true, Region: targets[0], Seat: seat);
        Assert.Contains("Potvrďte", Assert.Throws<InvalidOperationException>(() =>
            engine.Govern(world, order with { Confirm = false })).Message);
        Assert.Throws<InvalidOperationException>(() => engine.Govern(world, order with { Region = null }));
        Assert.Throws<InvalidOperationException>(() => engine.Govern(world, order with { Region = frontier.Districts[0].Region }));
        var occupied = world.Security!.Occupations ?? [];
        WorldState Block(WorldState original, string target) => original with
        {
            Security = original.Security! with
            {
                Occupations = occupied.Add(new(target, opponent, id, "other", "previous", "held", world.Date))
            }
        };
        var blocked = Block(world, targets[0]);
        Assert.DoesNotContain(targets[0], StateFrontier.Read(Scenario, blocked, id).With(opponent)!.TerritorialTargets);
        Assert.Contains("přechod", Assert.Throws<InvalidOperationException>(() => engine.Govern(blocked, order)).Message);
        var tried = engine.Govern(world, order);
        var stale = engine.ReviewPlayerStates(Block(tried.World, targets[0]) with { Date = tried.Receipt.Review!.Value, Events = [] });
        Assert.DoesNotContain(stale.Security!.Disputes, d => d.Opposes(id, opponent));
        Assert.Contains(stale.PlayerStates!.Find(id)!.Office!.Minutes, m => m.MotionId == order.Id && m.Result == "cancelled");
        foreach (var target in targets)
        {
            var filed = engine.Govern(world, order with { Id = Guid.NewGuid(), Region = target });
            var next = engine.Advance(filed.World, true);
            var war = Assert.Single(next.Security!.Disputes, d => d.Opposes(id, opponent));
            var opening = Assert.Single(war.Battles, b => b.DeclaredObjective);
            Assert.Equal(target, opening.RegionId);
            Assert.Equal(opponent, opening.Administrator);
            var goal = war.Chronicle!.Strategy!.Members.Single(m => m.Country == id).Primary;
            Assert.Equal("Territorial control", goal.Goal);
            Assert.Equal(target, goal.Region);
            var mandate = war.Chronicle.Strategy.Members.Single(m => m.Country == id);
            Assert.Equal(next.Countries.Single(c => c.Id == id).GovernmentTerm, mandate.OrderedByTerm);
            Assert.True(WarAccountability.Severe(war));
            Assert.Equal(opponent, war.Responsibility!.Defender);
            Assert.True((opponent == war.SideA ? war.AttitudeA : war.AttitudeB) < -50);
            Assert.Same(next, WarAccountability.OnDeclaration(Scenario, next));
            Assert.True(next.Countries.Single(c => c.Id == id).Progress!.Reputation <
                world.Countries.Single(c => c.Id == id).Progress!.Reputation);
            Assert.Contains(next.Events, e => e.Type == "war_objective" && e.RegionId == target);
            var following = engine.Advance(next, true);
            Assert.Contains(following.Security!.Disputes.Single(d => d.Id == war.Id).Battles, b => b.RegionId == target);
        }
    }

    [Fact]
    public void CabinetTerritorialDeclarationStillRequiresAValidMandate()
    {
        var engine = new WorldEngine(Scenario);
        var (world, seat) = CabinetEntry(engine, February.Value, "AUT");
        var leader = world.PlayerStates!.Find("AUT")!.Office!.Leader;
        var target = StateFrontier.Read(Scenario, world, "AUT").With("CZE")!.TerritorialTargets[0];
        var order = new PlayerOrder(Guid.NewGuid(), Guid.NewGuid(), "AUT", leader.Mandate, "war", "CZE",
            "territory", Confirm: true, Region: target, Seat: seat);
        Assert.Contains("Neutralita", Assert.Throws<InvalidOperationException>(() => engine.Govern(world, order)).Message);
    }

    [Fact]
    public void CabinetEveryOfferedConstitutionKeepsThePurchasedSeat()
    {
        var engine = new WorldEngine(Scenario);
        var world = February.Value;
        var prices = StatePrices.Prepare(Scenario, engine.Create());
        var offer = GovernmentMarket.Offers(Scenario, world, prices, "AUT").Single();
        var job = offer.Offices.Single(j => j.Role == GovernmentMarket.Executive);
        Assert.Contains(offer.Transitions, r => r.Id == "referendum");
        foreach (var route in offer.Transitions)
            foreach (var form in route.Forms)
            {
                var seat = Guid.NewGuid();
                var order = new SeatOrder(Guid.NewGuid(), Guid.NewGuid(), offer.Country, job.Role, offer.Term, offer.Form,
                    job.Party, job.Credits + route.Premium + form.Premium, 1, route.Id, form.Id);
                Assert.True(NationalTransition.Matches(offer, order));
                var held = engine.ReviewSeats(engine.Appoint(world, new(order, seat, world.Date)));
                var player = held.PlayerStates!.Find(offer.Country)!;
                var office = player.Office!;
                var country = held.Countries.First(c => c.Id == offer.Country);
                Assert.Equal(form.Id, FoundingCatalog.GoverningForm(country.Institutions)?.Id);
                Assert.Equal(form.Id, office.Leader.Form);
                Assert.Equal(seat, Assert.Single(player.Seats ?? []).Id);
                Assert.Equal(route.Id, player.Transition?.Route);
                Assert.True(player.HasExecutive);
            }
    }

    [Fact]
    public void CabinetChangesTheCurrentWarMandateAndCanDelegateItAgain()
    {
        var engine = new WorldEngine(Scenario);
        const string id = "AUT";
        var original = February.Value;
        var security = NuclearWar(id) with { Occupations = null };
        var old = new WarObjective("Limited action", null, 36, 15);
        var member = new WarMandate(id, id, original.Date, new(100, 500, 300, 500, null, .3, 0), 1, null,
            old, new("Reduce threat", null, 45, 0), 65);
        var history = new ConflictHistory(null, null, "Active", 10, 10, 0, 0, 0, 0, 0, [], [])
        { Strategy = new(original.Date, [member], []) };
        var war = security.Disputes.Single() with { Chronicle = history, Initiator = id };
        var (world, seat) = CabinetEntry(engine, original with { Security = security with { Disputes = [war] } }, id);
        WorldState Decide(string goal)
        {
            var filed = engine.Govern(world, new(Guid.NewGuid(), Guid.NewGuid(), id,
                world.PlayerStates!.Find(id)!.Office!.Leader.Mandate, "objective", war.Id, goal, Seat: seat, Confirm: true));
            return engine.ReviewPlayerStates(filed.World with { Date = filed.Receipt.Review!.Value, Events = [] });
        }
        WarMandate Mandate() => world.Security!.Disputes.Single().Chronicle!.Strategy!.Members.Single();
        Assert.Throws<InvalidOperationException>(() => Decide("Territorial control"));
        world = Decide("Weaken opponent");
        Assert.Equal("Weaken opponent", Mandate().Primary.Goal);
        Assert.Equal(old, Mandate().Secondary);
        Assert.Equal(0, Mandate().Primary.Progress);
        Assert.Equal(world.Countries.First(c => c.Id == id).GovernmentTerm, Mandate().OrderedByTerm);
        world = Decide("automatic");
        Assert.Null(Mandate().OrderedByTerm);
        var effort = engine.Govern(world, new(Guid.NewGuid(), Guid.NewGuid(), id, world.PlayerStates!.Find(id)!.Office!.Leader.Mandate,
            "warEconomy", Option: "conversion", Value: 70, Seat: seat, Confirm: true));
        var applied = engine.ReviewPlayerStates(effort.World with { Date = effort.Receipt.Review!.Value, Events = [] });
        var level = applied.Countries.First(c => c.Id == id).Directives?.Conversion;
        Assert.Equal(70, level);
        var fighting = history with { FirstContact = world.Date };
        Assert.Equal(.18, WarDynamics.Conversion(member, 0, fighting, 1, 0, 100, level));
        Assert.Equal(0, WarDynamics.Conversion(member, 1, fighting, 1, 0, 100, 0));
        Assert.Equal(0, WarDynamics.Conversion(member, 1, fighting, 1, 0, 0, level));
        Assert.Equal(0, WarDynamics.Messaging(member, 1, 1, 10, 0));
        var end = engine.ReviewSeats(applied with { Security = applied.Security! with { Disputes = [] } });
        Assert.Null(end.Countries.First(c => c.Id == id).Directives?.Conversion);
    }

    [Theory]
    [InlineData("CZE")]
    [InlineData("CHE")]
    public void CabinetCanDeclineEmergencyPowersButCannotInventAThreat(string id)
    {
        var c = RegimeCountry(id);
        var regime = c.Institutions!.Government! with { Emergency = null };
        var on = regime.Reviewed.AddMonths(1);
        var threat = new PoliticalSignals(Fighting: true, Invader: "XYZ", Occupied: .10);
        var cabinet = c with { Directives = new(c.GovernmentTerm, Emergency: "noEmergency") };
        Assert.Null(EmergencyProtocol.Review(cabinet, regime, threat, on, 1));
        var replacement = cabinet with { GovernmentTerm = c.GovernmentTerm + 1 };
        var order = EmergencyProtocol.Review(replacement, regime, threat, on, 1);
        Assert.NotNull(order);
        var lifted = EmergencyProtocol.Review(cabinet, regime with { Emergency = order }, threat, on.AddDays(1), 1);
        Assert.Equal(EmergencyOutcome.Lifted, lifted?.Outcome);
        Assert.Null(EmergencyProtocol.Review(c with { Directives = new(c.GovernmentTerm, Emergency: "lawful") },
            regime, new(), on, 1));
    }

    private static (WorldState World, Guid Seat) CabinetEntry(WorldEngine engine, WorldState world, string id)
    {
        var offer = GovernmentMarket.Offers(Scenario, world, StatePrices.Prepare(Scenario, engine.Create()), id).Single();
        var job = offer.Offices.Single(j => j.Role == GovernmentMarket.Executive);
        var route = offer.Transitions.Single(r => r.Id == "coup");
        var form = route.Forms.Single(f => f.Id == "personal");
        var seat = Guid.NewGuid();
        var order = new SeatOrder(Guid.NewGuid(), Guid.NewGuid(), id, job.Role, offer.Term, offer.Form, job.Party,
            job.Credits + route.Premium + form.Premium, 1, route.Id, form.Id);
        return (engine.Appoint(world, new(order, seat, world.Date)), seat);
    }

    [Theory]
    [InlineData("USA")]
    [InlineData("RUS")]
    public void CabinetRequiresLiveWarAndCurrentAuthorization(string id)
    {
        var engine = new WorldEngine(Scenario);
        var security = NuclearWar(id) with { Occupations = null };
        var affairs = security.NuclearAffairs!;
        var side = affairs.Countries[id];
        var doctrine = side.Doctrine! with { PledgeOn = null };
        security = security with
        {
            NuclearAffairs = affairs with
            { Countries = affairs.Countries.SetItem(id, side with { Doctrine = doctrine }) }
        };
        var (world, seat) = CabinetEntry(engine, February.Value with { Security = security }, id);
        var order = new PlayerOrder(Guid.NewGuid(), Guid.NewGuid(), id, world.PlayerStates!.Find(id)!.Office!.Leader.Mandate,
            "nuclear", "survival", "authorize", Seat: seat, Confirm: true);
        Assert.Throws<InvalidOperationException>(() => engine.Govern(world, order with { Confirm = false }));
        Assert.Throws<InvalidOperationException>(() => engine.Govern(world, order with { Seat = Guid.NewGuid() }));
        Assert.Throws<InvalidOperationException>(() => engine.Govern(world, order with { Target = "unknown" }));
        var filed = engine.Govern(world, order);
        var due = filed.World with { Date = filed.Receipt.Review!.Value, Events = [] };
        var war = due.Security!.Disputes.Single();
        WorldState Review(SecurityState changed) => engine.ReviewPlayerStates(due with { Security = changed });
        var peace = Review(due.Security with { Disputes = [war with { PeaceOn = due.Date }] });
        Assert.Empty(peace.Security!.NuclearAffairs!.Reports ?? []);
        var replaced = Review(due.Security with { Disputes = [war with { WarSince = due.Date }] });
        Assert.Empty(replaced.Security!.NuclearAffairs!.Reports ?? []);
        var pledged = Review(due.Security with
        {
            NuclearAffairs = affairs with
            { Countries = affairs.Countries.SetItem(id, side with { Doctrine = doctrine with { PledgeOn = world.Date } }) }
        });
        Assert.Empty(pledged.Security!.NuclearAffairs!.Reports ?? []);
        var decided = Review(due.Security);
        var result = decided.Security!.NuclearAffairs!;
        var report = Assert.Single(result.Reports ?? []);
        Assert.Equal(id, report.Action!.Actor);
        Assert.Equal(doctrine.Reserve - report.Action.Committed, result.Countries[id].Doctrine!.Reserve);
        Assert.Single(engine.ReviewPlayerStates(decided).Security!.NuclearAffairs!.Reports ?? []);
    }

    [Fact]
    public void CabinetReactionCanOccurOrPassAndCannotBeRerolled()
    {
        const string id = "AUT";
        var (world, _) = CabinetEntry(new WorldEngine(Scenario), February.Value, id);
        var date = world.Date.AddDays(7);
        var before = world.Countries.First(c => c.Id == id);
        WorldState Check(bool incident)
        {
            var seed = Enumerable.Range(1, 2000).First(s =>
                incident ? RandomEventCalendar.Sample(s, date, "transition", id) < .02 :
                    RandomEventCalendar.Sample(s, date, "transition", id) > .66);
            var engine = new WorldEngine(Scenario with { EventSeed = seed });
            var prior = engine.ReviewPlayerStates(world with { Date = date.AddDays(-1), Events = [] });
            Assert.Equal(0, prior.PlayerStates!.Find(id)!.Transition!.Reviews);
            return engine.ReviewPlayerStates(prior with { Date = date, Events = [] });
        }
        var peaceful = Check(false);
        Assert.Null(peaceful.PlayerStates!.Find(id)!.Transition!.Incident);
        Assert.Equal(before.GovernmentSupport, peaceful.Countries.First(c => c.Id == id).GovernmentSupport);
        var crisis = Check(true);
        var change = crisis.PlayerStates!.Find(id)!.Transition!;
        Assert.Equal("armySplit", change.Incident);
        Assert.Equal(date, change.IncidentOn);
        Assert.Equal(change, Check(true).PlayerStates!.Find(id)!.Transition);
        Assert.True(before.GovernmentSupport > crisis.Countries.First(c => c.Id == id).GovernmentSupport);
        Assert.Single(crisis.Events, e => e.Type == "constitutional_crisis");
        var next = new WorldEngine(Scenario).ReviewPlayerStates(crisis with { Date = date.AddDays(23), Events = [] });
        Assert.DoesNotContain(next.Events, e => e.Type == "constitutional_crisis");
    }

    [Fact]
    public void CabinetCallupsRespectFundingAndReturnTheSameReservists()
    {
        var month = new DateOnly(2000, 2, 1);
        var opening = new DefenseState("state", 1000, 500, 500, 70, StandingPayroll: 10) { Orders = new(1, 50) };
        var rules = new DefenseDefinition("state", 1000, 500, .04, 70, Mobilization: new(400, 200, .5));
        Assert.Equal(0, MilitaryAccounting.Settle(opening, rules, month, 0, 10000, true).LastCallups);
        var called = MilitaryAccounting.Settle(opening, rules, month, 500, 10000, true);
        Assert.Equal(250, called.MobilizedPersonnel);
        Assert.Equal(250, called.Reserves);
        var released = MilitaryAccounting.Settle(called with { Orders = new(1, 0) }, rules, month.AddMonths(1), 500, 10000, true);
        Assert.Equal(50, released.MobilizedPersonnel);
        Assert.Equal(1500, released.ActivePersonnel + released.Reserves);
    }
}
