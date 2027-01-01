using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class FoundingTests
{
    private static SeatOrder Choose(Registry reg, string role, string country = "AUT")
    {
        var current = reg.Runner.Current;
        var offer = GovernmentMarket.Offers(Scenario, current.World, reg.Runner.StateTariff, country).Single();
        var job = offer.Offices.Single(x => x.Role == role);
        return new(Guid.NewGuid(), current.BranchId, country, role, offer.Term, offer.Form, job.Party, job.Credits, 1);
    }

    [Fact]
    public void SeparateAccountsShareOneCabinetButOnlyControlTheirOwnPortfolio()
    {
        using var reg = new Registry();
        reg.Runner.Execute(new(Guid.NewGuid(), "pause", null));
        reg.Runner.Execute(new(Guid.NewGuid(), "month", null));
        reg.Runner.Execute(new(Guid.NewGuid(), "play", null));
        var pm = reg.Account("pm", 1);
        var finance = reg.Account("finance", 1);
        var other = reg.Account("other", 1);
        var head = Choose(reg, "executive");
        reg.Accounts.SetCredits(pm, other, 100, head.Credits, DateTimeOffset.UtcNow);
        var original = reg.Runner.Current.World;
        Assert.Throws<InvalidOperationException>(() => reg.Runner.Appoint(other, head));
        Assert.Null(reg.Store.Career(other));
        Assert.Throws<InvalidOperationException>(() => reg.Runner.Appoint(pm, head with { Credits = 25 }));
        var first = reg.Runner.Appoint(pm, head);
        var job = Choose(reg, "Finance");
        Assert.Equal(5 * Math.Round(head.Credits * .46 / 5, MidpointRounding.AwayFromZero), job.Credits);
        reg.Accounts.SetCredits(finance, other, 100, job.Credits + 1000, DateTimeOffset.UtcNow);
        Assert.Throws<InvalidOperationException>(() => reg.Runner.Appoint(finance, head));
        Assert.Throws<InvalidOperationException>(() => reg.Runner.Appoint(pm, job));
        var minister = reg.Runner.Appoint(finance, job);
        Assert.Equal(minister, reg.Runner.Appoint(finance, job));
        var cabinet = reg.Runner.Current;
        Assert.True(reg.Runner.DirectOrders(cabinet, pm, "AUT").Army);
        Assert.Equal(default, reg.Runner.DirectOrders(cabinet, pm, "CZE"));
        Assert.Equal(default, reg.Runner.DirectOrders(cabinet, finance, "AUT"));
        Assert.Equal(default, reg.Runner.DirectOrders(cabinet, null, "AUT"));
        Assert.Equal(default, reg.Runner.DirectOrders(cabinet with { BranchId = Guid.NewGuid() }, pm, "AUT"));
        var austria = cabinet.World.Countries.Single(c => c.Id == "AUT");
        var newTerm = cabinet.World with
        {
            Countries = cabinet.World.Countries.Replace(austria,
            austria with { GovernmentTerm = austria.GovernmentTerm + 1 })
        };
        Assert.Equal(default, reg.Runner.DirectOrders(cabinet with { World = newTerm }, pm, "AUT"));
        Assert.Equal(1000, reg.Accounts.History(finance)!.Account.Credits);
        Assert.Same(original.Countries[0], reg.Runner.Current.World.Countries[0]);
        Assert.Throws<InvalidOperationException>(() => reg.Runner.ReserveState(finance, reg.Proposal(), []));
        var bill = new PlayerOrder(Guid.NewGuid(), head.Branch, "AUT", 1, "tax", Value: 19, Seat: minister.Seat);
        Assert.Throws<InvalidOperationException>(() => reg.Runner.Govern(finance, bill with { Seat = null }));
        Assert.Throws<InvalidOperationException>(() => reg.Runner.Govern(finance, bill with { Seat = first.Seat }));
        Assert.Throws<InvalidOperationException>(() => reg.Runner.Govern(finance, bill with { Action = "audit", Value = 0 }));
        var filed = reg.Runner.Govern(finance, bill);
        Assert.Equal("clearance", filed.Result);
        Assert.Throws<InvalidOperationException>(() => reg.Runner.Govern(pm, bill with { Seat = first.Seat }));
        var consent = new PlayerOrder(Guid.NewGuid(), head.Branch, "AUT", 1, "clearance",
            bill.Id.ToString(), "approve", Confirm: true, Seat: first.Seat);
        Assert.Throws<InvalidOperationException>(() => reg.Runner.Govern(finance, consent with { Seat = minister.Seat }));
        Assert.Equal("filed", reg.Runner.Govern(pm, consent).Result);
        Assert.Throws<InvalidOperationException>(() => reg.Runner.Govern(pm, consent with { Id = Guid.NewGuid() }));
        reg.Runner.Govern(pm, bill with { Seat = first.Seat, Id = Guid.NewGuid(), Action = "audit", Value = 0 });
        reg.Reopen(true);
        Assert.Equal(filed, reg.Runner.Govern(finance, bill));
        Assert.Equal(2, reg.Runner.Current.World.PlayerStates!.Find("AUT")!.Seats!.Value.Length);
        reg.Runner.Execute(new(Guid.NewGuid(), "pause", null));
        reg.Runner.Execute(new(Guid.NewGuid(), "step", null));
        Assert.NotNull(reg.Runner.Current.World.PlayerStates!.Find("AUT")!.Office!.AuditDue);
        Assert.Throws<InvalidOperationException>(() => reg.Runner.Retire(pm, new(head.Branch, "AUT", minister.Seat.ToString())));
        reg.Runner.Retire(finance, new(head.Branch, "AUT", minister.Seat.ToString()));
        Assert.Single(reg.Runner.Current.World.PlayerStates!.Find("AUT")!.Seats!.Value);
        Assert.Throws<InvalidOperationException>(() => reg.Runner.Govern(finance, bill));
        reg.Reopen();
        Assert.Equal(new DateOnly(2027, 1, 1), reg.Store.Career(finance)!.AvailableOn);
        reg.Runner.Execute(new(Guid.NewGuid(), "play", null));
        var founding = reg.Proposal();
        Assert.Throws<InvalidOperationException>(() => reg.Runner.ReserveState(finance, founding, []));
        reg.CreditDay = reg.CreditDay.AddDays(1);
        reg.Runner.ReserveState(finance, founding, []);
        Assert.Equal("founder", reg.Store.Career(finance)!.Role);
    }

    [Fact]
    public void DefeatedFounderInAnOlderSaveCanFoundAgainOnTheNextRealDay()
    {
        using var reg = new Registry();
        var founder = reg.Account("founder", 50);
        var order = reg.Proposal(Prague with { Form = "personal", Route = "coup" });
        var receipt = reg.Runner.ReserveState(founder, order, []);
        Assert.Equal(default, reg.Runner.DirectOrders(reg.Runner.Current, founder, "CZE"));
        Assert.Equal(default, reg.Runner.DirectOrders(reg.Runner.Current, founder, receipt.StateId));
        reg.Runner.ExecuteAsAdministrator(founder, new(Guid.NewGuid(), "pause", null));
        reg.Runner.Execute(new(Guid.NewGuid(), "month", null));
        reg.Runner.Execute(new(Guid.NewGuid(), "step", null));
        var run = reg.Runner.Current;
        var world = run.World;
        Assert.True(reg.Runner.DirectOrders(run, founder, receipt.StateId).Peace);
        Assert.Equal(default, reg.Runner.DirectOrders(run, founder, "CZE"));
        var security = world.Security!;
        var war = security.Disputes[0];
        var loss = new CapitulationState(receipt.StateId, "Unconditional surrender", world.Date, world.Date, 1, 1);
        var defeated = world with { Security = security with { Disputes = security.Disputes.Replace(war, war with { Surrender = loss }) } };
        reg.Store.Commit(run with { World = defeated }, [], []);
        reg.Reopen(legacyCareers: true);
        var career = reg.Store.Career(founder)!;
        Assert.False(career.Ready);
        Assert.Equal("surrender", career.Reason);
        Assert.Equal(default, reg.Runner.DirectOrders(reg.Runner.Current, founder, receipt.StateId));
        Assert.Equal(default, reg.Runner.DirectOrders(reg.Runner.Current, founder, "AUT"));
        Assert.Null(reg.Runner.Government(founder).Claim);
        Assert.Equal(world.Date, reg.Runner.Current.World.Date);
        Assert.Equal(run.BranchId, reg.Runner.Current.BranchId);
        Assert.Single(reg.Accounts.History(founder)!.Payments);
        reg.Runner.Execute(new(Guid.NewGuid(), "play", null));
        var next = reg.Proposal(Prague with
        {
            Parent = "AUT",
            Region = "AT-9",
            Name = "Dunajská země",
            Flag = Flag with { Second = Flag.Third, Third = Flag.Second }
        });
        Assert.Throws<InvalidOperationException>(() => reg.Runner.ReserveState(founder, next, []));
        reg.CreditDay = reg.CreditDay.AddDays(1);
        var reservation = reg.Runner.ReserveState(founder, next, []);
        reg.Reopen();
        Assert.Equal(reservation.StateId, reg.Runner.Government(founder).Claim!.StateId);
        Assert.True(reg.Runner.Current.World.PlayerStates!.Find(receipt.StateId)!.Retired);
    }

    [Fact]
    public void NewGameReleasesThePreviousCareerWaitButReloadingDoesNot()
    {
        using var reg = new Registry();
        var opening = reg.Runner.Current;
        var founder = reg.Account("founder", 50);
        var receipt = reg.Runner.ReserveState(founder, reg.Proposal(), []);
        reg.Runner.Execute(new(Guid.NewGuid(), "pause", null));
        reg.Runner.Execute(new(Guid.NewGuid(), "month", null));
        reg.Runner.Execute(new(Guid.NewGuid(), "step", null));
        reg.Runner.Retire(founder, new(opening.BranchId, receipt.StateId, receipt.StateId));
        var balance = reg.Accounts.History(founder)!.Account.Credits;

        reg.Reopen();
        Assert.Equal(reg.CreditDay.AddDays(1), reg.Store.Career(founder)!.AvailableOn);
        var fresh = opening with { RunId = Guid.NewGuid(), BranchId = Guid.NewGuid() };
        reg.Store.Commit(fresh, [fresh], [], discardedBranch: opening.BranchId);
        reg.Reopen();

        Assert.Null(reg.Store.Career(founder));
        Assert.Null(reg.Runner.Government(founder).Claim);
        Assert.Equal(balance, reg.Accounts.History(founder)!.Account.Credits);
        var next = reg.Runner.ReserveState(founder, reg.Proposal(), []);
        Assert.Equal("Preparing", next.Status);
        Assert.Equal(fresh.BranchId, reg.Store.Career(founder)!.Branch);
    }

    [Fact]
    public void DefeatedDictatorLosesTheMandateOnlyAfterFullSurrender()
    {
        var engine = new WorldEngine(Scenario);
        var world = Presidential.Value;
        var state = world.PlayerStates!.States[0];
        var war = world.Security!.Disputes[0];
        var loss = new CapitulationState(state.Id, "Unconditional surrender", world.Date, world.Date, 1, 1);
        WorldState Signed(CapitulationState surrender) => engine.ReviewSeats(world with
        {
            Security = world.Security with { Disputes = [war with { Surrender = surrender }] }
        });
        Assert.False(Signed(loss with { SignedOn = null }).PlayerStates!.States[0].Retired);
        Assert.False(Signed(loss with { TerritoryLost = .8 }).PlayerStates!.States[0].Retired);
        var defeated = Signed(loss);
        Assert.True(defeated.PlayerStates!.States[0].Retired);
        Assert.False(defeated.PlayerStates.Protected(state.Id));
        Assert.Throws<InvalidOperationException>(() => engine.Govern(defeated, Submit(defeated, "tax", value: 15)));
        Assert.Same(defeated, engine.ReviewSeats(defeated));
    }

    [Fact]
    public void DefeatedSecessionReturnsOnlyClaimedOriginalTerritoryToTheParent()
    {
        var world = HeldDistrict();
        var map = Scenario.At(world);
        var war = CurrentWar(world);
        var date = world.Date.AddDays(1);
        var constitution = world.Constitution!;
        var title = constitution.Order!.Status("PS-A")!;
        var separation = constitution.States.First(s => s.Id == title.Id);
        var restored = constitution with
        {
            States = constitution.States.Replace(separation, separation with { Parent = "PS-B" }),
            Order = constitution.Order with { Governments = constitution.Order.Governments.Replace(title, title with { Claimant = "PS-B" }) }
        };
        var security = world.Security! with
        {
            Disputes = world.Security.Disputes.Replace(war, war with
            {
                PeaceOn = date,
                Surrender = new(title.Id, "Unconditional surrender", world.Date, date, 1, 1)
            })
        };
        var control = new TerritorialControl(ScenarioIndex.For(map).Owners, map.Security!.Disputes.ToDictionary(d => d.Id));
        var events = System.Collections.Immutable.ImmutableArray.CreateBuilder<WorldEvent>();
        var governments = world.Countries.ToDictionary(c => c.Id);
        var settled = control.Advance(security, date, events, governments, restored);
        Assert.Contains(settled.Occupations ?? [], o => o.RegionId == "CZ-10" && o.CessionOn != null);
        var applied = control.Advance(settled, new DateOnly(date.Year, date.Month, 1).AddMonths(1), events, governments, restored);
        Assert.Equal("PS-B", applied.Administration!.Value.First(a => a.RegionId == "CZ-10").Sovereign);
        var noClaim = control.Advance(security, date, events, governments, restored with { Order = constitution.Order });
        Assert.DoesNotContain(noClaim.Occupations ?? [], o => o.RegionId == "CZ-10" && o.CessionOn != null);
    }

    [Fact]
    public void NewGovernmentEndsAppointmentsAndOneRegionUsesTheOriginalTariff()
    {
        foreach (var country in new[] { "AUT", "CZE" })
        {
            var world = Presidential.Value;
            var live = world.Countries.First(c => c.Id == country);
            var definition = Scenario.Countries.First(c => c.Id == country);
            var gov = live.Institutions?.Government;
            var available = GovernmentMarket.Offers(Scenario, world, Prices.Value, country).ToArray();
            Assert.True(available.Length > 0, $"{country} state {live.Institutions?.HasState} authority {gov?.Authority} " +
                $"government {gov != null} rules {gov?.Charter != null} national {definition.Charter != null} " +
                $"term {live.GovernmentTerm} ministers {live.Politics?.Ministers.Length} lost {world.Constitution?.Order?.Status(country)?.Lost}");
            var offer = Assert.Single(available);
            Assert.Equal(13, offer.Offices.Length);
            Assert.Single(offer.Offices, o => o.Role == GovernmentMarket.President);
            Assert.Equal(offer.Offices.Length, offer.Offices.Select(job => job.Credits).Distinct().Count());
            Assert.Equal(offer.Credits, offer.Offices[0].Credits);
            Assert.All(offer.Offices, job => Assert.Equal(0, job.Credits % 5));
            var job = offer.Offices.Single(o => o.Role == "Education");
            var order = new SeatOrder(Guid.NewGuid(), Guid.NewGuid(), country, job.Role, offer.Term, offer.Form,
                job.Party, job.Credits, 1);
            var engine = new WorldEngine(Scenario);
            var seat = Guid.NewGuid();
            world = engine.Appoint(world, new(order, seat, world.Date));
            var minister = new PlayerOrder(Guid.NewGuid(), order.Branch, country, 1, "budget", "Defence", "Healthcare", 5, Seat: seat);
            Assert.Throws<InvalidOperationException>(() => engine.Govern(world, minister));
            Assert.Throws<InvalidOperationException>(() => engine.Govern(world, minister with { Target = "Education" }));
            Assert.Equal("filed", engine.Govern(world, minister with { Target = "Education", Value = 4 }).Receipt.Result);
            var c = world.Countries.First(x => x.Id == country);
            world = world with { Countries = world.Countries.Replace(c, c with { GovernmentTerm = c.GovernmentTerm + 1 }) };
            Assert.Null(engine.ReviewSeats(world).PlayerStates!.Find(country)!.Seats);
            Assert.Throws<InvalidOperationException>(() => engine.Govern(world, minister with { Target = "Education", Value = 4 }));
        }
        var basis = Prices.Value[Scenario.StatePriceReference!];
        Assert.All(Prices.Value.Values, p => Assert.Equal(p.Credits, StatePrices.National([p], basis)));
    }
}
