using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class FoundingTests
{
    private static StateDraft MoneyPlan(string plan) => Prague with
    {
        Charter = Market(Start.Value).Offer.Forms.First(x => x.Model.Id == Prague.Form).Defaults with { Money = plan }
    };

    [Fact]
    public void CurrencyIssueRequiresPaidClosesAndUnfrozenReservesAndConvertsTheBooksOnlyOnce()
    {
        var engine = new WorldEngine(Scenario);
        var (opening, player) = Found(engine, MoneyPlan("own"));
        Assert.Equal("organizing", player.Monetary!.Stage);
        Assert.True(opening.Constitution!.States[^1].Terms!.ExternalMoney);
        var first = Until(engine, opening, opening.Date.AddMonths(3).AddDays(-1));
        var n = first.Countries.Length - 1;
        var borrower = first.Countries[n];
        var report = borrower.EconomyReport!;
        var external = report.External with { ReservesUsd = 100000, FrozenUsd = 100000 };
        var frozen = borrower with { EconomyReport = report with { External = external } };
        var original = first.Currencies.First(c => c.Id == player.Partition!.Currency);
        var blocked = Calendar(engine, first with { Countries = first.Countries.SetItem(n, frozen) });
        var unavailable = blocked.PlayerStates!.States[0].Monetary!;
        Assert.Equal("reserves", unavailable.Stage);
        Assert.Equal(0, unavailable.BackingUsd);
        Assert.Equal(3, unavailable.Settlements);
        Assert.Equal(first.Currencies, blocked.Currencies);
        var funded = borrower with { EconomyReport = report with { External = external with { FrozenUsd = 0 } } };
        var issued = Calendar(engine, first with { Countries = first.Countries.SetItem(n, funded) });
        var transition = issued.PlayerStates!.States[0].Monetary!;
        var unit = issued.Currencies[^1];
        Assert.Equal("issued", transition.Stage);
        Assert.Equal(unit.Id, transition.Code);
        Assert.NotEqual(original.Id, unit.Id);
        Assert.Equal(original.UnitsPerDollar, unit.UnitsPerDollar);
        Assert.Equal(original.PolicyRate, unit.PolicyRate);
        Assert.Equal(funded.Debt, issued.Countries[n].Debt);
        Assert.Equal(funded.Budget!.Cash, issued.Countries[n].Budget!.Cash);
        Assert.Equal(funded.Banking?.Balance, issued.Countries[n].Banking?.Balance);
        Assert.Equal(funded.ForeignPrincipal, issued.Countries[n].ForeignPrincipal);
        Assert.Single(issued.Events, e => e.Type == "state_currency");
        var revised = Scenario.At(issued);
        Assert.Equal(unit.Id, revised.Countries[n].CurrencyId);
        Assert.Equal(unit.Id, revised.At(issued).Countries[n].CurrencyId);
        Assert.Equal(original.Id, Scenario.At(opening).Countries[n].CurrencyId);
        Assert.Equal(original.Id, revised.Countries.First(c => c.Id == player.Parent).CurrencyId);
        var restored = new WorldEngine(Scenario);
        Assert.True(restored.CanRestore(issued));
        Assert.True(restored.CanRestore(blocked));
        var after = Until(restored, issued, issued.Date.AddMonths(1));
        Assert.Equal(first.Currencies.Length + 1, after.Currencies.Length);
        Assert.Equal(unit.Id, after.Currencies[^1].Id);
        Assert.True(double.IsFinite(after.Currencies[^1].UnitsPerDollar) && after.Currencies[^1].UnitsPerDollar > 0);
        Assert.Equal(transition, after.PlayerStates!.States[0].Monetary);
    }

    [Fact]
    public void OriginalCurrencyCannotBeTurnedIntoAUnionWithoutConsent()
    {
        var engine = new WorldEngine(Scenario);
        var (world, player) = Found(engine, MoneyPlan("union"));
        var prior = world.Constitution!.Order!.Status(player.Id)!;
        Assert.Equal(player.Parent, prior.Claimant);
        var current = Calendar(engine, world, world.Date.AddMonths(1).DayNumber - world.Date.DayNumber);
        var state = current.PlayerStates!.States[0];
        Assert.Equal("negotiating", state.Monetary!.Stage);
        Assert.Equal(player.Parent, state.Monetary.Partner);
        Assert.DoesNotContain(state.Diplomacy!.Treaties, t => t.Kind == "currency");
        Assert.True(current.Constitution!.States[^1].Terms!.ExternalMoney);
        Assert.Equal(player.Partition!.Currency, Scenario.At(current).Countries[^1].CurrencyId);

        var order = world.Constitution.Order;
        var parent = world.Countries.First(c => c.Id == player.Parent);
        var key = BilateralDiplomacy.Key(player.Parent, player.Id);
        var consent = world with
        {
            Constitution = world.Constitution with
            {
                Order = order with { Governments = order.Governments.Replace(prior, prior with { Claimant = null }) }
            },
            Security = world.Security! with
            {
                DiplomaticRelations = world.Security.DiplomaticRelations!.SetItem(key, new(80, 80))
            },
            Countries = world.Countries.Replace(parent, parent with { Assembly = null })
        };
        var accepted = Calendar(engine, consent, current.Date.DayNumber - world.Date.DayNumber);
        var member = accepted.PlayerStates!.States[0];
        Assert.Equal("joint", member.Monetary!.Stage);
        Assert.True(member.Diplomacy!.Active("currency", player.Parent, accepted.Date));
        Assert.False(accepted.Constitution!.States[^1].Terms!.ExternalMoney);
        Assert.Equal(current.Currencies, accepted.Currencies);
        Assert.True(engine.CanRestore(accepted));
    }

    [Fact]
    public void SameDayCurrencyIssuesUseTheCurrentMapEvenWhenTheSecondStateGoesFirst()
    {
        static PlayerState Organize(StateDraft draft, string id)
        {
            var market = Market(Start.Value, draft.Region);
            var rules = market.Offer.Forms.First(x => x.Model.Id == draft.Form).Defaults with { Money = "own" };
            return market.Ratify(market.Quote(draft with { Charter = rules }, 1), id);
        }

        var first = Organize(Prague, "PS-ONE");
        var second = Organize(Prague with
        {
            Parent = "AUT",
            Region = "AT-9",
            Name = "Dunajský svaz",
            Flag = new("wedge", "F9F4E3", "953E34", "EABE6A")
        }, "PS-TWO");
        var engine = new WorldEngine(Scenario);
        var opening = engine.ReviewPlayerStates(February.Value with { PlayerStates = new([first, second]) });
        var before = Until(engine, opening, opening.Date.AddMonths(3).AddDays(-1));
        var countries = before.Countries.ToBuilder();
        foreach (var index in new[] { countries.Count - 1, countries.Count - 2 })
        {
            var report = countries[index].EconomyReport!;
            countries[index] = countries[index] with
            {
                EconomyReport = report with { External = report.External with { ReservesUsd = 100000, FrozenUsd = 0 } }
            };
        }
        // The review order is independent of the country's index in the scenario.
        var ledger = before.PlayerStates!;
        var ready = before with
        {
            Countries = countries.ToImmutable(),
            PlayerStates = ledger with { States = [.. ledger.States.Reverse()] }
        };
        var issued = Calendar(engine, ready);
        Assert.Equal(before.Currencies.Length + 2, issued.Currencies.Length);
        Assert.NotEqual(issued.Currencies[^1].Id, issued.Currencies[^2].Id);
        Assert.Equal(issued.Currencies[^2].Id, issued.PlayerStates!.Find(second.Id)!.Monetary!.Code);
        Assert.Equal(issued.Currencies[^1].Id, issued.PlayerStates.Find(first.Id)!.Monetary!.Code);
        var restored = new WorldEngine(Scenario);
        Assert.True(restored.CanRestore(issued));
        var next = issued.Date.AddMonths(1);
        var continued = Until(engine, issued, next);
        var replay = Until(restored, issued, next);
        Assert.Equal(issued.Currencies.Length, continued.Currencies.Length);
        Assert.Equal(replay.Currencies.AsEnumerable(), continued.Currencies.AsEnumerable());
        foreach (var id in new[] { first.Id, second.Id })
            Assert.Equal(restored.Standing(replay, id), engine.Standing(continued, id));
    }

    [Fact]
    public void CurrencyCatalogueReplaysInIssueOrderIndependentlyOfCountryOrder()
    {
        var first = new Independence("PS-A", "A", Flag.Symbol, "CZE", ["CZ-10"], Start.Value.Date)
        {
            Terms = new(.5, null, false)
            {
                Issue = new("XAZ", Scenario.Currencies.Length + 1, Start.Value.Date.AddMonths(5), .03, 35)
            }
        };
        var second = new Independence("PS-B", "B", Flag.Symbol, "USA", ["US-HI"], Start.Value.Date.AddMonths(1))
        {
            Terms = new(.5, null, true)
            {
                Issue = new("XAY", Scenario.Currencies.Length, Start.Value.Date.AddMonths(4), .05, 1)
            }
        };
        var snapshot = Start.Value with { Constitution = new([], [first, second], []) };
        var mapping = Scenario.At(snapshot);
        Assert.Equal("XAY", mapping.Currencies[^2].Id);
        Assert.Equal("XAZ", mapping.Currencies[^1].Id);
        Assert.Equal("XAZ", mapping.Countries[^2].CurrencyId);
        Assert.Equal("XAY", mapping.Countries[^1].CurrencyId);
        Assert.Equal(mapping.Currencies, mapping.At(snapshot).Currencies);
    }
}
