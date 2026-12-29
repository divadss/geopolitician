using System.Text.Json;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class FoundingTests
{
    private static readonly Lazy<WorldState> NeighbouringStates = new(() =>
    {
        var capital = Prague with { Form = "personal" };
        var rural = capital with { Region = "CZ-20", Name = "Říční údolí", Flag = new("wedge", "F9F4E3", "953E34", "EABE6A") };
        PlayerState Prepare(StateDraft draft, string id)
        {
            var market = Market(Start.Value, draft.Region);
            var route = market.Offer.Routes.First(r => r.Obstacle == null);
            return market.Ratify(market.Quote(draft with { Route = route.Id }, 1), id);
        }
        var world = new WorldEngine(Scenario).ReviewPlayerStates(February.Value with
        {
            PlayerStates = new([Prepare(rural, "PS-B"), Prepare(capital, "PS-A")])
        });
        Assert.All(world.PlayerStates!.States, p => Assert.True(p.InOffice, p.Cancellation));
        return world;
    });

    private static PlayerOrder Treaty(WorldState world, string from, string clause, TreatyReply? talks = null) =>
        new(Guid.NewGuid(), Guid.NewGuid(), from, world.PlayerStates!.Find(from)!.Office!.Leader.Mandate, "treaty",
            from == "PS-A" ? "PS-B" : "PS-A", clause, Confirm: true, Talks: talks);

    private static WorldState Vote(WorldEngine engine, WorldState world, PlayerOrder order)
    {
        var (submitted, received) = engine.Govern(world, order);
        return engine.ReviewPlayerStates(submitted with { Date = received.Review!.Value, Events = [] });
    }

    private static JointProposal OnlyOffer(WorldState world) => Assert.Single(world.PlayerStates!.Proposals ?? []);

    [Fact]
    public void AtlasPublishesReviewDatesForBothSignatoriesAfterRatificationOnly()
    {
        var engine = new WorldEngine(Scenario);
        var world = NeighbouringStates.Value;
        var pending = world with { PlayerStates = new([.. world.PlayerStates!.States.Select(s => s with { Status = "Preparing" })]) };
        Assert.Null(Server.TerritorialViews.RecognitionReviews(Start.Value));
        Assert.Null(Server.TerritorialViews.RecognitionReviews(pending));
        var proposed = Vote(engine, world, Treaty(world, "PS-A", "transit", new(Years: 1)));
        var initial = Server.TerritorialViews.RecognitionReviews(proposed)!;
        Assert.Equal(2, initial.Count);
        Assert.All(initial.Values, review => Assert.Equal(world.Date, review));
        var signed = Vote(engine, proposed, Treaty(proposed, "PS-B", "transit", new(OnlyOffer(proposed).Id, "accept", 1)));
        var updates = Server.TerritorialViews.RecognitionReviews(signed)!;
        Assert.Equal(signed.Date, updates["PS-A"]);
        Assert.Equal(signed.Date, updates["PS-B"]);
        Assert.All(initial.Values, review => Assert.Equal(world.Date, review));
    }

    [Fact]
    public void FreshVotesBindBothOfficesToOneRevisionAndAgreementsOutliveTheirAuthors()
    {
        var engine = new WorldEngine(Scenario);
        var world = NeighbouringStates.Value;
        var proposed = Vote(engine, world, Treaty(world, "PS-A", "transit", new(Years: 5)));
        var first = OnlyOffer(proposed);
        Assert.Equal(5, first.Years);
        Assert.All(proposed.PlayerStates!.States, p => Assert.DoesNotContain(p.Diplomacy!.Treaties, t => t.Partner == first.Other(p.Id)));
        var reply = Treaty(proposed, "PS-B", "transit", new(first.Id, "accept", 5));
        Assert.Throws<InvalidOperationException>(() => engine.Govern(proposed, reply with { Talks = new(first.Id, "accept", 1) }));
        Assert.Throws<InvalidOperationException>(() => engine.Govern(proposed, reply with { StateId = "PS-A", Target = "PS-B" }));
        var revised = Vote(engine, proposed, reply with { Talks = new(first.Id, "counter", 1) });
        var next = OnlyOffer(revised);
        Assert.NotEqual(first.Id, next.Id);
        Assert.Equal("counterReceived", revised.PlayerStates!.Find("PS-A")!.Office!.Minutes
            .Last(m => m.MotionId == first.Id).Result);
        Assert.Equal("PS-B", next.Sender.Country);
        Assert.Equal(2, next.Round);
        Assert.Throws<InvalidOperationException>(() => engine.Govern(revised, reply));
        var stored = JsonSerializer.SerializeToUtf8Bytes(revised.PlayerStates, JsonSerializerOptions.Web);
        var resumed = revised with { PlayerStates = JsonSerializer.Deserialize<FoundingLedger>(stored, JsonSerializerOptions.Web) };
        var accept = Treaty(resumed, "PS-A", "transit", new(next.Id, "accept", 1));
        var signed = Vote(engine, resumed, accept);
        Assert.Null(signed.PlayerStates!.Proposals);
        Assert.Equal("implemented", signed.PlayerStates.Find("PS-A")!.Office!.Minutes.Last(m => m.MotionId == accept.Id).Result);
        Assert.Equal("implemented", signed.PlayerStates.Find("PS-B")!.Office!.Minutes.Last(m => m.MotionId == next.Id).Result);
        Assert.Throws<InvalidOperationException>(() => engine.Govern(signed, accept));
        var changed = Calendar(engine, Dismiss(signed));
        Assert.All(changed.PlayerStates!.States, state =>
        {
            var agreement = Assert.Single(state.Diplomacy!.Treaties, t => t.Kind == "transit" && t.Partner == first.Other(state.Id));
            Assert.Equal(signed.Date.AddYears(1), agreement.Expires);
            Assert.True(state.Diplomacy.Active("transit", agreement.Partner, changed.Date));
            Assert.False(state.Diplomacy.Active("transit", agreement.Partner, agreement.Expires!.Value));
        });
        Assert.Single(signed.Events, e => e.Type == "diplomatic_agreement");
    }

    [Fact]
    public void LapsedOrWithdrawnTextCannotBeEnactedEvenWithAnAnswerAlreadyFiled()
    {
        var engine = new WorldEngine(Scenario);
        var world = NeighbouringStates.Value;
        var offered = Vote(engine, world, Treaty(world, "PS-A", "embassy"));
        var draft = OnlyOffer(offered);
        var sign = Treaty(offered, "PS-B", "embassy", new(draft.Id, "accept"));
        var pending = engine.Govern(offered, sign).World;
        var withdrawal = Treaty(pending, "PS-A", "embassy", new(draft.Id, "withdraw")) with { Target = null, Option = null };
        var pulled = engine.Govern(pending, withdrawal).World;
        Assert.Null(pulled.PlayerStates!.Proposals);
        Assert.DoesNotContain(pulled.PlayerStates.Find("PS-B")!.Office!.Agenda, a => a.Talks?.Offer == draft.Id);
        Assert.Equal("withdrawn", pulled.PlayerStates!.Find("PS-B")!.Office!.Minutes.Last(m => m.MotionId == sign.Id).Result);
        Assert.Throws<InvalidOperationException>(() => engine.Govern(pending, withdrawal with { StateId = "PS-B" }));
        var refused = engine.Govern(offered, sign with { Target = null, Option = null, Talks = new(draft.Id, "decline") }).World;
        Assert.Null(refused.PlayerStates!.Proposals);
        foreach (var closed in new[] { Calendar(engine, Dismiss(pending)), Calendar(engine, offered, 30), Calendar(engine, pulled), refused })
        {
            Assert.Null(closed.PlayerStates!.Proposals);
            Assert.Throws<InvalidOperationException>(() => engine.Govern(closed, sign));
            Assert.All(closed.PlayerStates.States, p => Assert.False(p.Diplomacy!.Active("embassy", draft.Other(p.Id), closed.Date)));
        }
    }

    [Fact]
    public void TwoTreasuriesExchangeOnlyTheRatifiedAdvanceAndTheCreditorDoesNotServiceIt()
    {
        var engine = new WorldEngine(Scenario);
        var world = NeighbouringStates.Value;
        var talks = Vote(engine, world, Treaty(world, "PS-A", "banking"));
        var open = Vote(engine, talks, Treaty(talks, "PS-B", "banking", new(OnlyOffer(talks).Id, "accept")));
        var month = Until(engine, open, world.Date.AddMonths(1));
        var borrower = month.Countries[^1];
        var bank = month.Countries[^2];
        borrower = borrower with
        {
            Budget = borrower.Budget! with { PaymentArrears = 0, BorrowingLimit = 1000, NewBorrowing = 0 },
            PublicAccounts = borrower.PublicAccounts! with { Law = borrower.PublicAccounts.Law with { DebtLimit = borrower.Debt + 2000 } }
        };
        bank = bank with { Budget = bank.Budget! with { Cash = bank.Budget.StabilizationFund + 100000 } };
        month = month with
        {
            Countries = month.Countries.SetItem(month.Countries.Length - 1, borrower)
            .SetItem(month.Countries.Length - 2, bank)
        };
        var requested = Vote(engine, month, Treaty(month, "PS-A", "loan"));
        var full = OnlyOffer(requested);
        var counter = Vote(engine, requested, Treaty(requested, "PS-B", "loan", new(full.Id, "counter", Share: 50)));
        var half = OnlyOffer(counter);
        Assert.Equal(full.AmountUsd / 2, half.AmountUsd, 7);
        Assert.Equal("PS-A", half.Applicant);
        Assert.Equal(bank.Budget.Cash, counter.Countries[^2].Budget!.Cash);
        var accept = Treaty(counter, "PS-A", "loan", new(half.Id, "accept", Share: 50));
        var signed = Vote(engine, counter, accept);
        var loan = Assert.Single(signed.PlayerStates!.States.SelectMany(p => p.Diplomacy!.Treaties), t => t.Credit != null);
        Assert.Equal(half.AmountUsd, loan.AmountUsd);
        Assert.Equal(borrower.Debt + loan.Credit!.Original, signed.Countries[^1].Debt, 7);
        Assert.Equal(bank.Budget.Cash - loan.Credit.Original, signed.Countries[^2].Budget!.Cash, 7);
        Assert.Throws<InvalidOperationException>(() => engine.Govern(signed, accept));
        var broke = counter with
        {
            Countries = counter.Countries.SetItem(counter.Countries.Length - 2,
            bank with { Budget = bank.Budget with { Cash = bank.Budget.StabilizationFund } })
        };
        var failed = Vote(engine, broke, accept);
        Assert.Equal(borrower.Debt, failed.Countries[^1].Debt);
        Assert.Null(failed.PlayerStates!.Proposals);
    }

    [Fact]
    public void RestrictionsRemainUnilateralWithoutBindingTheOtherGovernment()
    {
        var engine = new WorldEngine(Scenario);
        var world = NeighbouringStates.Value;
        var closed = Vote(engine, world, Treaty(world, "PS-B", "embargo"));
        Assert.Null(closed.PlayerStates!.Proposals);
        Assert.True(closed.PlayerStates.Find("PS-B")!.Diplomacy!.Active("embargo", "PS-A", closed.Date));
        Assert.False(closed.PlayerStates.Find("PS-A")!.Diplomacy!.Active("embargo", "PS-B", closed.Date));
        Assert.Null(Vote(engine, closed, Treaty(closed, "PS-A", "transit")).PlayerStates!.Proposals);
    }
}
