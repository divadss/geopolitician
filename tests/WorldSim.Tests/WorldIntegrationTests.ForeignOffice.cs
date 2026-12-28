using System.Collections.Immutable;
using System.Text.Json;
using WorldSim.Core;
using WorldSim.Data;
using WorldSim.Server;
using WorldSim.Simulation;
using Route = WorldSim.Simulation.DiplomaticFlows.Route;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    private static CountryState Delegation(string id, params Negotiation[] agenda)
    {
        var c = February.Value.Countries.Single(x => x.Id == id);
        return c with
        {
            Society = c.Society! with
            {
                Relations = [],
                Talks = null,
                Office = c.Society!.Office! with { Agenda = [.. agenda], Honoured = 0, Reneged = 0, Reliability = 50 }
            }
        };
    }

    private static Negotiation FileFor(string supplier, string topic = DiplomaticFlows.Industry, bool secret = false)
    {
        var signed = February.Value.Date;
        return new("Bilateral talks", topic, supplier, "In force", 2, .8, signed.AddMonths(-1), signed,
            "Confirmed", secret ? "" : "signature")
        {
            Terms = new(100, null, 12, AgreementPerformance.Ordinary, "CAN", secret, signed)
        };
    }

    private static (DiplomaticRound Desk, ImmutableArray<WorldEvent> News) Meet(DateOnly date, DiplomaticFlows flows,
        CountryState[] participants, SecurityState? security = null, int? seed = null)
    {
        var world = February.Value with
        {
            Date = date,
            Countries = [.. participants],
            Events = [],
            Constitution = null,
            Security = security
        };
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var scenario = seed.HasValue ? Scenario with { EventSeed = seed.Value } : Scenario;
        var round = new DiplomaticRound(scenario, world, new(null, security, date), flows, [], events);
        round.Resolve();
        return (round, events.ToImmutable());
    }

    [Fact]
    public void ForeignOfficeRunsIndependentRoundsAndKeepsOneDeliveryLedger()
    {
        var date = February.Value.Date.AddMonths(1);
        var flows = new DiplomaticFlows();
        var industrial = new Route("CAN", "USA", DiplomaticFlows.Industry);
        var food = new Route("CAN", "FRA", DiplomaticFlows.Food);
        flows.Record(industrial, 25);
        flows.Record(industrial, 55);
        flows.Record(food, 56);
        flows.Record(food, -20);
        flows.Record(food, double.NaN);
        flows.Record(food with { Buyer = "FRA" }, 70);
        var active = FileFor("USA");
        var proposal = FileFor("FRA", DiplomaticFlows.Food);
        proposal = proposal with
        {
            Stage = "Proposal",
            Offer = .99,
            Round = 1,
            EventId = "proposal",
            Terms = proposal.Terms! with { SignedOn = null }
        };
        var canada = Delegation("CAN", active, proposal);
        var seller = Delegation("FRA");
        var other = Delegation("USA");
        var (round, news) = Meet(date, flows, [canada, seller, other]);
        var account = round.For(canada.Id);
        Assert.Equal(2, account.Agenda.Count);
        Assert.Empty(round.For(other.Id).Agenda);
        Assert.Equal(1, round.For(other.Id).Inbound);
        var floor = account.Agenda.Single(n => n.Topic == industrial.Topic).Terms!;
        Assert.Equal(80, floor.Due);
        Assert.Equal(floor.Due, floor.Received);
        Assert.Equal(80, flows.Delivered(industrial));
        Assert.Equal(56, flows.Delivered(food));
        var counter = account.Agenda.Single(n => n.Topic == food.Topic);
        Assert.Equal("Counteroffer", counter.Stage);
        Assert.Equal(seller.Id, counter.Terms!.ProposedBy);
        Assert.Equal(9, counter.Terms.Duration);
        Assert.Equal(AgreementPerformance.Relief, counter.Terms.Safeguard);
        Assert.Equal(new AgreementOffer(proposal.Updated, canada.Id, 99, 12, AgreementPerformance.Ordinary),
            counter.Terms.PreviousOffer);
        Assert.True(counter.Offer < proposal.Offer);
        Assert.Equal("proposal", Assert.Single(news).CauseId);
        Assert.Equal(counter.EventId, account.Summary()!.EventId);

        var repeat = Meet(date, flows, [seller, other, canada]).Desk.For(canada.Id);
        Assert.Equal(account.Agenda, repeat.Agenda);
        var revised = Meet(date.AddMonths(1), flows, [Delegation("CAN", active, counter), seller, other]);
        var answer = revised.Desk.For(canada.Id).Agenda.Single(n => n.Partner == seller.Id);
        Assert.Equal("Counteroffer", answer.Stage);
        Assert.Equal(canada.Id, answer.Terms!.ProposedBy);
        Assert.Equal(AgreementPerformance.Verified, answer.Terms.Safeguard);
        Assert.Equal(seller.Id, answer.Terms.PreviousOffer!.ProposedBy);
        Assert.Equal(counter.Updated, answer.Terms.PreviousOffer.On);
        Assert.True(answer.Offer > counter.Offer);
        Assert.Contains(revised.News, e => e.CauseId == counter.EventId);
    }

    [Fact]
    public void ForeignOfficeExchangeRequiresWholeFundedMonthsWithoutWaivingOldArrears()
    {
        var terms = new AgreementTerms(1, null, 12, AgreementPerformance.Relief, "a", false, February.Value.Date);
        var expected = new[] { 1, 0, 1, 0, 1, 0, 1, 0, 1, 0, 1, 0 };
        foreach (var (index, amount) in expected.Index())
        {
            var due = AgreementPerformance.Instalment(DiplomaticFlows.Technology, terms, .5);
            Assert.Equal(amount, due);
            var completed = index == 0 ? 0 : index == 1 ? 1 : amount;
            terms = AgreementPerformance.Settle(terms, due, completed, terms.SignedOn!.Value.AddMonths(index + 1),
                index == 1, false, false);
            Assert.Equal(0, terms.Excused);
            if (index == 1) Assert.Equal("Made good", terms.Outcome);
        }
        Assert.Equal(6, terms.Due);
        Assert.Equal(6, terms.Received);
        Assert.Equal("Completed", terms.Outcome);
        Assert.Equal(0, AgreementPerformance.Instalment(DiplomaticFlows.Technology, terms, .5));
    }

    [Fact]
    public void ForeignOfficeUsesClosedMonthsAndNeverBanksSurplusesOrWaivesPriorDebt()
    {
        var terms = FileFor("FRA").Terms! with { Duration = 4, Safeguard = AgreementPerformance.Relief };
        var start = terms.SignedOn!.Value;
        AgreementTerms Settle(AgreementTerms current, int month, double delivery, bool unable = false,
            bool breach = false) => AgreementPerformance.Settle(current, 80, delivery, start.AddMonths(month), unable, breach, false);
        Assert.Same(terms, Settle(terms, 0, 100));
        var first = Settle(terms, 1, 200);
        Assert.Equal(80, first.Received);
        Assert.Same(first, Settle(first, 1, 200));
        Assert.Same(first, AgreementPerformance.Settle(first, 80, 80, start.AddMonths(1).AddDays(7), false, false, false));
        var delay = Settle(first, 2, 60);
        Assert.Equal(100, AgreementPerformance.Requested(delay, .8));
        Assert.Equal("In arrears", delay.Outcome);
        var excused = Settle(delay, 3, 10, true, true);
        Assert.Equal("Relief applied", excused.Outcome);
        Assert.Equal(20, excused.Due - excused.Received);
        Assert.Equal(1, excused.Excused);
        var last = Settle(excused, 4, 80);
        Assert.Equal(20, AgreementPerformance.Requested(last, .8));
        Assert.Equal("In force", AgreementPerformance.Outcome(last));
        var madeGood = Settle(last, 5, 40);
        Assert.Equal("Completed", madeGood.Outcome);
        Assert.Equal(last.Due, madeGood.Due);
        Assert.Equal(madeGood.Due, madeGood.Received);
        Assert.Same(madeGood, Settle(madeGood, 6, 40));
        Assert.Equal("Repudiation", Settle(first, 2, 80, breach: true).Outcome);
        Assert.Equal("Incomplete", Settle(Settle(Settle(last, 5, 0), 6, 0), 7, 0).Outcome);
        Assert.Equal("Suspended", AgreementPerformance.Settle(first, 80, 90, start.AddMonths(2), false, false, true).Outcome);
    }

    [Fact]
    public void ForeignOfficeFoodMinimumUsesOnlyExistingCapacityAndSharesRoutesOnce()
    {
        var buyer = Delegation("CAN", FileFor("FRA", DiplomaticFlows.Food));
        var seller = Delegation("FRA");
        var other = Delegation("USA");
        CapacitatedLink[] routes = [new(0, 1, 25), new(0, 2, 60), new(0, 3, 100), new(0, 1, 0)];
        double[] stocks = [90, 0, 0, 0];
        double[] needs = [0, 25, 60, 120];
        double[] received = new double[4];
        double[] sent = new double[4];
        var deliveries = FoodCommitments.Allocate([seller, buyer, other], [0, 1, 1, 2], routes, stocks, needs, received, sent);
        Assert.Equal(90, deliveries.Sum(), 8);
        Assert.Equal(90, sent[0], 8);
        Assert.Equal(90, received.Sum(), 8);
        Assert.InRange(received[1] + received[2], 80, 85);
        Assert.Equal(0, deliveries[3]);
        Assert.Equal(25, routes[0].Capacity);
        Assert.All(stocks, s => Assert.True(s >= 0));
        Assert.All(needs, n => Assert.True(n >= 0));
    }

    [Fact]
    public void ForeignOfficeNegotiatesCapacityReliefWithoutCancellingExistingArrears()
    {
        var date = February.Value.Date;
        var terms = FileFor("FRA").Terms!;
        var first = AgreementPerformance.Settle(terms, 80, 56, date.AddMonths(1), true, false, false);
        var second = AgreementPerformance.Settle(first, 80, 54, date.AddMonths(2), true, false, false);
        var revised = AgreementPerformance.Amend(first, second, .8, date.AddMonths(2));
        Assert.Equal(80, revised.OriginalMinimum);
        Assert.True(.8 * revised.Reference < 55);
        Assert.Equal(50, revised.Due - revised.Received);
        Assert.Same(revised, AgreementPerformance.Amend(first, revised, .8, date.AddMonths(3)));
        var strict = second with { Safeguard = AgreementPerformance.Verified };
        Assert.Same(strict, AgreementPerformance.Amend(first, strict, .8, date.AddMonths(2)));
    }

    [Fact]
    public void ForeignOfficeReconsidersBothPartiesAfterTurnoverAndMigratesWithoutInventedPerformance()
    {
        var date = February.Value.Date.AddMonths(1);
        var active = FileFor("USA");
        var flows = new DiplomaticFlows();
        flows.Record(new("CAN", "USA", active.Topic), 96);
        var buyer = Delegation("CAN", active);
        var partner = Delegation("USA");
        var updated = Meet(date, flows, [buyer with { GovernmentTerm = buyer.GovernmentTerm + 1 }, partner]);
        var renewed = Assert.Single(updated.Desk.For("CAN").Agenda);
        Assert.Equal(date, renewed.Terms!.ReviewedOn);
        Assert.Equal("In force", renewed.Stage);
        Assert.Equal("signature", Assert.Single(updated.News).CauseId);
        var replaced = partner with { Society = partner.Society! with { Office = partner.Society!.Office! with { Regime = "old" } } };
        var second = Meet(date, flows, [buyer, replaced]);
        Assert.True(second.Desk.For("USA").RegimeChanged);
        Assert.Equal(date, Assert.Single(second.Desk.For("CAN").Agenda).Terms!.ReviewedOn);
        var legacy = buyer with { Society = buyer.Society! with { Office = null, Talks = active with { Terms = null } } };
        var imported = Meet(date, flows, [legacy, partner]);
        var migrated = Assert.Single(imported.Desk.For("CAN").Agenda).Terms!;
        Assert.Equal(date, migrated.SignedOn);
        Assert.Equal(0, migrated.Months);
        Assert.Equal(0, migrated.Received);
        Assert.Empty(imported.Desk.For("CAN").Notes);
        var unverified = Meet(date, new(), [legacy, partner]);
        Assert.Equal("Suspended", Assert.Single(unverified.Desk.For("CAN").Agenda).Stage);
        Assert.Empty(unverified.Desk.For("CAN").Notes);
    }

    [Fact]
    public void ForeignOfficeSecretAgreementsHavePrivateConsequencesUntilExposed()
    {
        var date = February.Value.Date.AddMonths(1);
        var deal = FileFor("FRA", secret: true);
        deal = deal with { Terms = deal.Terms! with { Duration = 1 } };
        var flows = new DiplomaticFlows();
        flows.Record(new("CAN", "FRA", deal.Topic), 100);
        var buyer = Delegation("CAN", deal);
        var seller = Delegation("FRA");
        seller = seller with { GovernmentTerm = seller.GovernmentTerm + 1 };
        bool hidden = false, disclosed = false;
        for (var seed = 0; seed < 100 && !(hidden && disclosed); seed++)
        {
            var (round, news) = Meet(date, flows, [buyer, seller], seed: seed);
            var file = Assert.Single(round.For("CAN").Agenda);
            Assert.Equal("Completed", file.Stage);
            var receipt = Assert.Single(round.For("CAN").Notes).Experience;
            Assert.Equal("Agreement fulfilled", receipt.Kind);
            if (file.Confidential)
            {
                Assert.Null(round.For("CAN").Summary());
                Assert.Empty(news);
                Assert.True(receipt.Confidential);
                Assert.Equal(0, round.For("FRA").Kept);
                Assert.Equal(0, round.For("FRA").Standing);
                hidden = true;
            }
            else
            {
                Assert.Equal(date, file.Terms!.DisclosedOn);
                Assert.Equal(file.EventId, round.For("CAN").Summary()!.EventId);
                Assert.False(receipt.Confidential);
                Assert.Contains(news, e => e.Type == "agreement_disclosed" && e.CauseId == file.EventId);
                Assert.Equal(1, round.For("FRA").Kept);
                disclosed = true;
            }
        }
        Assert.True(hidden && disclosed);
    }

    [Theory]
    [InlineData("CAN", "USA")]
    [InlineData("FRA", "ITA")]
    public void ForeignOfficeRefusalsHaveADirectionAndConstrainedAlliesAreTreatedDifferently(string id, string ally)
    {
        var date = February.Value.Date.AddMonths(1);
        var host = Delegation(id);
        var other = Delegation(ally);
        var vote = new ForeignResponse(ally, id, CollectiveDefense.Declined, "Treaty", date, 0);
        var war = new DisputeState("w", "conflict", id, "opponent", "", "", 0, 0, date, null, null, "", []);
        (ForeignOffice Office, DiplomaticMemory Memory) Resolve(bool constrained)
        {
            var dispute = war with { Councils = [new("Treaty", date, id, true, [vote with { Constrained = constrained }])] };
            var (round, _) = Meet(date, new(), [host, other], new([], [dispute]));
            Assert.Empty(round.For(ally).Notes);
            var memory = DiplomaticHistory.Settle(id, [], date, null, [], round.For(id).Notes);
            return (round.For(ally).Close(date), Assert.Single(memory));
        }
        var refused = Resolve(false);
        var unable = Resolve(true);
        Assert.True(refused.Office.Reliability < unable.Office.Reliability);
        Assert.Equal(1, refused.Office.Reneged);
        Assert.Equal(0, unable.Office.Reneged);
        Assert.True(refused.Memory.Trust < unable.Memory.Trust);
        var hurt = host with { Society = host.Society! with { Relations = [refused.Memory] } };
        var quitter = other with { Society = other.Society! with { Office = refused.Office } };
        Assert.True(DiplomaticHistory.Affinity(hurt, quitter) < DiplomaticHistory.Affinity(host, other));
        Assert.True(DiplomaticHistory.Guarantee(.8, hurt, quitter) < DiplomaticHistory.Guarantee(.8, host, other));
        var restored = DiplomaticHistory.Settle(id, [refused.Memory], date.AddMonths(96), null, []);
        Assert.Equal(41, Assert.Single(restored).Trust, 8);
    }

    [Fact]
    public void ForeignOfficeKeepsTheOriginalBasisForAnOfferWhenNewReportsArrive()
    {
        var date = February.Value.Date.AddMonths(8);
        var flows = new DiplomaticFlows();
        flows.Record(new Route("CAN", "FRA", DiplomaticFlows.Food), 100);
        var seller = Delegation("FRA");
        SecurityState Reports(DateOnly on, int stability) => new([], [], Intelligence:
        [
            new IntelligenceService("CAN", 80, on, [])
            {
                Assessments = [new("FRA", on, 90, 10000, 34, stability, "Routine")]
            }
        ]);
        var desk = Meet(date, flows, [Delegation("CAN"), seller], Reports(date.AddDays(-10), 10)).Desk.For("CAN");
        var proposal = Assert.Single(desk.Agenda);
        Assert.Equal(AgreementPerformance.Verified, proposal.Terms!.Safeguard);
        Assert.Equal(10, proposal.Review!.Stability);
        Assert.Equal(date.AddDays(-10), proposal.Review.ObservedOn);
        Assert.Null(desk.Summary()!.Review);
        var next = date.AddMonths(1);
        var later = Meet(next, flows, [Delegation("CAN", proposal), seller], Reports(next, 95)).Desk.For("CAN");
        Assert.Equal(proposal.Review, Assert.Single(later.Agenda).Review);
    }

    [Fact]
    public void ForeignOfficeViewsShowNoPrivateAgreementOrIntelligenceOutsideItsOwnPerspective()
    {
        var date = February.Value.Date;
        var offer = FileFor("USA", DiplomaticFlows.Food) with
        {
            Review = new(date.AddMonths(-2), 80, 42, true, 37, 61, "Economic concerns prompted stricter terms.")
        };
        var buyer = Delegation("CAN", FileFor("FRA", secret: true), offer);
        var seller = Delegation("FRA");
        var other = Delegation("USA");
        var notes = DiplomaticHistory.Settle("CAN", [], date, null, [],
            [new("FRA", new("Repudiation", "Secret", date, -10, 36, Confidential: true))]);
        buyer = buyer with { Society = buyer.Society! with { Relations = notes } };
        var observer = new IntelligenceService(buyer.Id, 80, date, [])
        {
            Assessments =
            [
                new("FRA", date.AddDays(-40), 85, 90001, 33, 75, "Routine"),
                new("USA", date.AddDays(1), 93, 90002, 57, 55, "Routine"),
                new("ITA", date.AddDays(-191), 75, 90003, 30, 82, "Routine")
            ]
        };
        var world = February.Value with
        {
            Countries = [buyer, seller, other],
            Security = new([], [], Intelligence: [observer])
        };
        var run = new RunState(Guid.NewGuid(), Guid.NewGuid(), Scenario.Id, true, world, 1, true, 0);
        JsonElement View(CountryState government) => JsonSerializer.SerializeToElement(
            DiplomaticViews.Perspective(run, government), JsonSerializerOptions.Web);
        JsonElement Public(string id) =>
            JsonSerializer.SerializeToElement(DiplomaticViews.Office(world, id), JsonSerializerOptions.Web);
        Assert.Empty(DiplomaticViews.Summary(buyer.Society!, date));
        Assert.Empty(Public(buyer.Id).GetProperty("contacts").EnumerateArray());
        var forgotten = DiplomaticHistory.Settle("CAN", notes, date.AddYears(30), null, []);
        Assert.Empty(DiplomaticViews.Summary(buyer.Society! with { Relations = forgotten }, date.AddYears(30)));
        Assert.Empty(Public(seller.Id).GetProperty("agenda").EnumerateArray());
        var published = Assert.Single(Public(buyer.Id).GetProperty("agenda").EnumerateArray());
        Assert.Equal("USA", published.GetProperty("partner").GetString());
        Assert.False(published.TryGetProperty("review", out _));
        var internalOffer = Assert.Single(View(buyer).GetProperty("initiatives").EnumerateArray());
        Assert.Equal(42, internalOffer.GetProperty("review").GetProperty("stability").GetInt32());
        Assert.Empty(View(other).GetProperty("initiatives").EnumerateArray());
        Assert.False(Assert.Single(Public(other.Id).GetProperty("agenda").EnumerateArray()).GetProperty("requested").GetBoolean());
        Assert.Single(View(buyer).GetProperty("confidential").EnumerateArray());
        Assert.Single(View(seller).GetProperty("confidential").EnumerateArray());
        Assert.Empty(View(other).GetProperty("confidential").EnumerateArray());
        Assert.Empty(View(other).GetProperty("assessments").EnumerateArray());
        Assert.Single(View(buyer).GetProperty("contacts").EnumerateArray());
        var observation = Assert.Single(View(buyer).GetProperty("assessments").EnumerateArray());
        Assert.Equal(90001, observation.GetProperty("personnel").GetInt32());
        Assert.Equal(72, observation.GetProperty("confidence").GetInt32());
        Assert.False(observation.TryGetProperty("activePersonnel", out _));
        Assert.False(observation.TryGetProperty("bluff", out _));
    }

    [Fact]
    public void ForeignOfficeMemoriesDecayIndependentlyAndSurviveSerialization()
    {
        var date = February.Value.Date;
        List<DiplomaticHistory.Entry> notes =
        [
            new("b", new("Repudiation", "Supplies", date, -16, 72, "one")),
            new("b", new("Aid received", "Relief", date, 8, 18, "two")),
            new("b", new("Future", "Relief", date.AddDays(1), 10, 4)),
            new("a", new("Self", "Relief", date, 10, 4))
        ];
        var memory = DiplomaticHistory.Settle("a", [], date, null, [], notes);
        Assert.Equal(42, Assert.Single(memory).Trust);
        var options = ScenarioLoader.JsonOptions;
        var raw = JsonSerializer.Serialize(memory, options);
        var copy = JsonSerializer.Deserialize<ImmutableArray<DiplomaticMemory>>(raw, options);
        var replay = DiplomaticHistory.Settle("a", copy, date, null, [], notes);
        Assert.Equal(raw, JsonSerializer.Serialize(replay, options));
        var aged = DiplomaticHistory.Settle("a", replay, date.AddMonths(72), null, []);
        Assert.Equal(42.5, Assert.Single(aged).Trust, 8);
        var viaMonth = DiplomaticHistory.Settle("a", DiplomaticHistory.Settle("a", replay, date.AddMonths(18), null, []),
            date.AddMonths(72), null, []);
        Assert.Equal(aged.Single().Trust, viaMonth.Single().Trust);
        Assert.Equal(1, aged.Single().Breaches);
        var many = DiplomaticHistory.Settle("a", aged, date.AddMonths(73), null, [],
            [.. Enumerable.Range(1, 100).Select(i => new DiplomaticHistory.Entry(i.ToString(System.Globalization.CultureInfo.InvariantCulture),
                new("Aid received", "Relief", date.AddMonths(73), 1, 12)))]);
        Assert.Equal(DiplomaticHistory.Partners, many.Length);
        Assert.Contains(many, m => m.Partner == "b");
    }
}
