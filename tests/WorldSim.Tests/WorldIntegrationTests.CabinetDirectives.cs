using System.Collections.Immutable;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    private static WorldState SeatExecutive(WorldEngine engine, WorldState world, string id)
    {
        var country = world.Countries.First(c => c.Id == id);
        var definition = Scenario.Countries.First(c => c.Id == id);
        var form = GovernmentMarket.Model(world, country, definition)!;
        var order = new SeatOrder(Guid.NewGuid(), Guid.NewGuid(), id, "executive", country.GovernmentTerm, form.Id,
            GovernmentMarket.Party(country, "executive"), 0, 1, "coup", "personal");
        return engine.Appoint(world, new(order, Guid.NewGuid(), world.Date));
    }

    private static WorldState Decide(WorldEngine engine, WorldState world, string id, string action,
        string? option = null, int value = 0, string? target = null)
    {
        var state = world.PlayerStates!.Find(id)!;
        var seat = state.Seats!.Value.Single(s => s.Role == "executive");
        return engine.Govern(world, new(Guid.NewGuid(), Guid.NewGuid(), id, state.Office!.Leader.Mandate, action,
            target, option, value, Confirm: true, Seat: seat.Id)).World;
    }

    [Fact]
    public void CabinetDirectivesReachTheNextActualSettlementAndCanBeReleased()
    {
        var engine = new WorldEngine(Scenario);
        const string id = "CZE";
        var basis = SeatExecutive(engine, February.Value, id);
        static CountryState Country(WorldState w) => w.Countries.Single(c => c.Id == id);
        static DefenseState Army(WorldState w) => w.Security!.Defense.Single(d => d.CountryId == id);
        var service = Army(basis).ServiceSystem == "Conscription" ? "Volunteer" : "Conscription";
        var altered = Decide(engine, basis, id, "tax", value: 40);
        altered = Decide(engine, altered, id, "levy", "company", 45);
        altered = Decide(engine, altered, id, "press", "censorship", 100);
        altered = Decide(engine, altered, id, "border", "entry", 100);
        altered = Decide(engine, altered, id, "rationing", "ration", 100);
        altered = Decide(engine, altered, id, "service", service);
        altered = Decide(engine, altered, id, "recruitment", "intake", 0);
        Assert.Equal(Country(basis), Country(altered));
        Assert.Same(Army(basis), Army(altered));

        var next = basis.Date.AddMonths(1);
        while (basis.Date < next)
        {
            basis = engine.Advance(basis, true);
            altered = engine.Advance(altered, true);
        }
        var original = Country(basis);
        var changed = Country(altered);
        Assert.Equal(.40, changed.IncomeTaxRate, 7);
        Assert.Equal(.45, changed.PublicAccounts!.Law.Taxes.Company, 7);
        var receipts = changed.PublicAccounts.Months[^1].Charges.Revenue;
        var prior = original.PublicAccounts!.Months[^1].Charges.Revenue;
        Assert.True(receipts.Income > prior.Income);
        Assert.True(receipts.Company > prior.Company);
        Assert.Null(changed.Access);
        Assert.True(changed.CivicAccess!.Censorship > (original.CivicAccess?.Censorship ?? 0));
        Assert.True(changed.CivicAccess.Entry > (original.CivicAccess?.Entry ?? 0));
        Assert.True(changed.CivicAccess.Rationing > (original.CivicAccess?.Rationing ?? 0));
        Assert.True(Army(basis).Service!.Recruits > 0);
        Assert.Equal(0, Army(altered).Service!.Recruits);
        Assert.Equal(service, Army(altered).EffectiveService);
        Assert.Equal(Army(basis).ServiceSystem, Army(altered).ServiceSystem);
        Assert.Throws<InvalidOperationException>(() => Decide(engine, altered, id, "service", service));
        Assert.Throws<InvalidOperationException>(() => Decide(engine, altered, id, "recruitment", "intake", 0));
        Assert.Throws<InvalidOperationException>(() => Decide(engine, altered, id, "tax", value: 40));
        Assert.Throws<InvalidOperationException>(() => Decide(engine, altered, id, "levy", "company", 45));
        Assert.Throws<InvalidOperationException>(() => Decide(engine, altered, id, "rationing", "ration", 100));
        var automatic = Decide(engine, altered, id, "service", "automatic");
        automatic = engine.Advance(automatic, true);
        Assert.Null(Army(automatic).Orders?.Service);
        Assert.Throws<InvalidOperationException>(() => Decide(engine, automatic, id, "service", "automatic"));
        Assert.Equal(Army(basis).ServiceSystem, Army(automatic).EffectiveService);
        Assert.Equal(0, Army(automatic).Orders?.Recruitment);
        var retired = WorldEngine.Retire(altered, id, altered.PlayerStates!.Find(id)!.Seats!.Value.Single().Id);
        Assert.Null(Army(retired).Orders);
        Assert.Null(Country(retired).Directives);
        Assert.Equal(changed.IncomeTaxRate, Country(retired).IncomeTaxRate);
    }

    [Fact]
    public void PowerAssistancePaysForEquipmentBeforeItCanReduceDemand()
    {
        const string id = "AUT";
        var engine = new WorldEngine(Scenario);
        var world = SeatExecutive(engine, February.Value, id);
        var country = world.Countries.Single(c => c.Id == id);
        var treasury = country.Budget!;
        // Isolate capacity from financing constraints. The control and the
        // intervention start with exactly the same cash, prices and equipment.
        var cash = treasury.Cash + country.PublicAccounts!.Law.ReferenceOutput / 12;
        world = world with { Countries = world.Countries.Replace(country, country with { Budget = treasury with { Cash = cash } }) };
        var order = Decide(engine, world, id, "emergency", "power", 4);
        var installed = Scenario.Countries.Single(c => c.Id == id).Regions.Select(r => r.Id).ToHashSet();
        IEnumerable<RegionState> Districts(WorldState w) => w.Regions.Where(r => installed.Contains(r.Id));
        var end = world.Date.AddMonths(1);
        order = engine.Advance(order, true);
        var ministry = order.PlayerStates!.Find(id)!.Office!;
        Assert.Equal("power", ministry.Emergency);
        Assert.True(ministry.MonthlyEmergency > 0);
        Assert.All(Districts(order), r => Assert.Equal(0, r.Accounts!.IndustrialEnergySaving));
        while (order.Date < end) order = engine.Advance(order, true);
        while (world.Date < end) world = engine.Advance(world, true);
        var paid = Districts(order).Sum(r => r.Accounts!.EnergyEquipment);
        Assert.InRange(paid, 1e-8, ministry.MonthlyEmergency + 1e-7);
        Assert.All(Districts(world), r => Assert.Equal(0, r.Accounts!.EnergyEquipment));
        foreach (var r in Districts(order))
        {
            var book = r.Accounts!;
            Assert.InRange(book.EnergyEquipment, 0, book.CapitalRenewal + 1e-7);
            Assert.InRange(book.IndustrialEnergySaving, 0, .04);
            if (book.EnergyEquipment <= 0) continue;
            Assert.True(book.IndustrialEnergySaving > 0);
            var uninstalled = r with { Accounts = book with { IndustrialEnergySaving = 0 } };
            var unpaid = RegionalEconomy.CommissionEnergyEquipment(uninstalled, 0);
            Assert.Equal(0, unpaid.Accounts!.EnergyEquipment);
            Assert.Equal(0, unpaid.Accounts.IndustrialEnergySaving);
        }
        var annual = country.PublicAccounts.Law.ReferenceOutput;
        var plan = new FiscalPolicy(.2, 1, 1, new(.05, .06, annual, 0, annual));
        var funded = order.Countries.Single(c => c.Id == id);
        var second = WorldEngine.CabinetBudget(plan, funded, ministry, end);
        Assert.True(second.EnergyEquipmentShare > 0);
        Assert.Equal(0, WorldEngine.CabinetBudget(plan, funded, ministry, end.AddMonths(1)).EnergyEquipmentShare);
    }

    [Fact]
    public void PublicConsentRespondsToImplementedRestrictionsAndFoodScarcity()
    {
        const string id = "CZE";
        var basis = February.Value.Countries.Single(c => c.Id == id);
        var definition = Scenario.Countries.Single(c => c.Id == id);
        var order = basis with { Directives = new(basis.GovernmentTerm, Censorship: 80) };
        Assert.Equal(0, AccessModel.ConsentChange(definition, order));
        var practice = AccessModel.CloseDomestic(order)!;
        var limited = order with { DomesticAccess = practice };
        var first = AccessModel.ConsentChange(definition, limited);
        Assert.True(first < 0);
        Assert.True(AccessModel.ConsentChange(definition, limited with { DomesticAccess = AccessModel.CloseDomestic(limited) }) < first);
        var ordinary = definition with { Access = new(0, 0, 0, 0, 80, 0, 100, 100, 0) };
        Assert.True(AccessModel.ConsentChange(ordinary, limited) > 0);
        Assert.Equal(0, AccessModel.ConsentChange(ordinary, limited with { DomesticAccess = practice with { Censorship = .8 } }));
        var rationing = basis with { DomesticAccess = practice with { Censorship = 0, Rationing = .8 } };
        var development = basis.Development!;
        double Reaction(double shortage) => AccessModel.ConsentChange(definition, rationing with
        {
            Development = development with { Observation = development.Observation with { Shortfall = shortage } }
        });
        Assert.True(Reaction(0) < Reaction(.35));
        Assert.True(Reaction(.35) < 0);
    }

    [Theory]
    [InlineData("AUT")]
    [InlineData("CZE")]
    public void DomesticControlsAreLimitedToTheDecisionAndDisappearAfterRelease(string id)
    {
        var country = February.Value.Countries.Single(c => c.Id == id);
        Assert.Null(country.CivicAccess);
        var order = country with { Directives = new(country.GovernmentTerm, Entry: 80) };
        var first = AccessModel.CloseDomestic(order)!;
        Assert.InRange(first.Entry, .01, .79);
        Assert.Equal(0, first.Exit);
        Assert.Equal(0, first.Censorship);
        Assert.Equal(0, first.Rationing);
        Assert.Equal(1, first.FinancialAccess);
        Assert.True(AccessModel.Permission(null, first, false, 0) < 1);
        Assert.Equal(1, AccessModel.Permission(first, null, false, -80));
        var unrelated = first with { Entry = 0, Censorship = .01, Rationing = .5, Residence = .5 };
        Assert.Equal(1, AccessModel.Permission(null, unrelated, false, -80));
        Assert.True(AccessModel.Permission(unrelated, unrelated, true, 0) < 1);
        Assert.InRange(AccessModel.Permission(null, unrelated with { Entry = .01 }, false, -80), .98, .99);
        Assert.Equal(55, AccessModel.MediaControl(country with { DomesticAccess = first }, 55));
        var light = AccessModel.MediaControl(country with { DomesticAccess = unrelated }, 55);
        var strict = AccessModel.MediaControl(country with { DomesticAccess = unrelated with { Censorship = .9 } }, 55);
        Assert.InRange(light, 55, 55.35);
        Assert.InRange(strict, light + 1, 100);
        var left = country with { DomesticAccess = first };
        var second = AccessModel.CloseDomestic(left)!;
        Assert.True(second.Entry < first.Entry);
        for (var month = 0; month < 40; month++) left = left with { DomesticAccess = AccessModel.CloseDomestic(left) };
        Assert.Null(left.CivicAccess);
        Assert.Null(AccessModel.CloseDomestic(order with { GovernmentTerm = country.GovernmentTerm + 1 }));
    }

    [Theory]
    [InlineData("AUT", "DEU")]
    [InlineData("CZE", "FRA")]
    public void EstablishedGovernmentsKeepTheirRecognitionAndSeatsWithoutASecessionRecord(string id, string partner)
    {
        var world = SeatExecutive(new WorldEngine(Scenario), February.Value, id);
        var player = world.PlayerStates!.Find(id)!;
        var country = world.Countries.Single(c => c.Id == id);
        Assert.Null(world.Constitution?.Order?.Status(id));
        Assert.True(PlayerAuthority.UnitedNationsMember(world, player, Scenario));
        var admission = PlayerAuthority.Powers(world, player, country, Scenario).Single(a => a.Id == "admission");
        Assert.Equal("Stát už je členem OSN.", admission.Obstacle);
        var contacts = player.Diplomacy!.Positions;
        Assert.True(contacts.Count(p => p.Recognition) > 150);
        var position = contacts.Single(p => p.Country == partner);
        Assert.True(position.Recognition);
        Assert.True(position.Embassy);
        Assert.True(position.Settlement);
        var engine = new WorldEngine(Scenario);
        var sanctioned = engine.Advance(Decide(engine, world, id, "treaty", "sanctions", target: partner), true);
        var terms = sanctioned.PlayerStates!.Find(id)!.Diplomacy!;
        var key = BilateralDiplomacy.Key(id, partner);
        Assert.True(terms.Active("sanctions", partner, sanctioned.Date));
        Assert.Contains(key, TransitRoutes.Bilateral(sanctioned, "sanctions")!);
        Assert.False(terms.Positions.Single(p => p.Country == partner).Settlement);
        var restored = engine.Advance(Decide(engine, sanctioned, id, "treaty", "lift", target: partner), true);
        Assert.True(restored.PlayerStates!.Find(id)!.Diplomacy!.Positions.Single(p => p.Country == partner).Settlement);
        Assert.False(TransitRoutes.Bilateral(restored, "sanctions")?.Contains(key) == true);
        var disputed = new PoliticalStatus(id, player.Name, "", "Partial recognition", world.Date,
            null, null, [partner]);
        Assert.True(CivilRelations.Recognizes(world.Countries.Single(c => c.Id == partner), id, disputed));
        Assert.False(CivilRelations.Recognizes(world.Countries.Single(c => c.Id == "ITA"), id, disputed));
        Assert.False(CivilRelations.Recognizes(world.Countries.Single(c => c.Id == "TUR"), "CYP", null));
        var newState = disputed with { Status = "Independent", Predecessor = partner, Recognition = [] };
        Assert.False(CivilRelations.Recognizes(world.Countries.Single(c => c.Id == partner), id, newState));
    }

    [Fact]
    public void CooperationCanInitiateDiplomaticTalksButNeedsSeparateApproval()
    {
        const string id = "CZE";
        var engine = new WorldEngine(Scenario);
        var world = SeatExecutive(engine, February.Value, id);
        var state = world.PlayerStates!.Find(id)!;
        var office = state.Office!;
        var executive = state.Seats!.Value.Single();
        var prepared = state with
        {
            Office = office with
            {
                Goals = [],
                AuditDue = world.Date.AddMonths(3),
                Policy = office.Policy with { Diplomacy = "cooperation", Scope = "routine" }
            }
        };
        world = world with { PlayerStates = new([prepared]), Date = world.Date.AddDays(1) };
        var requested = engine.ReviewPlayerStates(world);
        var petition = requested.PlayerStates!.Find(id)!.Office!.Agenda.Single(m => m.Action == "mission");
        Assert.NotNull(petition.Target);
        var proposed = engine.Govern(requested, new(Guid.NewGuid(), Guid.NewGuid(), id, office.Leader.Mandate,
            "answer", "mission", "accept", Seat: executive.Id)).World;
        var pending = proposed.PlayerStates!.Find(id)!;
        var treaty = pending.Office!.Agenda.Single(m => m.Action == "treaty");
        Assert.Equal("embassy", treaty.Option);
        Assert.Equal(petition.Target, treaty.Target);
        Assert.False(pending.Diplomacy!.Active("embassy", treaty.Target!, proposed.Date));
        var delegated = engine.ReviewPlayerStates(requested with { Date = petition.Review });
        var fallback = delegated.PlayerStates!.Find(id)!.Office!.Agenda.Single(m => m.Action == "treaty");
        Assert.Equal(treaty.Option, fallback.Option);
        Assert.True(fallback.Review > petition.Review);
    }

    [Theory]
    [InlineData("USA")]
    [InlineData("RUS")]
    public void ReadinessFollowsTheStandingDecisionGraduallyInPeacetime(string id)
    {
        var world = February.Value;
        var state = world.Security! with { Disputes = [], WarRelations = null };
        var army = state.Defense.Single(d => d.CountryId == id);
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var ready = army with { Orders = new(1, Alert: 3), Sustainment = null };
        state = state with { Defense = [ready] };
        for (var day = 1; day <= 3; day++)
        {
            state = WarProduction.Open(Scenario, state, world.Date.AddDays(day), events);
            Assert.Equal(day, state.Defense.Single().Sustainment!.Alert);
        }
        state = state with { Defense = [state.Defense.Single() with { Orders = null }] };
        state = WarProduction.Open(Scenario, state, world.Date.AddDays(4), events);
        Assert.Equal(2, state.Defense.Single().Sustainment!.Alert);
        Assert.DoesNotContain(events, e => e.Type == "nuclear_use");
    }
}
