using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class FoundingTests
{
    [Fact]
    public void EveryGovernmentHasTwoLocalInitiativesEvenWhenNoSpecialMandateIsAvailable()
    {
        var world = Start.Value;
        var available = FoundingCatalog.Routes.Select(r => r.Id).ToHashSet(StringComparer.Ordinal);
        var all = new HashSet<string>(StringComparer.Ordinal);
        foreach (var form in FoundingCatalog.Forms)
        {
            var transition = FoundingCatalog.ForGovernment(form.Id);
            Assert.NotEmpty(transition.Appointment);
            Assert.Equal(transition.Routes.Length, transition.Routes.Distinct().Count());
            Assert.All(transition.Routes, id => Assert.Contains(id, available));
            all.UnionWith(transition.Routes);
            // No local initiative may fabricate a ballot, a sponsor or army support.
            var domestic = transition.Routes.Except(["vote", "unilateral", "treaty", "federation",
                "buyout", "decolonization", "mediation", "guarantee", "peace", "coup", "uprising", "collapse"]).ToArray();
            Assert.True(domestic.Length >= 2, form.Name);
            var alternatives = FoundingCatalog.Routes.Where(r => domestic.Contains(r.Id)).ToArray();
            Assert.All(alternatives, r => Assert.False(r.Consensual));
            Assert.True(alternatives.Select(r => r.Premium(250)).Distinct().Count() >= 2, form.Name);
            Assert.True(alternatives.Select(r => r.InitialCapital).Distinct().Count() >= 2, form.Name);
        }
        Assert.Equal(available.Order(), all.Order());
        foreach (var (parent, region) in new[] { ("CZE", "CZ-10"), ("DEU", "DE-HH"), ("DEU", "DE-NI"), ("USA", "US-HI") })
        {
            var market = Market(world with { Security = world.Security! with { Defense = [] } }, region);
            var routes = market.Offer.Routes.ToDictionary(r => r.Id, StringComparer.Ordinal);
            Assert.NotNull(routes["coup"].Obstacle);
            if (region == "DE-NI")
                Assert.Null(market.Offer.Forms.Single(f => f.Model.Id == "rotating").Obstacle);
            foreach (var form in market.Offer.Forms.Where(f => f.Obstacle == null))
            {
                var open = form.Paths.Where(p => routes[p.Id].Obstacle == null).ToArray();
                Assert.True(open.Length >= 2, region + " / " + form.Model.Id);
                foreach (var path in open)
                {
                    var quote = market.Quote(Prague with
                    {
                        Parent = parent,
                        Region = region,
                        Form = form.Model.Id,
                        Route = path.Id
                    }, 1);
                    Assert.Equal(path.Risk, quote.Risk);
                    Assert.Equal(routes[path.Id].Premium, quote.RoutePrice);
                    var plan = market.Ratify(quote, "PS-NEW");
                    Assert.Equal(0, plan.Terms.Volunteers);
                    Assert.Equal(form.Appointment, plan.Story!.Appointment);
                }
            }
        }
    }

    [Theory]
    [InlineData("parliament", "coup")]
    [InlineData("president", "officers")]
    [InlineData("personal", "vote")]
    [InlineData("junta", "vote")]
    [InlineData("absolute", "convention")]
    [InlineData("party", "dynasty")]
    [InlineData("clerics", "electors")]
    [InlineData("parliamentCrown", "emergency")]
    public void AnOpenEventCannotBypassTheGovernmentAtQuotationOrReservation(string form, string route)
    {
        var market = Market(Start.Value);
        Assert.Null(market.Offer.Routes.Single(r => r.Id == route).Obstacle);
        var government = market.Offer.Forms.Single(f => f.Model.Id == form);
        Assert.DoesNotContain(government.Paths, p => p.Id == route);
        var draft = Prague with { Form = form, Route = route, Charter = government.Defaults };
        var error = Assert.Throws<InvalidOperationException>(() => market.Quote(draft, 1));
        Assert.Contains("nevede", error.Message, StringComparison.Ordinal);
        var quoted = market.Quote(Prague, 1);
        var rejected = Assert.Throws<InvalidOperationException>(() => market.Reserve(new(Guid.NewGuid(), Guid.NewGuid(),
            draft, quoted.Credits, quoted.Version, quoted.Effective, quoted.Settlement), "PS-INVALID"));
        Assert.Equal(error.Message, rejected.Message);
    }

    [Fact]
    public void FoundingCheckoutRejectsAnEditedRegimeWithoutSpendingOrHoldingTheRegion()
    {
        using var reg = new Registry();
        var account = reg.Account("founder", 25);
        var request = reg.Proposal();
        var changed = request with { Draft = request.Draft with { Form = "personal" } };
        Assert.Throws<InvalidOperationException>(() => reg.Runner.ReserveState(account, changed, []));
        Assert.Empty(reg.Store.Spending(account, 0));
        Assert.Null(reg.Runner.Current.World.PlayerStates);
        Assert.Equal("Preparing", reg.Runner.ReserveState(account, request, []).Status);
    }

    [Fact]
    public void APreviouslySignedCombinationFinishesUnderItsOriginalTerms()
    {
        var old = Prague with { Form = "personal", Route = "vote" };
        var market = Market(Start.Value);
        Assert.Throws<InvalidOperationException>(() => market.Quote(old, 1));
        var accepted = market.Ratify(market.Quote(old with { Route = "movement" }, 1), "PS-LEGACY");
        var legacy = accepted with
        {
            Route = old.Route,
            Story = accepted.Story! with { Appointment = null }
        };
        var engine = new WorldEngine(Scenario);
        var world = engine.ReviewPlayerStates(February.Value with { PlayerStates = new([legacy]) });
        var founder = world.PlayerStates!.States.Single();
        Assert.Equal("Founded", founder.Status);
        Assert.Equal(old.Form, founder.Form);
        Assert.Equal(old.Route, founder.Route);
        Assert.Equal(legacy.Terms, founder.Terms);
        Assert.Null(founder.Story!.Appointment);
        Assert.Same(world, engine.ReviewPlayerStates(world));
    }

    [Theory]
    [InlineData("junta", "militaryMandate")]
    [InlineData("clerics", "synod")]
    [InlineData("councilCrown", "fealty")]
    [InlineData("party", "congress")]
    [InlineData("directory", "civicStrike")]
    public void TheChosenInitiativeGivesThePromisedOfficeButNoFreeMilitaryUnits(string form, string route)
    {
        var (world, player) = Found(new(Scenario), Prague with { Form = form, Route = route });
        var eventType = FoundingCatalog.Routes.Single(r => r.Id == route);
        Assert.Equal(form, player.Office!.Leader.Form);
        Assert.Equal(eventType.InitialCapital + player.Story!.Capital, player.Office.Leader.Capital);
        Assert.Equal(0, player.Partition!.Defectors);
        var notice = world.Events.Single(e => e.Type == "state_founded" && e.CountryId == player.Id);
        Assert.Contains(eventType.Proclamation, notice.Explanation, StringComparison.Ordinal);
        Assert.Contains(player.Story.Appointment!, notice.Explanation, StringComparison.Ordinal);
    }
}
