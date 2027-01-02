using System.Collections.Immutable;
using System.Text.Json;
using WorldSim.Core;
using WorldSim.Data;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed class EnergySystemTests
{
    private static Scenario Load() => ScenarioLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "scenarios", "00-world.json"));

    [Fact]
    public void FuelQueueExcludesSubstitutedOrdersAndSharedStockCannotBeHeldTwice()
    {
        var queue = new PowerMarket.FuelQueue();
        Assert.Equal(0, queue.Claim("a", "s", 80, 0, 100));
        Assert.Equal(40, queue.Claim("a", "s", 80, 40, 100));
        Assert.Equal(0, queue.Claim("a", "t", 40, 40, 70));
        Assert.Equal(60, queue.Claim("b", "s", 80, 80, 100));
        Assert.Equal(20, queue.Claim("b", "t", 50, 80, 70));
        Assert.Equal(0, queue.Claim("c", "s", 80, 80, 100));
    }

    [Fact]
    public void FuelPrecautionsRespondToImportDependenceSupplierRiskAndAvailableFinance()
    {
        var fuel = new FuelBook(20, 0, 40, 0, 100, 60, 0, 0, 0, 0, 0, 50, 20, 40);
        var risk = PowerMarket.Precaution(fuel, 1, 1);
        Assert.InRange(risk, 1, 12);
        Assert.True(PowerMarket.Precaution(fuel, .2, 1) < risk);
        Assert.Equal(.5 * risk, PowerMarket.Precaution(fuel, 1, .5), 10);
        Assert.Equal(0, PowerMarket.Precaution(fuel with { Production = 100 }, 1, 1));
        Assert.Equal(0, PowerMarket.Precaution(fuel with { Used = 100, Released = 0 }, 1, 1));
        Assert.Equal(0, PowerMarket.Precaution(fuel, 1, 0));
    }

    [Theory]
    [InlineData("BLZ", "MEX")]
    [InlineData("BWA", "ZAF")]
    [InlineData("TMP", "NEXT")]
    public void OnlyAccessibleFirmPowerCanDeferNewDomesticCapacity(string buyer, string seller)
    {
        var month = new DateOnly(2000, 1, 1);
        var order = new EnergyContract(4, seller, "grid", 24, .3, .78);
        var line = new EnergyLine(4, buyer, seller, .2, 0);
        var wars = new HashSet<string>();
        double Credit(EnergyContract deal, EnergyLine[] lines, double risk = 0) =>
            PowerMarket.FirmCapacity(buyer, [deal], lines, wars, month, 1, risk, false);

        Assert.Equal(.2, Credit(order, [line]), 10);
        Assert.Equal(.1, Credit(order, [line], .125), 10);
        Assert.Equal(.16, PowerMarket.FirmCapacity(buyer, [order], [line], wars, month, 1, .125, false, .06), 10);
        Assert.Equal(.2, PowerMarket.FirmCapacity(buyer, [order], [line], wars, month, 1, .125, false, .2), 10);
        Assert.Equal(0, PowerMarket.FirmCapacity(buyer, [order], [], wars, month, 1, .125, false, .2));
        Assert.Equal(.2, PowerMarket.FirmCapacity(buyer, [order with { Minimum = .1 }, order], [line], wars, month, 1, 0, false), 10);
        Assert.Equal(0, Credit(order, [line], .25));
        Assert.Equal(0, Credit(order, []));
        Assert.Equal(0, Credit(order with { Months = 1 }, [line]));
        Assert.Equal(0, Credit(order with { Minimum = 0 }, [line]));
        Assert.Equal(0, Credit(order with { Carrier = 1 }, [line]));
        Assert.Equal(.48, PowerMarket.FirmCapacity(buyer, [order with { Minimum = 1 }], null, wars, month, 1, 0, true));
        wars.Add(BilateralDiplomacy.Key(buyer, seller));
        Assert.Equal(0, Credit(order, [line]));
        Assert.Equal(0, PowerMarket.FirmCapacity(buyer, [order], null, wars, month, 1, 0, true));
        wars.Clear();
        Assert.Equal(.2, Credit(order, [line]), 10);
    }

    [Fact]
    public void PipelineIntermediariesLoseTheirMarginWhenTheProducerCanDivertItsSurplus()
    {
        Assert.Equal(0, PowerMarket.PipelineRent(42, 8, 0, 0));
        Assert.Equal(0, PowerMarket.PipelineRent(42, 8, 34, 3));
        Assert.Equal(0, PowerMarket.PipelineRent(5, 6, 0, 3));
        var limited = PowerMarket.PipelineRent(42, 8, 6, 3);
        Assert.InRange(limited, .30, .40);
        Assert.True(PowerMarket.PipelineRent(42, 8, 6, 1) < limited);
        Assert.True(PowerMarket.PipelineRent(42, 8, 18, 3) < limited);
        Assert.Equal(limited, PowerMarket.PipelineRent(84, 16, 12, 3), 9);
        Assert.InRange(PowerMarket.PipelineRent(42, 0, 0, 9), 0, .55);
    }

    [Fact]
    public void OpeningBalancesPreserveObservedZeroesAndConvertReportedUnitsToTWh()
    {
        var energy = Load().EnergyOrigins;
        Assert.Equal(106, energy.Values.Count(e => e.FuelSource == "EIA" && !e.EstimatedFuels));
        Assert.Equal("OWID", energy["AGO"].Source);
        Assert.Equal(84858.37848588165 / 3600, energy["AGO"].Use[0], 10);
        Assert.Equal(22235.976116397946 / 3600, energy["AGO"].Use[1], 10);
        Assert.Equal(0, energy["AGO"].Use[2]);
        Assert.Equal(0, energy["PRK"].Use[1]);
        Assert.Equal("EIA + Nautilus", energy["PRK"].FuelSource);
        Assert.Equal(338806 / 3600d, energy["PRK"].Use[2], 10);
        Assert.Equal(336168 / 3600d, energy["PRK"].Extraction[2], 10);
        Assert.Equal((11952 - 9314) / 3600d, energy["PRK"].Use[2] - energy["PRK"].Extraction[2], 10);
        Assert.Equal("EIA", energy["PSX"].Source);
        Assert.Equal(.032, energy["PSX"].Generation[2], 9);
        Assert.Equal(2.263, energy["PSX"].Demand + .28 - energy["PSX"].Generation.Sum(), 9);
        Assert.Equal(.0028, energy["NIU"].Demand);
        Assert.True(energy["SAH"].EstimatedFuels);
        Assert.Equal(.0744 * 25000 / 265456, energy["SAH"].Demand, 12);
        Assert.Equal("AVW", energy["LIE"].Source);
        Assert.Equal(.076585, energy["LIE"].Generation[4], 9);
        Assert.Equal(.220983, energy["LIE"].Demand - energy["LIE"].Generation.Sum(), 9);
        Assert.Equal(.565118, energy["LIE"].Use[0], 9);
        Assert.Equal("OWID", energy["KOS"].Source);
        Assert.Equal(2.89, energy["KOS"].Generation[0], 9);
        Assert.Equal(3.33, energy["KOS"].Demand);
        Assert.Equal(929.688 * 41.868 / 3600, energy["KOS"].Extraction[2], 9);
        Assert.Equal(34.96 + 3.8, energy["SRB"].Demand, 9);
        Assert.Equal(8644.973 * 41.868 / 3600 + (12723 + 1097) / 3600d, energy["SRB"].Use[2], 9);
    }

    [Fact]
    public void SmallGridBalancesKeepPartialCoverageAndFuelEstimatesExplicit()
    {
        var energy = Load().EnergyOrigins;
        Assert.Equal(10, energy.Values.Count(e => e.EstimatedFuels));
        var belize = energy["BLZ"];
        Assert.Equal(.060134, belize.Generation[2], 9);
        Assert.Equal(.067809, belize.Generation[4], 9);
        Assert.Equal(.0185, belize.Generation[7], 9);
        // Net use plus distribution losses, less local supply, equals imports.
        Assert.Equal(.107039, belize.Demand + .234982 * .113 - belize.Generation.Sum(), 9);
        Assert.Equal(.085884, energy["AND"].Generation[4], 9);
        Assert.Equal(.01061, energy["MCO"].Generation[7], 9);
        Assert.Equal(.289031, energy["MCO"].Use[0], 9);
        Assert.Equal(0, energy["SMR"].Generation.Sum());
        Assert.Equal(.184440115, energy["SMR"].Demand, 9);
        Assert.Equal(38560 * .041868 / 3600, energy["SMR"].Use[1], 9);
        Assert.Equal(.076727497, energy["PLW"].Demand, 9);
        Assert.Equal(.961461425, energy["PLW"].Use[0], 9);
        Assert.Equal(.326834674, energy["MHL"].Use[0], 9);
        Assert.Equal(.027987214, energy["TUV"].Use[0], 9);
        Assert.Equal(.526005041, energy["FSM"].Use[0], 9);
        Assert.True(energy["FSM"].EstimatedFuels);
        Assert.Equal("Estimated", energy["TLS"].Source);
        Assert.Equal(.06392, energy["TLS"].Generation[2], 9);
        Assert.Equal("Estimated", energy["VAT"].Source);
        Assert.Equal(0, energy["VAT"].Generation.Sum());
        Assert.True(energy["VAT"].Demand > 0);
    }

    [Fact]
    public void ProvenReservesUseYearEndVolumesAndRetainUnreportedCarriers()
    {
        var energy = Load().EnergyOrigins;
        Assert.Equal(91, energy.Values.Count(e => e.OilReserves.HasValue || e.GasReserves.HasValue));
        Assert.Equal(73, energy.Values.Count(e => e.OilReserves.HasValue));
        Assert.Equal(89, energy.Values.Count(e => e.GasReserves.HasValue));
        Assert.Equal(262784 * 1.7, energy["SAU"].OilReserves);
        Assert.Equal(21765 * 1.7, energy["USA"].OilReserves);
        Assert.Equal(50386.525657, energy["USA"].GasReserves!.Value, 6);
        Assert.Equal(1177.113595, energy["POL"].GasReserves!.Value, 6);
        Assert.Equal(170, energy["POL"].OilReserves);
        Assert.Equal(82620, energy["RUS"].OilReserves);
        Assert.True(energy["RUS"].GasReserves > 450000);
        Assert.Null(energy["SVK"].OilReserves);
        Assert.Null(energy["COD"].GasReserves);
        Assert.Null(energy["VAT"].OilReserves);
        var part = energy["USA"].Portion(.25);
        Assert.Equal(energy["USA"].OilReserves * .25, part.OilReserves);
        Assert.Equal(energy["USA"].GasReserves * .25, part.GasReserves);
    }

    [Fact]
    public void MonthlyClosureConservesCarriersStorageAndShipmentsThroughReload()
    {
        var scenario = Load();
        Assert.Equal(198, scenario.EnergyOrigins.Count);
        Assert.Equal(52.752, scenario.EnergyOrigins["CZE"].Generation[0], 3);
        var engine = new WorldEngine(scenario);
        var world = engine.Create();
        Assert.Null(world.Power);
        while (world.Date < scenario.Start.AddMonths(1)) world = engine.Advance(world, true);
        var first = Assert.IsType<PowerSystem>(world.Power);
        Check(first, null);
        foreach (var (id, origin) in scenario.EnergyOrigins)
        {
            var fuels = first.Countries[id].Fuels;
            if (origin.OilReserves is double oil)
                Assert.Equal(oil + fuels[0].Discovery, fuels[0].Deposit + fuels[0].Production, 6);
            if (origin.GasReserves is double gas)
                Assert.Equal(gas + fuels[1].Discovery, fuels[1].Deposit + fuels[1].Production, 6);
        }
        Assert.True(first.Countries["AGO"].Fuels[1].Demand > 0);
        Assert.Equal(0, first.Countries["PRK"].Fuels[1].Demand);
        Assert.True(first.Countries["LIE"].Plants[4].Output > 0);
        Assert.True(first.Countries["PSX"].Demand > first.Countries["PSX"].Generation);
        Assert.True(first.Countries["KOS"].Fuels[2].Production > 0);
        Assert.True(first.Countries["YEM"].Fuels[1].Deposit > 0);
        Assert.Equal(0, first.Countries["YEM"].Fuels[1].Production);
        Assert.True(first.Countries["SMR"].Imports > 0);
        Assert.True(first.Countries["SMR"].Fuels[1].Demand > 0);
        Assert.True(first.Countries["MCO"].Fuels[1].Demand > 0);
        var vatican = first.Countries["VAT"];
        // Italy is the physical point of entry, even when a foreign producer sells the power.
        Assert.Contains(vatican.Lines!, l => l.A == "ITA" && l.B == "VAT" && l.Carrier == 4 && l.Used > 0);
        Assert.Contains(vatican.Lines!, l => l.A == "ITA" && l.B == "VAT" && l.Carrier == 1 && l.Used > 0);
        var us = first.Countries["USA"];
        Assert.Equal("US-TX", us.Plants[1].Region);
        Assert.Equal("US-IL", us.Plants[3].Region);
        Assert.Equal("US-WA", us.Plants[4].Region);
        Assert.Equal(0, us.Regions.Single(r => r.Region == "US-HI").NetIn);
        var states = us.Regions.Where(r => r.Region.StartsWith("US-", StringComparison.Ordinal));
        var dc = us.Regions.Single(r => r.Region == "US-DC");
        Assert.Equal(10615521d / 318262529, dc.Demand / us.Regions.Single(r => r.Region == "US-TX").Demand, 1e-10);
        Assert.Equal(144374d / (111220965 + 4793914) * us.Plants[2].Output / us.Generation,
            dc.Generation / states.Sum(r => r.Generation), 1e-10);
        var norway = first.Countries["NOR"].Regions.ToDictionary(r => r.Region);
        Assert.Equal(79894d / 1040826, norway["NO-03"].Generation / norway["NO-02"].Generation, 1e-10);
        Assert.Equal(8758d / 6409, norway["NO-03"].Demand / norway["NO-02"].Demand, 1e-10);
        Assert.Equal(0, norway["NO-21"].NetIn);
        var canada = first.Countries["CAN"];
        var provinces = canada.Regions.ToDictionary(r => r.Region);
        Assert.Equal(13, provinces.Count);
        Assert.Equal(20453309d / 14183778, provinces["CA-QC"].Demand / provinces["CA-ON"].Demand, 1e-10);
        var nuclear = canada.Plants[3].Output;
        var hydro = canada.Plants[4].Output;
        var other = canada.Generation - nuclear - hydro;
        // Reserve generation is dispatched separately on each isolated
        // grid. Only the connected share is distributed across provinces.
        var otherBase = 583373353d - 353302367 - 68678620;
        var ontario = hydro * 37851680 / 353302367 + nuclear * 59829405 / 68678620
            + other * (152928031 - 37851680 - 59829405) / otherBase;
        var disconnected = hydro * (298697 + 259449) / 353302367 + other * (252237 + 214432 + 36960) / otherBase;
        var connected = canada.Generation - provinces["CA-YT"].Generation - provinces["CA-NT"].Generation - provinces["CA-NU"].Generation;
        Assert.Equal(ontario * connected / (canada.Generation - disconnected), provinces["CA-ON"].Generation, 1e-10);
        foreach (var territory in new[] { "CA-YT", "CA-NT", "CA-NU" })
            Assert.Equal(0, provinces[territory].NetIn);
        Assert.Contains(canada.Purchases, f => f.Supplier == "USA" && f.Carrier == 4 && f.Volume > 0);
        Assert.Contains(us.Purchases, f => f.Supplier == "CAN" && f.Carrier == 4 && f.Volume > 0);
        Assert.DoesNotContain(first.Countries["BRA"].Purchases, f => f.Supplier == "FRA" && f.Carrier == 4);
        Assert.DoesNotContain(first.Countries["KOR"].Purchases, f => f.Supplier == "RUS" && f.Mode == "pipeline");
        Assert.Equal(0, first.Countries["RUS"].LngSent);
        Assert.Equal(0, first.Countries["FRA"].Regions.Single(r => r.Region == "FR-GF").NetIn);
        Assert.Contains(first.Countries["CZE"].Purchases, f => f.Carrier == 4 && f.Supplier == "SVK");
        Assert.Contains(first.Countries["SVK"].Purchases, f => f.Carrier == 4 && f.Supplier == "CZE");
        Assert.Contains(first.Countries.Values.SelectMany(b => b.Purchases), f => f.Via is { Length: > 1 });
        Assert.True(first.Countries["CHN"].Fuels[0].Imports > 0);
        Assert.Contains(first.Countries["COK"].Purchases, f => f.Carrier == 3 && f.Mode == "freight");
        Assert.Contains(first.Countries["LIE"].Purchases, f => f.Carrier == 3 && f.Via is { Length: 2 });
        Assert.Contains(first.Countries.Values, b => b.AtSea > 0);
        Assert.Contains(first.Countries.Values, b => b.Purchases.Any(f => f.Mode == "pipeline"));
        Assert.Contains(first.Countries.Values, b => b.Purchases.Any(f => f.Mode == "grid"));
        Assert.Contains(first.Countries.Values, b => b.ReliefShare > 0);
        Assert.Contains(first.Countries.Values, b => b.Quota > 0);
        var parent = first.Countries["ESP"];
        var part = new HashSet<string> { parent.Regions[0].Region };
        var child = PowerMarket.Partition(parent, part, true, .14);
        var remaining = PowerMarket.Partition(parent, part, false, .86);
        Assert.Single(child.Regions);
        Assert.Empty(child.History);
        Assert.Equal(parent.Fuels.Sum(f => f.Closing), child.Fuels.Sum(f => f.Closing) + remaining.Fuels.Sum(f => f.Closing), 7);
        Assert.Equal(parent.AtSea, child.AtSea + remaining.AtSea, 7);
        var saved = JsonSerializer.Serialize(first);
        world = world with { Power = JsonSerializer.Deserialize<PowerSystem>(saved) };
        while (world.Date < scenario.Start.AddMonths(2)) world = engine.Advance(world, true);
        var next = Assert.IsType<PowerSystem>(world.Power);
        Check(next, first);
        var february = next.Countries["CAN"].Regions.ToDictionary(r => r.Region);
        Assert.Equal(18313754d / 13010611, february["CA-QC"].Demand / february["CA-ON"].Demand, 1e-10);
        Assert.Equal(next.Countries["CAN"].Demand, february.Values.Sum(r => r.Demand), 9);
        Assert.Equal(saved, JsonSerializer.Serialize(first));
        Assert.Contains(next.Countries.Values, b => b.Purchases.Any(f => f.ContractMonths == 23));
        Assert.Equal(next.Prices[0], world.Commodities!.Markets[0].Price);
    }

    private static void Check(PowerSystem power, PowerSystem? prior)
    {
        var books = power.Countries.Values;
        Assert.Equal(198, books.Count);
        Assert.Equal(0, books.Sum(b => b.Trade!.NetUsd), 6);
        Assert.Equal(books.Sum(b => b.TransitRevenue), books.Sum(b => b.Purchases.Sum(f => f.TransitUsd)), 6);
        var payments = books.SelectMany(b => b.Purchases).ToLookup(f => f.Supplier);
        var legs = new Dictionary<(int, string), double>();
        foreach (var (buyer, book) in power.Countries)
        {
            Assert.Equal(book.Purchases.Sum(f => f.InvoiceUsd), book.Trade!.PurchasesUsd, 7);
            Assert.Equal(payments[buyer].Sum(f => f.InvoiceUsd - f.TransitUsd), book.Trade.SalesUsd, 7);
            Assert.InRange(book.AtSea, 0, book.LngImportCapacity + 1e-8);
            Assert.InRange(book.LngSent, 0, book.LngExportCapacity + 1e-8);
            foreach (var f in book.Purchases)
            {
                Assert.True(f.InvoiceUsd > f.TransitUsd);
                var path = (f.Via ?? []).Append(buyer).ToArray();
                var from = f.Supplier;
                foreach (var next in path)
                {
                    if (f.Mode is "grid" or "pipeline" || f.Mode == "freight" && f.Carrier == 0 && from != f.Supplier &&
                        power.Countries[from].Lines!.Any(l => l.Carrier == 0 && (l.A == next || l.B == next)))
                    {
                        var key = (f.Carrier, BilateralDiplomacy.Key(from, next));
                        legs[key] = legs.GetValueOrDefault(key) + f.Volume;
                    }
                    from = next;
                }
            }
        }
        foreach (var l in books.SelectMany(b => b.Lines!))
        {
            Assert.InRange(l.Used, 0, l.Capacity + 1e-8);
            Assert.Equal(legs.GetValueOrDefault((l.Carrier, BilateralDiplomacy.Key(l.A, l.B))), l.Used, 7);
        }
        for (var k = 0; k < 4; k++)
        {
            var carried = prior?.Countries.Values.Sum(b => b.Fuels[k].InTransit) ?? 0;
            Assert.Equal(books.Sum(b => b.Fuels[k].Exports) + carried,
                books.Sum(b => b.Fuels[k].Imports + b.Fuels[k].InTransit), 6);
        }
        Assert.Equal(books.Sum(b => b.Imports), books.Sum(b => b.Exports), 6);
        foreach (var (id, b) in power.Countries)
        {
            var old = prior?.Countries[id];
            foreach (var (k, f) in b.Fuels.Index())
            {
                Assert.Equal(f.Opening + f.Production + f.Imports - f.Exports, f.Used + f.Closing, 1e-10);
                Assert.InRange(f.Used, 0, f.Demand);
                if (old is null) continue;
                Assert.Equal(old.Fuels[k].Closing, f.Opening);
                if (k < 3) Assert.Equal(old.Fuels[k].Deposit + f.Discovery, f.Deposit + f.Production, 1e-9);
            }
            Assert.Equal(b.Generation + b.Imports + b.Storage.Sum(s => s.Discharge),
                b.Used + b.Lost + b.Spill + b.Exports + b.Storage.Sum(s => s.Charge), 1e-10);
            Assert.Equal(b.Generation, b.Plants.Sum(p => p.Output), 1e-10);
            Assert.Equal(b.Generation, b.Regions.Sum(r => r.Generation), 1e-10);
            Assert.Equal(0, b.Regions.Sum(r => r.NetIn), 7);
            foreach (var s in b.Storage)
            {
                Assert.Equal(s.Opening + s.Charge * s.Efficiency - s.Discharge, s.Closing, 8);
                Assert.InRange(s.Closing, 0, s.Capacity);
            }
            foreach (var flow in b.Purchases)
            {
                Assert.NotEqual(id, flow.Supplier);
                Assert.InRange(flow.Volume, 0, flow.Capacity + 1e-10);
            }
            Assert.InRange(b.AtSea, 0, b.LngCapacity + 1e-10);
            Assert.InRange(b.LngSent, 0, b.LngCapacity + 1e-10);
            Assert.Equal(b.Used + b.Unserved, b.Demand, 1e-10);
            Assert.Equal(b.AtSea, b.Fuels[1].InTransit, 7);
            Assert.InRange(b.Purchases.Where(f => f.Mode == "LNG").Sum(f => f.Volume), 0, b.AtSea + 1e-8);
            for (var k = 0; k < 4; k++)
                Assert.Equal((old?.Fuels[k].InTransit ?? 0) + b.Purchases.Where(f => f.Carrier == k).Sum(f => f.Volume),
                    b.Fuels[k].InTransit + b.Fuels[k].Imports, 7);
            var p = b.History[^1];
            Assert.Equal(p.Price, 1 + p.Fuel + p.Weather + p.Currency + p.Grid + p.Regulation, 8);
            Assert.InRange(b.Poverty, 0, 1);
            Assert.InRange(b.Unserved, 0, b.Demand + 1e-10);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PhysicalMarketStaysBoundedOverFiftyYearsAtFixedIncomesAndPopulation(bool reference)
    {
        var scenario = reference ? WorldTestData.Reference : WorldTestData.Opening;
        var world = new WorldEngine(scenario).Create();
        var market = new PowerMarket(scenario);
        var flows = scenario.EnergyLinks.Select(l => l.MonthlyUnits).ToArray();
        var yards = MaritimeAccounts.Yards(scenario, world);
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var discovery = false;
        var annualGeneration = 0d;
        var borders = new Dictionary<(string, string), double>();
        var newLine = false;
        var projects = new HashSet<(int, string, string)>();
        var expanded = false;
        for (var i = 1; i <= 600; i++)
        {
            var month = scenario.Start.AddMonths(i - 1);
            var ships = new MaritimeTrade(scenario, world, month, yards, _ => 1);
            var power = market.Close(world, month, flows, ships, events);
            if (i <= 12)
            {
                annualGeneration += power.Countries.Values.Sum(b => b.Generation);
                foreach (var (buyer, country) in power.Countries)
                    foreach (var flow in country.Purchases.Where(p => p.Carrier == 4))
                    {
                        var from = flow.Supplier;
                        foreach (var to in (flow.Via ?? []).Append(buyer))
                        {
                            borders[(from, to)] = borders.GetValueOrDefault((from, to)) + flow.Volume;
                            from = to;
                        }
                    }
                Assert.Equal(0, power.Countries["RUS"].LngSent);
                Assert.DoesNotContain(power.Countries["DEU"].Lines!, l => l.A == "RUS" && l.B == "DEU" && l.Capacity > 0);
            }
            if (reference)
                newLine |= power.Countries["DEU"].Lines!.Any(l => l.A == "RUS" && l.B == "DEU" && l.Capacity > 0);
            else if (!newLine)
                foreach (var (owner, book) in power.Countries)
                    foreach (var line in book.Lines!)
                    {
                        if (line.A != owner) continue;
                        var key = (line.Carrier, line.A, line.B);
                        if (line.PendingCapacity > 0)
                        {
                            Assert.True(i > 12);
                            Assert.Equal(0, line.Capacity);
                            projects.Add(key);
                        }
                        if (line.Capacity > 0 && projects.Contains(key))
                        {
                            Assert.Equal(0, line.ConstructionMonths);
                            newLine = true;
                        }
                    }
            expanded |= power.Countries.Values.Any(b => b.Lines!.Any(l => l.Added > 0));
            if (i == 12) Assert.InRange(annualGeneration / scenario.EnergyOrigins.Values.Sum(b => b.Generation.Sum()), .95, 1.05);
            discovery |= power.Countries.Values.Any(b => b.Fuels.Any(f => f.Discovery > 0));
            if (i is 1 or 60 or 120 or 300 or 600)
            {
                Check(power, world.Power);
                var books = power.Countries.Values;
                var ratio = books.Sum(b => b.Used) / books.Sum(b => b.Demand);
                Assert.InRange(ratio, .9, 1);
                Assert.All(power.Prices, x => Assert.InRange(x, .45, 3.5));
                Assert.All(books, b => Assert.InRange(b.History.Length, 1, 60));
            }
            world = world with { Power = power, CivilTransport = new([], [], ships.Finish()) };
        }
        Assert.Equal(4.266, borders[("CZE", "SVK")], 6);
        Assert.Equal(1.272, borders[("SVK", "CZE")], 6);
        Assert.Equal(2.004, borders[("DEU", "POL")], 6);
        Assert.Equal(.689, borders[("POL", "DEU")], 6);
        Assert.True(newLine);
        Assert.True(expanded);
        Assert.True(discovery);
        Assert.Contains(events, e => e.Type == "EnergyAccident");
        Assert.Contains(world.Power!.Countries.Values, b => b.Plants[6].Capacity > 0);
    }
}
