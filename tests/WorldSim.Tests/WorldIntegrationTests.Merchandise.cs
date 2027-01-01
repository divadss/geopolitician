using System.Text.Json;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void MerchandiseOpeningPreservesCompositionAndAllowsEntrants()
    {
        Assert.Equal(193, Scenario.Countries.Count(c => MerchandiseData.Profile(c.Id).Size > 0));
        Assert.True(MerchandiseData.Profile("SAU").Exposure > MerchandiseData.Profile("DEU").Exposure);
        Assert.True(MerchandiseData.Profile("TWN").Exports[10] > MerchandiseData.Profile("UGA").Exports[10]);
        Assert.True(MerchandiseData.Basket("CZE", "DEU").Valid);
        Assert.True(MerchandiseData.Basket("new", "other").Valid);
        foreach (var country in Scenario.Countries)
        {
            var profile = MerchandiseData.Profile(country.Id);
            Assert.Equal(1, profile.Imports.Take(15).Sum(), 9);
            Assert.Equal(1, profile.Exports.Take(15).Sum(), 9);
            var industry = IndustrialAccounts.Survey(country.Id)!;
            Assert.True(industry.Value.Valid && industry.Payroll.Valid);
            Assert.All(industry.Inputs.Values, v => Assert.InRange(v.Imported, 0, 1));
        }
    }

    [Theory]
    [InlineData(0, 0, 60)]
    [InlineData(20, 15, 45)]
    [InlineData(60, 30, 30)]
    public void MerchandiseSharesPortsOnlyBetweenFundedOrders(double budget, double first, double second)
    {
        var limited = new WorldEngine.Reservation();
        var solvent = new WorldEngine.Reservation();
        limited.Request(60);
        solvent.Request(60);
        limited.Allocate(budget);
        solvent.Allocate(60);
        var port = new WorldEngine.Reservation();
        port.Request(limited.Granted(60));
        port.Request(solvent.Granted(60));
        port.Allocate(60);
        Assert.Equal(first, limited.Granted(port.Share) * 60, 10);
        Assert.Equal(second, solvent.Granted(port.Share) * 60, 10);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(4)]
    public void MerchandiseComponentShortagesConstrainGoodsAndLeaveServiceFeesInServices(double fees)
    {
        var complete = WorldEngine.ExportOffer(100, fees, 1);
        var shortfall = WorldEngine.ExportOffer(100, fees, 0);
        Assert.Equal(100 + fees, complete.Total, 10);
        Assert.Equal(18 + fees, complete.Total * complete.Services, 10);
        Assert.Equal(18 + fees, shortfall.Total * shortfall.Services, 10);
        Assert.Equal(82 * .55, shortfall.Total * (1 - shortfall.Services), 10);
        Assert.Equal((0d, 0d), WorldEngine.ExportOffer(0, 0, 1));
        Assert.Equal((3d, 1d), WorldEngine.ExportOffer(0, 3, 0));
    }

    [Fact]
    public void MerchandiseFactoryInputsExcludeSalesAbroadAndSpoilage()
    {
        Assert.Equal(0, WorldEngine.FactoryInputs(100, 0, 60, 25, 30, 5));
        Assert.Equal(25, WorldEngine.FactoryInputs(100, 10, 60, 10, 30, 5));
        Assert.Equal(60, WorldEngine.FactoryInputs(100, 10, 60, 10, 0, 0));
        Assert.Equal(15, WorldEngine.FactoryInputs(15, 10, 60, 10, 0, 0));
        Assert.Equal(5, WorldEngine.FactoryInputs(100, 0, 60, 65, 0, 5, 15));
        Assert.Equal(0, WorldEngine.FactoryInputs(100, 0, 60, 70, 0, 5, 15));
        Assert.Equal(15, WorldEngine.FactoryInputs(100, 0, 60, 25, 30, 5, 15));
        Assert.Equal(345.045, WorldEngine.FactoryInputs(532.055, 345.045, 116.372, 77.84, 55.606, .5), 6);
    }

    [Theory]
    [InlineData("CZE", "DEU")]
    [InlineData("CAN", "USA")]
    public void MerchandiseContractsCannotBeFilledWithOtherProducts(string buyer, string seller)
    {
        const int chips = 10;
        var world = February.Value;
        var engine = new WorldEngine(Scenario);
        var customer = world.Countries.Single(c => c.Id == buyer);
        var supplier = world.Countries.Single(c => c.Id == seller);
        var report = customer.EconomyReport!;
        var book = report.Merchandise!;
        var old = book.Invoices.Single(i => i.Seller == seller);
        Assert.True(old.Amount > 0);
        var lines = new double[MerchandiseData.Count];
        lines[chips] = old.Amount;
        var contract = old with { Goods = [.. lines], Until = world.Date.AddMonths(6) };
        var orders = book with { Invoices = book.Invoices.Replace(old, contract) };
        var signed = customer with { EconomyReport = report with { Merchandise = orders } };
        var buyers = world.Countries.Replace(customer, signed);

        var restricted = Close(1);
        Assert.True(restricted.Amount > 0);
        Assert.Equal(0, restricted.Goods[chips]);
        Assert.Equal(0, restricted.Forward);
        var open = Close(0);
        Assert.True(open.Forward > 0 && open.Forward <= open.Goods[chips]);
        Assert.Equal(contract.Until, open.Until);

        TradeInvoice Close(double gap)
        {
            var state = world with { Countries = buyers.Replace(supplier, supplier with { Exposure = new(TechnologyGap: gap) }) };
            var accounts = world.Countries.Select(_ => new WorldEngine.CrossBorder()).ToArray();
            engine.OtherCommerce(state, accounts, (_, _, _) => { }, null, null);
            return accounts[world.Countries.IndexOf(customer)].Merchandise!.Invoices.Single(i => i.Seller == seller);
        }
    }

    [Theory]
    [InlineData("CZE", "DEU")]
    [InlineData("CAN", "USA")]
    public void MerchandiseSupplierLimitIncludesTariffsAndFreightOnEveryPass(string buyer, string seller)
    {
        var engine = new WorldEngine(Scenario) { TradeTrial = new(TariffFrom: seller, TariffTo: buyer) };
        var world = SeatExecutive(engine, February.Value, buyer);
        var issuer = world.Countries.Single(c => c.Id == buyer);
        var office = world.PlayerStates!.Find(buyer)!.Office!;
        var plan = new CommerceDirective("protect", "Chips", 7, 45, 5, seller, "normal", 0,
            office.Leader.Mandate, issuer.GovernmentTerm);
        var limited = issuer with { CommercePolicy = plan };
        var month = world with { Countries = world.Countries.Replace(issuer, limited) };
        Assert.Same(plan, WorldEngine.ActiveCommerce(limited, month));
        var accounts = world.Countries.Select(_ => new WorldEngine.CrossBorder()).ToArray();
        engine.OtherCommerce(month, accounts, (_, _, _) => { }, null, null);
        var books = accounts[world.Countries.IndexOf(issuer)];
        var cap = books.Other!.Orders!.ApprovedUsd * plan.SupplierLimit / 100;
        var invoices = books.Merchandise!.Invoices;
        var main = invoices.Single(x => x.Seller == seller);
        Assert.True(main.Duty > 0 && main.Freight > 0 && main.Amount > 0 && cap > 0);
        Assert.All(invoices, bill => Assert.InRange(bill.Amount + bill.Freight + bill.Duty, 0, cap + 1e-8));
    }

    [Theory]
    [InlineData("BRA")]
    [InlineData("CZE")]
    public void MerchandiseSupplierChoiceReflectsFreightAndActualDutiesOnce(string id)
    {
        var book = February.Value.Countries.Single(c => c.Id == id).EconomyReport!.Merchandise!;
        var bill = book.Invoices.MaxBy(item => item.Amount)! with
        {
            CurrencyRisk = 0,
            Duty = 7,
            Freight = 3,
            Retaliation = 0,
            Amount = 120,
            Goods = [100, .. Enumerable.Repeat(0d, 14), 20, 0, 0, 0, 0]
        };
        Assert.Equal(1, WorldEngine.DeliveryFriction(null, .1, 0, 1), 10);
        Assert.Equal(1, WorldEngine.DeliveryFriction(bill, .1, 0, 1), 10);
        Assert.Equal(1, WorldEngine.DeliveryFriction(bill with { Retaliation = .03 }, .1, 0, 1), 10);
        Assert.Equal(1, WorldEngine.DeliveryFriction(bill, .1, .07, 1), 10);
        Assert.True(WorldEngine.DeliveryFriction(bill with { Duty = 2 }, .1, 0, 1) < 1);
        Assert.True(WorldEngine.DeliveryFriction(bill with { Freight = 8 }, .1, 0, 1) > 1);
        Assert.True(WorldEngine.DeliveryFriction(bill, .1, .35, 1) > 1);
        Assert.Equal(1, WorldEngine.DeliveryFriction(bill, .1, 0, .8), 10);
        Assert.Equal(1, WorldEngine.DeliveryFriction(bill, .1, .35, 0), 10);
        Assert.Equal(1.05, WorldEngine.DeliveryFriction(bill with { CurrencyRisk = .05 }, .1, .35, 0), 10);
        Assert.Equal(1, WorldEngine.DeliveryFriction(bill with { Goods = [] }, .1, 0, 1), 10);
        Assert.Equal(1.35, WorldEngine.DeliveryFriction(bill with { Amount = 0 }, .1, .35, 1));
    }

    [Fact]
    public void MerchandiseOnlyCountsFreightStillUnfilledAfterRetryAndSubstitution()
    {
        var freight = new WorldEngine.FreightShortfall();
        freight.Deny(4);
        freight.Deny(3);
        freight.NextRound();
        freight.Deny(5);
        Assert.Equal(7, freight.Outstanding(20, 0));
        Assert.Equal(3, freight.Outstanding(20, 17));
        Assert.Equal(0, freight.Outstanding(20, 20));

        var services = new WorldEngine.FreightShortfall();
        Assert.Equal(0, services.Outstanding(100, 0));
    }

    [Fact]
    public void MerchandiseSettlesTheSameInvoicesInReverseOfferOrder()
    {
        var engine = new WorldEngine(Scenario) { TradeTrial = new(ReverseOffers: true) };
        var standard = new WorldEngine(Scenario);
        var opening = engine.Create();
        CheckMonth(opening, February.Value);
        var second = February.Value;
        while (second.Date.Month == 2) second = standard.Advance(second, true);
        Assert.Contains(second.Countries, c => c.EconomyReport!.Merchandise!.Products.Any(p => p.Reexports > 0));
        CheckMonth(February.Value, second);

        void CheckMonth(WorldState input, WorldState expected)
        {
            var reversed = input;
            while (reversed.Date < expected.Date) reversed = engine.Advance(reversed, true);
            var byId = reversed.Countries.ToDictionary(c => c.Id);
            foreach (var country in expected.Countries)
                Compare(country.EconomyReport!, byId[country.Id].EconomyReport!);
        }

        static void Compare(EconomicReport before, EconomicReport after)
        {
            // Absolute tolerance of one cent on values reported in millions.
            Assert.Equal(before.External.ImportsUsd, after.External.ImportsUsd, 1e-8);
            Assert.Equal(before.External.ExportsUsd, after.External.ExportsUsd, 1e-8);
            var invoices = after.Merchandise!.Invoices.ToDictionary(i => i.Seller);
            Assert.Equal(before.Merchandise!.Invoices.Length, invoices.Count);
            Assert.Equal(before.Merchandise.TransportLoss, after.Merchandise.TransportLoss, 1e-8);
            foreach (var (a, b) in before.Merchandise.Products.Zip(after.Merchandise.Products))
            {
                Assert.Equal(a.Origin, b.Origin);
                Assert.Equal(a.ForeignStock, b.ForeignStock, 1e-8);
                Assert.Equal(a.Reexports, b.Reexports, 1e-8);
                Assert.Equal(a.Sold, b.Sold, 1e-8);
            }
            foreach (var bill in before.Merchandise.Invoices)
            {
                var other = invoices[bill.Seller];
                Assert.Equal(bill.Origin, other.Origin);
                Assert.Equal(bill.Mode, other.Mode);
                Assert.Equal(bill.Via, other.Via);
                Assert.Equal(bill.Days, other.Days);
                Assert.Equal(bill.Additional?.Mode, other.Additional?.Mode);
                if (bill.Additional is { } second)
                {
                    Assert.Equal(second.Via, other.Additional!.Via);
                    Assert.Equal(second.Days, other.Additional.Days);
                    Assert.Equal(second.Amount, other.Additional.Amount, 1e-8);
                    Assert.Equal(second.Freight, other.Additional.Freight, 1e-8);
                }
                Assert.Equal(bill.Amount, other.Amount, 1e-8);
                Assert.Equal(bill.Duty, other.Duty, 1e-8);
                Assert.Equal(bill.Freight, other.Freight, 1e-8);
                for (int k = 0; k < bill.Goods.Length; k++)
                    Assert.Equal(bill.Goods[k], other.Goods[k], 1e-8);
            }
        }
    }

    [Fact]
    public void MerchandiseLandedPricesFollowActualInvoicesAndQuantities()
    {
        Assert.Equal(1, WorldEngine.LandedPrice(0, 0, 0, 0, 0));
        Assert.Equal(1, WorldEngine.LandedPrice(50, 0, 0, 0, 0));
        Assert.Equal(1.05, WorldEngine.LandedPrice(60, 40, 42, 2, 1), 12);
        Assert.Equal(1.15, WorldEngine.LandedPrice(0, 20, 20, 1, 2), 12);
        Assert.Equal(.9, WorldEngine.LandedPrice(0, 20, 16, 1, 1), 12);
    }

    [Fact]
    public void MerchandiseConservesMoneyAndGoodsThroughDeliveryAndResale()
    {
        var world = February.Value;
        var engine = new WorldEngine(Scenario);
        var previous = world.Countries.ToDictionary(c => c.Id, c => c.EconomyReport!.Merchandise!);
        while (world.Date.Month == 2) world = engine.Advance(world, true);
        foreach (var country in world.Countries)
        {
            var r = country.EconomyReport!;
            var book = Assert.IsType<MerchandiseAccount>(r.Merchandise);
            var other = r.External.Other!;
            Assert.Equal(20, book.Products.Length);
            Assert.Equal(2, book.History.Length);
            Assert.Equal(other.Purchases, book.Invoices.Sum(v => v.Amount), 6);
            Assert.Equal(other.Purchases, book.Products.Sum(p => p.Imports), 6);
            Assert.Equal(other.Sales, book.Products.Sum(p => p.Exports), 6);
            Assert.InRange(other.Purchases, 0, other.Orders!.ApprovedUsd + .00001);
            var cost = book.Invoices.Sum(v => v.Amount + v.Freight + v.Duty);
            Assert.Equal(cost, other.Orders.MatchedUsd, 6);
            Assert.InRange(cost, 0, other.Orders.ApprovedUsd + .00001);
            Assert.Equal(other.Orders.ApprovedUsd,
                cost + book.Blocked + book.TransportLoss + book.SupplyGap, 6);
            Assert.Equal(book.Regions.Sum(x => x.Delivered), book.Regions.Sum(x => x.Distributed), 7);
            Assert.Equal(book.Duties, book.Invoices.Sum(x => x.Duty), 7);
            foreach (var invoice in book.Invoices)
            {
                Assert.NotEqual(country.Id, invoice.Seller);
                Assert.InRange(invoice.Insured, 0, invoice.Deferred);
                Assert.InRange(invoice.Netted + invoice.Deferred, 0, invoice.Amount + .000001);
                Assert.Equal(invoice.Amount, invoice.Goods.Sum(), 7);
            }
            foreach (var (index, product) in book.Products.Index())
            {
                var old = previous[country.Id].Products[index];
                Assert.Equal(old.Stock, product.Opening, 8);
                Assert.Equal(old.Transit + product.Dispatched, product.Received + product.Transit, 7);
                Assert.Equal(product.Opening + product.Output + product.Received,
                    product.Sold + product.Stock + product.Used + product.Waste, 7);
                Assert.InRange(product.Reexports, 0, old.ForeignStock + 1e-8);
                Assert.InRange(product.ForeignStock, 0, product.Stock);
                Assert.InRange(product.SupplierShare, 0, 1.000001);
                Assert.InRange(product.Concentration, 0, product.SupplierShare + 1e-8);
                if (index >= MerchandiseData.Goods) Assert.Equal(0, product.Transit, 8);
            }
        }
        foreach (var sector in world.Countries.SelectMany(c => c.EconomyReport!.Merchandise!.Products).GroupBy(p => p.Id))
        {
            Assert.Equal(sector.Sum(p => p.Imports), sector.Sum(p => p.Exports), 6);
            Assert.Equal(sector.Sum(p => p.Sold), sector.Sum(p => p.Dispatched), 6);
        }
    }

    [Theory]
    [InlineData("CZE", "quota")]
    [InlineData("JPN", "quota")]
    [InlineData("CZE", "industry")]
    [InlineData("JPN", "industry")]
    public void MerchandiseCabinetPolicyUsesBudgetAndExpiresWithOffice(string id, string instrument)
    {
        var engine = new WorldEngine(Scenario);
        var basis = SeatExecutive(engine, February.Value, id);
        if (instrument == "industry")
        {
            // Exercise a funded order even when the opening treasury used all
            // available cash in January. An unfunded directive pays nothing.
            var issuer = basis.Countries.Single(x => x.Id == id);
            var treasury = issuer.Budget!;
            var funded = treasury with { Cash = treasury.Cash + issuer.PublicAccounts!.Law.ReferenceOutput / 12 };
            basis = basis with { Countries = basis.Countries.Replace(issuer, issuer with { Budget = funded }) };
        }
        var player = basis.PlayerStates!.Find(id)!;
        var mandate = player.Office!.Leader.Mandate;
        var seat = player.Seats!.Value.Single(s => s.Role == "executive").Id;
        WorldState Act(WorldState input, CabinetCommand cmd) => engine.Govern(input,
            new(Guid.NewGuid(), Guid.NewGuid(), id, mandate, "standing", Confirm: true, Seat: seat) { Cabinet = cmd }).World;
        var command = new CabinetCommand("commerce", "Chips", instrument, "secure", Threshold: 25, Priority: 9, Days: 90);
        Assert.Throws<InvalidOperationException>(() => Act(basis, command with { Partner = id }));
        Assert.Throws<InvalidOperationException>(() => Act(basis, command with { Days = 366 }));
        Assert.Throws<InvalidOperationException>(() => Act(basis, command with { Key = "IT" }));
        Assert.Throws<InvalidOperationException>(() => Act(basis, command with { Threshold = 0 }));
        var world = Act(basis, command);
        var c = world.Countries.Single(x => x.Id == id);
        Assert.Equal(90, WorldEngine.ActiveCommerce(c, world)!.Days);
        Assert.Null(WorldEngine.ActiveCommerce(c with { GovernmentTerm = c.GovernmentTerm + 1 }, world));
        Assert.Null(WorldEngine.ActiveCommerce(c, world with { PlayerStates = null }));
        Assert.Throws<InvalidOperationException>(() => Act(world, command));
        while (world.Date.Month == 2) world = engine.Advance(world, true);
        var settled = world.Countries.Single(x => x.Id == id);
        var report = settled.EconomyReport!;
        var book = report.Merchandise!;
        if (instrument == "quota")
            Assert.Equal(0, book.Products.Single(p => p.Id == "Chips").Imports);
        else
        {
            Assert.True(book.Support > 0);
            var ledger = settled.PublicAccounts!;
            var period = ledger.Months[^1];
            Assert.Null(ledger.BeforeTransfer);
            Assert.Equal(settled.Budget!.PublicInvestment, period.Charges.Amount(BudgetChapter.Construction));
            Assert.Equal(settled.Budget.Cash, period.Cash);
            Assert.True(period.MatchesBalance(settled.Budget.Balance));
        }
        Assert.All(book.Invoices, x => Assert.InRange(x.Amount + x.Freight + x.Duty, 0, .25 * report.External.Other!.Orders!.ApprovedUsd + .00001));
        var json = JsonSerializer.Serialize(book);
        Assert.Equal(json, JsonSerializer.Serialize(JsonSerializer.Deserialize<MerchandiseAccount>(json)));
    }

    [Fact]
    public void MerchandiseRestrictionsSurviveNewDisputesAndReopenAfterRelease()
    {
        var world = February.Value;
        var engine = new WorldEngine(Scenario)
        {
            TradeTrial = new(Isolated: "PLW", CutTransit: "UGA",
            Passages: new Dictionary<string, double> { ["Suez"] = 1 })
        };
        static MerchandiseAccount Book(WorldState state, string id) => state.Countries.Single(c => c.Id == id).EconomyReport!.Merchandise!;
        while (world.Date.Month == 2) world = engine.Advance(world, true);
        Assert.Equal(0, Book(world, "PLW").Products.Sum(p => p.Imports + p.Exports));
        Assert.Equal(0, Book(world, "UGA").Products.Take(15).Sum(p => p.Imports));
        Assert.True(Book(world, "UGA").Products.Skip(15).Sum(p => p.Imports) > 0);
        Assert.Equal(1, world.CivilTransport!.Maritime!.Passages.Single(p => p.Id == "Suez").RestrictedShare);
        engine.TradeTrial = null;
        while (world.Date.Month == 3) world = engine.Advance(world, true);
        Assert.True(Book(world, "PLW").Products.Sum(p => p.Imports) > 0);
        Assert.True(Book(world, "UGA").Products.Take(15).Sum(p => p.Imports) > 0);
    }
}
