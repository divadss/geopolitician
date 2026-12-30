using System.Text.Json;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void RuralDistrictsShareFiniteLandAndReportOneFoodBalance()
    {
        var world = February.Value;
        foreach (var r in world.Regions)
        {
            var d = Assert.IsType<RuralDistrict>(r.RuralLand);
            var land = d.Land;
            Assert.InRange(land.Woods + land.Fields + land.Pasture + land.Built, 0, land.Area + .00001);
            Assert.InRange(land.Young, 0, land.Woods + .000001);
            Assert.InRange(land.Permanent, 0, land.Fields);
            Assert.InRange(land.Protected, 0, land.Woods);
            Assert.InRange(d.Forest.Illegal, 0, d.Forest.Harvest);
            Assert.InRange(d.Farm.StockReserve, 0, r.FoodStock + .000001);
            Assert.InRange(d.Aquaculture + d.Marine, 0, 1.000001);
            if (r.Accounts?.Food is { } food)
                Assert.Equal(food.Harvest, d.Farm.Crops + d.Farm.Animals + d.Farm.Fish, 6);
        }
        var districts = world.Regions.Select(r => r.RuralLand!).ToArray();
        Assert.Contains(districts, d => d.Marine > 0 && d.FishTonnes > 0);
        Assert.Contains(districts, d => d.Marine == 0 && d.FishTonnes > 0);
        Assert.Contains(districts, d => d.Land.Water > 0 && d.Land.Pumping > 0);
        var reports = world.Countries.Select(c => Assert.IsType<RuralReport>(c.Primary)).ToArray();
        Assert.Equal(districts.Sum(d => d.Land.Woods), reports.Sum(a => a.Forest), 3);
        Assert.Equal(districts.Sum(d => d.FishTonnes), reports.Sum(a => a.Catch), 5);
        Assert.Equal(districts.Sum(d => d.Farm.Crops), reports.Sum(a => a.CropOutput), 4);
        Assert.All(reports, a => Assert.Equal(world.Date, Assert.Single(a.History).Date));
        var owners = Scenario.Countries.SelectMany(c => c.Regions.Select(r => (r.Id, Owner: c.Id)))
            .ToDictionary(r => r.Id, r => r.Owner);
        var crossBorder = world.FoodMarket!.Flows.Where(f => owners[f.FromRegionId] != owners[f.ToRegionId]);
        Assert.Equal(crossBorder.Sum(f => f.Delivered), reports.Sum(a => a.FoodExports), 5);
    }

    [Fact]
    public void RuralGoodsCloseAcrossBordersAndResumeAfterSerialization()
    {
        var reports = February.Value.Countries.Select(c => c.Primary!).ToArray();
        foreach (var goods in new[] { reports.Select(a => a.Nitrogen), reports.Select(a => a.Feed), reports.Select(a => a.Timber) })
        {
            var books = goods.ToArray();
            Assert.True(books.Sum(b => b.Imports) > 0);
            Assert.Equal(books.Sum(b => b.Imports), books.Sum(b => b.Exports), 5);
            foreach (var b in books)
            {
                Assert.Equal(b.Opening + b.Produced + b.Imports, b.Exports + b.Closing + b.Used, 5);
                Assert.Equal(b.Imports, b.Deliveries.Sum(d => d.Delivered), 5);
                Assert.InRange(b.Coverage, 0, 1);
            }
        }
        var report = reports.First(a => a.Timber.Imports > 0);
        var json = JsonSerializer.Serialize(report);
        var resumed = JsonSerializer.Deserialize<RuralReport>(json)!;
        Assert.Equal(report.History[^1], resumed.History[^1]);
        Assert.Equal(report.Timber.Deliveries[0], resumed.Timber.Deliveries[0]);
        Assert.False(resumed.CanLicense);
    }

    [Fact]
    public void RuralLicencesNeedAnObservedMarineSeasonAndSettleWithActualOperators()
    {
        var world = February.Value;
        var ids = world.Countries.Index().ToDictionary(p => p.Item.Id, p => p.Index);
        var all = world.Countries.Select(c =>
        {
            var a = c.Primary!;
            return c with { Primary = a with { History = [.. Enumerable.Repeat(a.History[0], 12)] } };
        }).ToArray();
        world = world with { Countries = [.. all] };
        var fees = LicenceIncome.Settle(world, ids)!;
        Assert.Equal(fees.Sum(f => f.InwardUsd), fees.Sum(f => f.OutwardUsd), 7);
        var hosts = all.Index().Where(p => p.Item.PublicAccounts?.Law.Taxes.Concession == null &&
            fees[p.Index].InwardUsd > 0).ToArray();
        Assert.True(hosts.Length >= 2);
        foreach (var (i, c) in hosts)
        {
            Assert.True(c.Primary!.CanLicense);
            all[i] = c with { Primary = c.Primary with { MarineCatch = 0 } };
        }
        var inland = LicenceIncome.Settle(world with { Countries = [.. all] }, ids)!;
        foreach (var (i, _) in hosts) Assert.Equal(0, inland[i].InwardUsd);
    }
}

public sealed partial class FoundingTests
{
    [Fact]
    public void RuralInvestmentDebitsCashOnceAndSurvivesOnlyUntilNextClose()
    {
        var world = Presidential.Value;
        var engine = new WorldEngine(Scenario);
        var c = world.Countries[^1];
        var report = world.Countries.First(x => x.Primary != null).Primary!;
        var budget = c.Budget! with { Cash = 1000000 };
        world = world with { Countries = world.Countries.Replace(c, c with { Budget = budget, Primary = report }) };
        var order = new CabinetCommand("rural", "storage", Amount: 3);
        world = Direct(engine, world, order);
        var revised = world.Countries[^1];
        var grant = Assert.Single(revised.LandPolicy!.Grants);
        Assert.True(grant.Paid > 0);
        Assert.Equal(budget.Cash - grant.Paid, revised.Budget!.Cash, 6);
        Assert.Equal(budget.PublicInvestment + grant.Paid, revised.Budget.PublicInvestment, 6);
        Assert.Throws<InvalidOperationException>(() => Direct(engine, world, order));
        var dismissed = Dismiss(world);
        var inherited = PrimarySector.Active(dismissed, dismissed.Countries[^1])!;
        Assert.Equal(grant, Assert.Single(inherited.Grants));
        Assert.Equal(0, inherited.Mandate);
        var closed = Until(engine, world, new DateOnly(world.Date.Year, world.Date.Month, 1).AddMonths(1));
        Assert.True(closed.Countries[^1].LandPolicy?.Grants.IsDefaultOrEmpty ?? true);
    }

    [Fact]
    public void RuralCabinetInstructionsExpireWithOfficeAndValidateAmounts()
    {
        var world = Presidential.Value;
        var engine = new WorldEngine(Scenario);
        var id = world.Countries.Length - 1;
        var c = world.Countries[id];
        var report = world.Countries.First(x => x.Primary != null).Primary!;
        world = world with { Countries = world.Countries.SetItem(id, c with { Primary = report }) };
        foreach (var (key, value) in new[] { ("reserve", 366), ("logging", 121), ("licences", 25),
            ("foodExport", -1), ("protected", 101), ("seeds", 6), ("emergency", 2) })
            Assert.Throws<InvalidOperationException>(() => Direct(engine, world, new("rural", key, Amount: value)));
        world = Direct(engine, world, new("rural", "reserve", Amount: 90));
        world = Direct(engine, world, new("rural", "foodExport", Amount: 0));
        world = Direct(engine, world, new("rural", "emergency", Amount: 1));
        var active = PrimarySector.Active(world, world.Countries[id]);
        Assert.True(active is { Days: 90, Export: 0, Emergency: true });
        Assert.Equal(active, JsonSerializer.Deserialize<RuralPolicy>(JsonSerializer.Serialize(active)));
        var next = Dismiss(world);
        Assert.Null(PrimarySector.Active(next, next.Countries[id]));
    }
}
