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
        Assert.All(book.Invoices, x => Assert.InRange(x.Amount, 0, .25 * report.External.Other!.Orders!.ApprovedUsd + .00001));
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
