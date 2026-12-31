using System.Collections.Immutable;
using System.Text.Json;
using WorldSim.Core;
using WorldSim.Data;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed class CustomsTests
{
    private static Scenario Load() => ScenarioLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "scenarios", "00-world.json"));

    private static WorldState Month(WorldEngine engine, WorldState world)
    {
        var date = world.Date.AddMonths(1);
        while (world.Date < date) world = engine.Advance(world, true);
        return world;
    }

    [Fact]
    public void UnionSharesExternalDutiesWhileFreeTradePartnersKeepTheirOwnSchedules()
    {
        var scenario = Load();
        var opening = new WorldEngine(scenario).Create();
        int Id(string name) => Array.FindIndex(opening.Countries.ToArray(), c => c.Id == name);
        var month = new CustomsUnion(scenario).Review(opening, opening.Date.AddMonths(1), ImmutableArray.CreateBuilder<WorldEvent>());
        Assert.Equal(.0315, month.Reports[Id("USA")].Manufactures, 8);
        Assert.Equal(2000, month.Reports[Id("USA")].ManufacturesYear);
        Assert.Null(month.Reports[Id("DJI")].PrimaryYear);
        Assert.Equal(.0342, month.Quote(Id("FRA"), Id("USA")).Rates.Average, 8);
        Assert.Equal(month.Quote(Id("FRA"), Id("USA")), month.Quote(Id("GBR"), Id("USA")));
        Assert.Equal(0, month.Quote(Id("DEU"), Id("FRA")).Rates.Average);
        Assert.Equal(0, month.Primary(Id("CZE"), Id("SVK"), false));
        Assert.Equal(0, month.Primary(Id("DEU"), Id("FRA"), true));
        Assert.Equal("Europe Agreement", month.Quote(Id("CZE"), Id("DEU")).Agreement);
        Assert.Equal(.0452 * .10, month.Quote(Id("CZE"), Id("DEU")).Rates.Average, 8);
        Assert.Equal(.0452, month.Quote(Id("CZE"), Id("USA")).Rates.Average, 8);
        Assert.Equal(0, month.Quote(Id("DEU"), Id("CZE")).Rates.Average);
        Assert.True(month.Primary(Id("DEU"), Id("CZE"), false) > 0);
        // The extra portion follows the origin and cannot reopen an internal border.
        Assert.Equal(0, month.MerchandiseRates(Id("CZE"), Id("SVK"), .15).Average);
        Assert.Equal(.015, month.MerchandiseRates(Id("CZE"), Id("DEU"), .15).Average, 8);
        Assert.Equal(.15, month.MerchandiseRates(Id("CZE"), Id("USA"), .15).Average, 8);
        Assert.Equal(month.Quote(Id("USA"), Id("CHN")).Rates, month.MerchandiseRates(Id("USA"), Id("CHN"), .01));
        var usa = month.Quote(Id("USA"), Id("CAN"));
        var mex = month.Quote(Id("MEX"), Id("CAN"));
        Assert.Equal("NAFTA", usa.Agreement);
        Assert.True(usa.Rates.Vehicles > usa.Rates.Machinery);
        Assert.True(mex.Rates.Average > usa.Rates.Average);
        Assert.True(month.Quote(Id("USA"), Id("CHN")).Rates.Average > usa.Rates.Average);
    }

    [Fact]
    public void OrdinaryQuotesDoNotCaptureRemediesOrTheNextMonthsPolicy()
    {
        var reports = new[] { Row("A", .10), Row("B", .20), Row("C", .30) };
        var preferences = new CustomsUnion.Preference[3, 3];
        var month = new CustomsMonth(reports, preferences, [], []);
        var quote = month.Quote(0, 1);
        Assert.Equal(quote, month.Quote(0, 2));
        month.ApplyRemedy(0, 1, "Compensation");
        Assert.Equal(.08, month.Quote(0, 1).Rates.Machinery, 10);
        Assert.Equal(quote, month.Quote(0, 2));
        Assert.Equal(.18, month.Quote(1, 0).Rates.Machinery, 10);
        var next = new CustomsMonth([reports[0] with { PolicyAdjustment = .05 }, reports[1], reports[2]], preferences, [], []);
        Assert.Equal(.135, next.Quote(0, 1).Rates.Machinery, 10);
        Assert.Equal(quote, month.Quote(0, 2));

        static CustomsReport Row(string authority, double rate) => new(authority, rate, rate, null, null, 0, []);
    }

    [Fact]
    public void RetaliationCanEscalateButNegotiationsRemoveBothDuties()
    {
        var start = new DateOnly(2000, 4, 1);
        var dispute = new TariffDispute("USA", "CHN", "Vehicles", "Metals", "Imposed", 1, .10, 0,
            start, start, "opening", "test");
        var reply = TradeDiplomacy.Advance(dispute, start.AddMonths(3), .8, .9, .1, .1);
        Assert.Equal("Retaliation", reply.Stage);
        Assert.Equal(.10, reply.CounterDuty);
        var conflict = TradeDiplomacy.Advance(reply, start.AddMonths(6), .8, .9, .1, .95);
        Assert.Equal("Escalation", conflict.Stage);
        Assert.True(conflict.Surcharge > dispute.Surcharge);
        var talks = TradeDiplomacy.Advance(conflict, start.AddMonths(9), .2, .2, .9, .05);
        Assert.Equal("Talks", talks.Stage);
        var cease = TradeDiplomacy.Advance(talks, start.AddMonths(12), .2, .2, .9, .05);
        Assert.Equal("Truce", cease.Stage);
        Assert.True(cease.Surcharge < talks.Surcharge);
        var end = TradeDiplomacy.Advance(cease, start.AddMonths(15), .2, .2, .9, .05);
        Assert.Equal("Settled", end.Stage);
        Assert.Equal(0, end.Surcharge + end.CounterDuty);
    }

    [Fact]
    public void DutiesRedirectOrdersAndSettlementIsBalancedAndReplayable()
    {
        var scenario = Load();
        var engine = new WorldEngine(scenario);
        var first = Month(engine, engine.Create());
        var second = Month(engine, first);
        var reports = second.Countries.Select(c => c.EconomyReport!).ToArray();
        Assert.True(reports.Sum(r => r.Customs!.RedirectedUsd) > 0);
        // Delivery friction still limits the shipment after switching to a lower-duty supplier.
        var suppliers = reports.SelectMany(r => r.Suppliers).ToArray();
        Assert.Contains(suppliers, s => s.Quota is > 0 and < 1 && s.RedirectedUsd > 0);
        Assert.All(suppliers.Where(s => s.Quota == 0), s => Assert.Equal(0, s.RedirectedUsd));
        // Food stocks can cover the entire month without any international shipments.
        var month = new CustomsUnion(scenario).Review(first, second.Date, ImmutableArray.CreateBuilder<WorldEvent>());
        var us = scenario.Countries.Single(c => c.Id == "USA");
        var china = scenario.Countries.Single(c => c.Id == "CHN");
        engine.SettlePrimaryDuties(first, null, month, new IndustrialTradeSettlement[first.Regions.Length],
            new double[first.EnergyFlows.Length], 1, new FoodMarketState(2, [
                new(china.Regions[0].Id, us.Regions[0].Id, 20, 10),
                new(us.Regions[0].Id, us.Regions[1].Id, 200, 190)]));
        Assert.Equal(20 * .0513 * 1.45, month.Reports[scenario.Countries.IndexOf(us)].FoodDutyUsd, 7);
        Assert.True(reports.Sum(r => r.Customs!.EnergyDutyUsd) > 0);
        Assert.True(reports.Sum(r => r.Treasury.Receipts.Customs) > 0);
        Assert.True(reports.Sum(r => r.Customs!.OtherDutyUsd) > 0);
        foreach (var (index, r) in reports.Index())
        {
            var customs = r.Customs!;
            var prior = first.Countries[index];
            var quote = first.Currencies.First(x => x.Id == scenario.Countries[index].CurrencyId).UnitsPerDollar;
            var assessed = customs.IndustrialDutyUsd + customs.EnergyDutyUsd + customs.FoodDutyUsd + customs.OtherDutyUsd;
            Assert.InRange(r.Treasury.Receipts.Customs / quote, 0, assessed + 1e-6);
            if (prior.EconomyReport?.External.Other is { } orders && prior.PublicAccounts is { } accounts)
            {
                var baseUsd = orders.Equipment + orders.Inputs + orders.ConsumerGoods;
                if (prior.EconomyReport.Merchandise is { } market)
                {
                    // Individual origin and sector assessments replace the uniform levy.
                    // Services are outside the customs base, and the next month clears it once.
                    Assert.Equal(baseUsd, market.Products.Take(MerchandiseData.Goods).Sum(p => p.Imports), 6);
                    Assert.All(market.Products.Skip(MerchandiseData.Goods), p => Assert.Equal(0, p.Duty));
                    Assert.Equal(market.Products.Sum(p => p.Duty), customs.OtherDutyUsd, 6);
                    Assert.Equal(market.Invoices.Sum(v => v.Duty), customs.OtherDutyUsd, 6);
                }
                else Assert.Equal(baseUsd * accounts.Law.Taxes.ImportLevy, customs.OtherDutyUsd, 6);
            }
            Assert.Equal(r.Suppliers.Sum(s => s.DeliveredUsd * s.Tariff), customs.IndustrialDutyUsd, 7);
            Assert.Equal(.15 * customs.IndustrialDutyUsd, r.Suppliers.Sum(s => s.ExportDiscountUsd), 7);
            Assert.All(r.Suppliers, s => Assert.InRange(s.RedirectedUsd, 0, s.DeliveredUsd + 1e-8));
        }
        var government = first.Countries.Single(c => c.Id == "USA");
        var strong = government with { Society = government.Society! with { Administration = 95 } };
        var weak = government with { Society = government.Society! with { Administration = 10 } };
        Assert.True(MarketDynamics.Collect(100, 0, 0, 10, strong).Customs > MarketDynamics.Collect(100, 0, 0, 10, weak).Customs);
        Assert.Equal(0, MarketDynamics.Collect(0, 0, 0, 10, strong).Customs);
        var hostile = government with
        {
            Politics = government.Politics! with
            { Parties = [.. government.Politics.Parties.Select(p => p with { Program = p.Program with { Openness = 0, Integration = 0 } })] }
        };
        var friendly = hostile with
        {
            Politics = hostile.Politics! with
            { Parties = [.. hostile.Politics.Parties.Select(p => p with { Program = p.Program with { Openness = 100, Integration = 100 } })] }
        };
        Assert.True(TradeDiplomacy.Pressure(hostile) > TradeDiplomacy.Pressure(friendly));

        var usa = first.Countries.IndexOf(government);
        var target = government.EconomyReport!.Suppliers.First(s => s.Agreement == null).Supplier;
        var dispute = new TariffDispute("USA", target, "Machinery", "Vehicles", "Imposed", 1, .4, 0,
            first.Date, first.Date, "decision", "test");
        var shock = first with
        {
            Countries = first.Countries.SetItem(usa, government with
            {
                EconomyReport = government.EconomyReport with { Customs = government.EconomyReport.Customs! with { Disputes = [dispute] } }
            })
        };
        var affected = Month(engine, shock);
        var options = ScenarioLoader.JsonOptions;
        var copy = JsonSerializer.Deserialize<WorldState>(JsonSerializer.Serialize(shock, options), options)!;
        var replay = Month(engine, copy);
        Assert.Equal(JsonSerializer.Serialize(affected.Countries[usa].EconomyReport, options),
            JsonSerializer.Serialize(replay.Countries[usa].EconomyReport, options));
        Assert.NotEqual(second.Countries[usa].Development!.Observation.PriceIndex,
            affected.Countries[usa].Development!.Observation.PriceIndex);
        Assert.Contains(affected.Countries.Single(c => c.Id == target).EconomyReport!.Customs!.Disputes, d => d.EventId == "decision");
        Assert.All(affected.Regions, r => Assert.InRange(Math.Abs(r.Accounts!.StatisticalDiscrepancy), 0,
            1e-7 * Math.Max(1, Math.Abs(r.NominalOutput))));
    }
}
