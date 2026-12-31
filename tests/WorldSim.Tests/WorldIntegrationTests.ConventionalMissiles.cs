using System.Collections.Immutable;
using System.Text.Json;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void MissileAccountsReconcileInEveryCountryAndSurviveASave()
    {
        var world = February.Value;
        var forces = world.Security!.Defense;
        Assert.All(forces, f =>
        {
            var book = Assert.IsType<MissileReserve>(f.Conventional);
            Assert.Equal(f.Armaments?.On ?? book.Since, book.On);
            Assert.Equal(MissileLogistics.Kinds, book.Stocks.Select(m => m.Kind).ToArray());
            Assert.All(book.Stocks, m => Assert.True(m.Balances()));
            if (f.Armaments is { } works)
                Assert.Equal(book.Stocks.Sum(m => m.Made), works.History[^1].Missiles);
            else Assert.All(book.Stocks, m => Assert.Equal(0, m.Quantity + m.Made));
        });
        var stores = forces.SelectMany(f => f.Conventional!.Stocks).ToArray();
        foreach (var kind in MissileLogistics.Kinds)
        {
            var bins = stores.Where(s => s.Kind == kind).ToArray();
            Assert.Contains(bins, s => s.Opening > 0);
            Assert.Equal(bins.Sum(s => s.Exported), bins.Sum(s => s.Imported + (s.Incoming?.Quantity ?? 0)));
        }
        var original = forces.Single(f => f.CountryId == "USA").Conventional!;
        var json = JsonSerializer.Serialize(original);
        var loaded = JsonSerializer.Deserialize<MissileReserve>(json)!;
        Assert.Equal(json, JsonSerializer.Serialize(loaded));
        Assert.True(loaded[MissileKind.Cruise].Quantity > 0);
        Assert.Equal(0, forces.Single(f => f.CountryId == "CZE").Conventional![MissileKind.AntiShip].Quantity);
    }

    [Theory]
    [InlineData("JPN")]
    [InlineData("ITA")]
    public void MissileOpeningDoesNotEquipEveryNavyButModernisationCanCreateNewDemand(string id)
    {
        var world = February.Value;
        var force = world.Security!.Defense.Single(d => d.CountryId == id);
        var equipment = Scenario.Security!.EquipmentEstimates![id];
        var book = force.Conventional!;
        Assert.Equal(0, book[MissileKind.Cruise].Opening);
        Assert.Equal(0, book[MissileKind.Ballistic].Opening);
        Assert.Equal(0, MissileLogistics.Needs(force, equipment, world.Date).Cruise);
        var upgraded = force with { Refits = new(world.Date, 10, 10, 10) };
        var needs = MissileLogistics.Needs(upgraded, equipment, world.Date);
        Assert.True(needs.Cruise > 0);
        Assert.True(needs.Ballistic > 0);
        Assert.Equal(0, book[MissileKind.Cruise].Quantity);
        var inactive = upgraded with { ActivePersonnel = 0 };
        Assert.Equal(default, MissileLogistics.Needs(inactive, equipment, world.Date));
    }

    [Theory]
    [InlineData("GBR", MissileKind.Cruise)]
    [InlineData("GRC", MissileKind.Ballistic)]
    public void MissileOwnershipAndTheAbilityToMakeDomesticDesignsAreSeparate(string id, MissileKind kind)
    {
        var world = February.Value;
        var force = world.Security!.Defense.Single(d => d.CountryId == id);
        var equipment = Scenario.Security!.EquipmentEstimates![id];
        var technology = EquipmentTechnology.Opening(id, equipment.TechBaseline);
        Assert.True(force.Conventional![kind].Opening > 0);
        Assert.False(ArmamentFactory.Specialist(force, technology, kind, equipment.Missiles));
        Assert.True(ArmamentFactory.Specialist(force, technology, kind, equipment.Missiles, licensed: true));
        var upgraded = force with { Refits = new(world.Date, 10, 10, 10) };
        Assert.True(ArmamentFactory.Specialist(upgraded, technology, kind, equipment.Missiles));
        var supplier = world.Security!.Defense.Single(d => d.CountryId == "USA");
        var baseline = Scenario.Security!.EquipmentEstimates!["USA"];
        Assert.True(ArmamentFactory.Specialist(supplier, EquipmentTechnology.Opening("USA", baseline.TechBaseline),
            kind, baseline.Missiles));
    }

    [Fact]
    public void MissileMigrationKeepsDepletedStocksFromOlderGames()
    {
        var world = February.Value;
        var force = world.Security!.Defense.Single(d => d.CountryId == "USA") with
        {
            Conventional = null,
            Strikes = new(world.Date, 0, 60, 2),
            AirCampaign = new(world.Date, 0, 0, 0, 60, 3, []) { Precision = 7 }
        };
        var book = MissileLogistics.Open(force, Scenario.Security!.EquipmentEstimates!["USA"], world.Date, migrate: true);
        Assert.Equal(0, book[MissileKind.Cruise].Quantity);
        Assert.Equal(3, book[MissileKind.AntiShip].Quantity);
        Assert.Equal(7, book[MissileKind.AirToGround].Quantity);
        Assert.All(book.Stocks, m => Assert.True(m.Balances()));
    }

    [Theory]
    [InlineData("FRA")]
    [InlineData("USA")]
    public void MissileUseIsOldestFirstAndTimeAloneNeverReloadsAnEmptyShip(string id)
    {
        var world = February.Value;
        var f = world.Security!.Defense.Single(d => d.CountryId == id);
        var reserve = f.Conventional!;
        const MissileKind kind = MissileKind.Cruise;
        var bin = new MissileMagazine(kind, 1, 1, 40, [new(2000, 3, 60), new(2001, 2, 80)]) { Made = 5 };
        var aged = MissileLogistics.Age(bin, reserve.Since, world.Date);
        Assert.Equal(6, aged.Quantity);
        f = f with { Conventional = reserve with { Stocks = reserve.Stocks.SetItem((int)kind, aged) } };
        var partly = StrikeOperations.Spend(f, world.Date, 4, true);
        Assert.Equal(80, partly.Conventional![kind].Grade);
        var empty = MissileLogistics.Spend(partly, kind, 5);
        var spent = empty.Conventional![kind];
        Assert.Equal(6, spent.Used);
        Assert.Equal(3, spent.Shortfall);
        Assert.True(spent.Balances());
        Assert.Equal(0, StrikeOperations.Stock(empty, world.Date.AddMonths(3)).Missiles);
        Assert.Same(reserve[MissileKind.AntiShip], empty.Conventional[MissileKind.AntiShip]);
        var old = MissileLogistics.Age(bin, reserve.Since, reserve.Since.AddYears(MissileLogistics.Life(kind)));
        Assert.Equal(4, old.Expired);
        Assert.Equal(2, old.Quantity);
        Assert.True(old.Balances());
    }

    [Fact]
    public void MissileSuccessionDividesStockWithoutCopyingOrdersOrPastFlows()
    {
        var date = new DateOnly(2002, 1, 1);
        var stock = new MissileMagazine(MissileKind.AirDefense, 12, 8, 35, [new(2000, 7, 62), new(2001, 3, 76)])
        {
            Made = 12,
            Exported = 2,
            Used = 4,
            Incoming = new("FRA", 2, 58, date),
            Order = new("FRA", "plant", "Import", 58, 1, .2)
        };
        var book = new MissileReserve(date, date, [stock]);
        var child = MissileLogistics.Portion(book, .4, true).Stocks[0];
        var parent = MissileLogistics.Portion(book, .4, false).Stocks[0];
        Assert.Equal(stock.Quantity, parent.Quantity + child.Quantity);
        Assert.Equal(0, child.NetTransfers + parent.NetTransfers);
        Assert.True(child.Balances() && parent.Balances());
        Assert.Null(child.Incoming);
        Assert.Null(child.Order);
        Assert.Equal(0, child.Made + child.Used + child.Exported);
        Assert.Same(stock.Incoming, parent.Incoming);
        Assert.Same(stock.Order, parent.Order);
    }

    [Theory]
    [InlineData("Import", false)]
    [InlineData("Import", true)]
    [InlineData("License", false)]
    public void MissileProductionSeparatesDomesticLicencesAndBlockedShipments(string mode, bool embargo)
    {
        var world = February.Value;
        var state = world.Security!;
        var home = state.Defense.Single(f => f.CountryId == "CZE");
        var partner = state.Defense.Single(f => f.CountryId == "USA");
        var producer = mode == "Import" ? partner : home;
        var plant = producer.Armaments!.Lines.Where(l => l.Family == "AirMissiles").MaxBy(l => l.Capacity)!;
        const MissileKind kind = MissileKind.AirToAir;
        var stock = new MissileMagazine(kind, 0, 0, 45, [])
        {
            Order = new("USA", plant.Region, mode, 75, 1, .05)
        };
        var book = home.Conventional!;
        home = home with
        {
            Conventional = book with { Stocks = book.Stocks.SetItem((int)kind, stock) },
            Armaments = home.Armaments! with { Orders = [] },
            Industry = home.Industry! with { Domestic = 10, Deals = [new("USA", "CZE", 10, 4)], Restrictions = [] }
        };
        // Isolate this transaction from the producer's own procurement queue.
        partner = partner with
        {
            Armaments = partner.Armaments! with { Orders = [] },
            Industry = partner.Industry! with { Domestic = 0, Deals = [] }
        };
        ImmutableArray<DefenseState> Tick(ImmutableArray<DefenseState> forces, int month) =>
            new ArmamentFactory(Scenario, world, state, world.Countries.ToDictionary(c => c.Id),
                ArmyFormations.Controllers(state)).Close(forces, world.Date.AddMonths(month));
        var after = Tick([home, partner], 1);
        var buyer = after[0].Conventional![kind];
        Assert.True(buyer.Balances());
        if (mode == "License")
        {
            Assert.Equal(1, buyer.Made);
            Assert.Equal(1, buyer.Licensed);
            Assert.Equal(1, buyer.Quantity);
            Assert.Equal(0, buyer.Imported);
            Assert.Null(buyer.Incoming);
            return;
        }
        Assert.Equal(0, buyer.Quantity);
        Assert.Equal(1, Assert.IsType<MissileShipment>(buyer.Incoming).Quantity);
        Assert.Equal(partner.Conventional![kind].Exported + 1, after[1].Conventional![kind].Exported);
        var account = after[0].Industry! with { Budget = 0, Restrictions = embargo ? [new("USA", "CZE", "Embargo")] : [] };
        after = after.SetItem(0, after[0] with { Industry = account });
        for (int month = 2; month <= 7; month++)
        {
            after = Tick(after, month);
            buyer = after[0].Conventional![kind];
            Assert.True(buyer.Balances());
            Assert.Equal(embargo ? 0 : 1, buyer.Imported);
            Assert.Equal(buyer.Imported, buyer.Quantity);
            Assert.Equal(embargo && month == 7 ? 1 : 0, buyer.LostInTransit);
        }
        Assert.Null(buyer.Incoming);
    }
}
