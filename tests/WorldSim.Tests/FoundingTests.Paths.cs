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
    [InlineData("CRI", "CR-A")]
    [InlineData("AND", "AD-04")]
    public void ARegionWithoutAnOfficerCorpsCannotCreateAMilitaryCouncil(string parent, string region)
    {
        var market = Market(Start.Value, region);
        Assert.Null(market.Offer.Obstacle);
        Assert.NotNull(market.Offer.Forms.Single(f => f.Model.Id == "junta").Obstacle);
        foreach (var route in new[] { "officers", "militaryMandate" })
        {
            Assert.NotNull(market.Offer.Routes.Single(r => r.Id == route).Obstacle);
            Assert.Throws<InvalidOperationException>(() => market.Quote(Prague with
            {
                Parent = parent,
                Region = region,
                Form = "junta",
                Route = route
            }, 1));
        }
    }

    [Fact]
    public void MilitaryCouncilEligibilityIsCheckedAgainAtPayment()
    {
        var world = Start.Value;
        var quote = Market(world).Quote(Prague with { Form = "junta", Route = "officers" }, 1);
        var order = new FoundingOrder(Guid.NewGuid(), Guid.NewGuid(), quote.Draft, quote.Credits,
            quote.Version, quote.Effective, quote.Settlement);
        var security = world.Security!;
        var demobilized = world with
        {
            Security = security with
            {
                Defense = [.. security.Defense.Where(f => f.CountryId != quote.Draft.Parent)]
            }
        };
        Assert.Throws<InvalidOperationException>(() => Market(demobilized).Reserve(order, "PS-NEW"));
        Assert.NotNull(Market(world).Reserve(order, "PS-NEW").PlayerStates!.Find("PS-NEW"));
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

    [Theory]
    [InlineData("BMU")]
    [InlineData("CYM")]
    public void ADependencyCanNegotiateDecolonizationOnlyWhileItHasDependentStatus(string region)
    {
        var world = Start.Value;
        var market = Market(world, region);
        var draft = Prague with { Parent = market.Offer.Parent, Region = region, Route = "decolonization" };
        var quote = market.Quote(draft, 1);
        Assert.DoesNotContain(market.Offer.Routes, r => r.Id == "federation");
        var history = Scenario.History!;
        var titles = history.Territories.ToDictionary();
        titles[region] = titles[region] with { Status = "First-level region" };
        var revised = Scenario with { History = history with { Territories = titles } };
        var regular = new FoundingMarket(revised, world, Prices.Value[region], []);
        Assert.DoesNotContain(regular.Offer.Routes, r => r.Id == "decolonization");
        Assert.All(regular.Offer.Forms, form => Assert.DoesNotContain(form.Paths, p => p.Id == "decolonization"));
        var order = new FoundingOrder(Guid.NewGuid(), Guid.NewGuid(), quote.Draft, quote.Credits, quote.Version,
            quote.Effective, quote.Settlement);
        var rejected = Assert.Throws<InvalidOperationException>(() => regular.Reserve(order, "PS-NEW"));
        Assert.Contains("území", rejected.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AProvincialTreatyDoesNotCreateDependentStatusOrAFederalMandate()
    {
        var province = Market(Start.Value, "ID-KI");
        Assert.Null(province.Offer.Routes.Single(r => r.Id == "treaty").Obstacle);
        Assert.DoesNotContain(province.Offer.Routes, r => r.Id is "federation" or "decolonization");
        var federal = Market(Start.Value, "DE-HH");
        Assert.NotNull(federal.Offer.Routes.Single(r => r.Id == "federation").Obstacle);
        Assert.DoesNotContain(federal.Offer.Routes, r => r.Id == "decolonization");
        var dependency = Market(Start.Value, "PRI");
        Assert.NotNull(dependency.Offer.Routes.Single(r => r.Id == "decolonization").Obstacle);
        Assert.DoesNotContain(dependency.Offer.Routes, r => r.Id == "federation");
    }

    [Theory]
    [InlineData("CZE", "CZ-10", "SVK", "peace")]
    [InlineData("DEU", "DE-HH", "DNK", "federation")]
    public void AReservationCannotRewriteAnAccessionOrFreezeAnInterruptedBallot(
        string parent, string region, string recipient, string route)
    {
        var world = Start.Value;
        var date = world.Date;
        var vote = new TerritorialVote(date, 100000, 0, 0, 45000, 25000, 0);
        var ballot = new StatusBallot(region, parent, "Region", "local", null, date, date,
            "Ratified", null, route == "peace", [], [], vote);
        WorldState WithBallot(StatusBallot item) => world with
        {
            Constitution = new([], [], []) { Order = TerritorialOrder.Empty with { Ballots = [item] } }
        };

        var valid = WithBallot(ballot);
        var quote = Market(valid, region).Quote(Prague with { Parent = parent, Region = region, Route = route }, 1);
        var order = new FoundingOrder(Guid.NewGuid(), Guid.NewGuid(), quote.Draft, quote.Credits,
            quote.Version, quote.Effective, quote.Settlement);
        Assert.Contains(FoundingMarket.Candidates(Scenario, valid, Prices.Value), r => r.Id == region);
        var signed = Market(valid, region).Reserve(order, "PS-NEW");
        var founded = Until(new(Scenario), signed, quote.Effective);
        var enacted = Assert.Single(founded.Constitution!.Order!.Ballots!.Value, b => b.Region == region);
        Assert.Equal(ballot with { Stage = "Enacted", Changed = quote.Effective }, enacted);
        Assert.Equal("Founded", founded.PlayerStates!.States.Single().Status);
        foreach (var other in new[]
        {
            ballot with { Recipient = recipient, PeaceSettlement = false },
            ballot with { Interrupted = date },
            ballot with { Parent = recipient },
            ballot with { Opened = date.AddYears(-4) },
            ballot with { Changed = date.AddDays(1) },
            ballot with { Vote = null },
            ballot with { Vote = vote with { Yes = 10000, No = 5000 } },
            ballot with { Vote = vote with { Yes = 25000, No = 45000 } }
        })
        {
            var changed = TerritorialSettlement.Close(Scenario, WithBallot(other));
            Assert.Equal(other, Assert.Single(changed.Constitution!.Order!.Ballots!.Value));
            var market = Market(changed, region);
            Assert.DoesNotContain(FoundingMarket.Candidates(Scenario, changed, Prices.Value), r => r.Id == region);
            Assert.NotNull(market.Offer.Routes.Single(r => r.Id == route).Obstacle);
            if (other.Recipient != null) Assert.Contains("připojení", market.Offer.Obstacle!, StringComparison.Ordinal);
            Assert.Throws<InvalidOperationException>(() => market.Quote(quote.Draft with { Route = "convention" }, 1));
            Assert.Throws<InvalidOperationException>(() => market.Reserve(order, "PS-NEW"));
        }

        var ordinary = Market(WithBallot(ballot with { PeaceSettlement = false }), region);
        Assert.Throws<InvalidOperationException>(() => ordinary.Quote(quote.Draft with { Route = "peace" }, 1));
        Assert.NotNull(ordinary.Quote(quote.Draft with { Route = "convention" }, 1));
    }

    [Theory]
    [InlineData("CZE", "CZ-10")]
    [InlineData("DEU", "DE-HH")]
    public void InsurgentsNeedControlAndAReplacementAdministrationNeedsLocalRevenue(string parent, string region)
    {
        var world = February.Value;
        var movement = new RegionalMovement("local", parent, region, "Region", .7, .8, .7, .6, .5,
            85, .05, 50, 5, "Insurgency", null, 0, 0, 0);
        FoundingMarket Support(RegionalMovement campaign) => Market(world with
        {
            Constitution = new([], [], []) { Order = TerritorialOrder.Empty with { Movements = [campaign] } }
        }, region);
        var uprising = Prague with { Parent = parent, Region = region, Route = "uprising", Form = "party" };
        Assert.NotNull(Support(movement).Quote(uprising, 1));
        Assert.Throws<InvalidOperationException>(() => Support(movement with { Control = 49 }).Quote(uprising, 1));
        Assert.Throws<InvalidOperationException>(() => Support(movement with { Phase = "Frozen" }).Quote(uprising, 1));

        var home = world.Countries.First(c => c.Id == parent);
        var area = world.Regions.First(r => r.Id == region);
        var crisis = home with
        {
            Institutions = home.Institutions! with { Government = home.Institutions.Government! with { Authority = RegimeState.Collapse } }
        };
        FoundingMarket Authority(CountryState government, double receipts) => Market(world with
        {
            Countries = world.Countries.Replace(home, government),
            Regions = world.Regions.Replace(area, area with { Community = area.Community! with { LocalReceipts = receipts } })
        }, region);
        var collapse = uprising with { Route = "collapse" };
        Assert.NotNull(Authority(crisis, 100).Quote(collapse, 1));
        Assert.Throws<InvalidOperationException>(() => Authority(crisis, 0).Quote(collapse, 1));
        Assert.Throws<InvalidOperationException>(() => Authority(home, 100).Quote(collapse, 1));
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
