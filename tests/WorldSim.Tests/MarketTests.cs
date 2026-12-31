using System.Collections.Immutable;
using System.Text.Json;
using WorldSim.Core;
using WorldSim.Data;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed class MarketTests
{
    private static Scenario Load() => ScenarioLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "scenarios", "00-world.json"));
    private static WorldState Month(WorldEngine engine, WorldState world)
    {
        var date = world.Date.AddMonths(1);
        while (world.Date < date) world = engine.Advance(world, true);
        return world;
    }

    [Fact]
    public void OpeningCycleChangesDemandWithoutCompoundingBeyondTheOpeningWindow()
    {
        var baseline = new OpeningDemandCalibration(.6, .2, .03, .17);
        var recovery = baseline with { OpeningCycle = .07 };
        Assert.Equal(1, RegionalEconomy.OpeningPotential(recovery, 0));
        Assert.Equal(Math.Pow(1.03, 5), RegionalEconomy.OpeningPotential(baseline, 60), 10);
        Assert.True(RegionalEconomy.OpeningPotential(recovery, 12) > RegionalEconomy.OpeningPotential(baseline, 12));
        Assert.True(RegionalEconomy.OpeningPotential(baseline with { OpeningCycle = -.05 }, 12)
            < RegionalEconomy.OpeningPotential(baseline, 12));
        Assert.Equal(RegionalEconomy.OpeningPotential(recovery, 60), RegionalEconomy.OpeningPotential(recovery, 120));
    }

    [Fact]
    public void AShortBoomWithoutInvestmentDoesNotCreateNewOilCapacity()
    {
        var scenario = Load();
        var expansion = scenario.Countries.Single(c => c.Id == "GNQ").OpeningDemand!;
        Assert.True(expansion.OilExpansion > 0);
        Assert.Equal(1, RegionalEconomy.ExtractionMultiplier(expansion, expansion.OpeningOilTwh));
        Assert.True(RegionalEconomy.ExtractionMultiplier(expansion, expansion.OpeningOilTwh * 2) > 1);
        Assert.Equal(1, RegionalEconomy.ExtractionMultiplier(expansion with { OilExpansion = 0 }, 10000));
        Assert.Equal(1, RegionalEconomy.ExtractionMultiplier(expansion with { OpeningOilTwh = 0 }, 10000));
        Close(scenario.EnergyOrigins["GNQ"].Extraction[0] / 12, expansion.OpeningOilTwh);
        Close(0, scenario.Countries.Single(c => c.Id == "IRQ").OpeningDemand!.OilExpansion);
        Assert.All(scenario.Countries.Where(c => c.OpeningDemand?.OilExpansion > 0), c =>
            Assert.True(scenario.EnergyOrigins[c.Id].Extraction[0] > scenario.EnergyOrigins[c.Id].Use[0]));
    }

    [Fact]
    public void HousingPressureRequiresBothInvestmentAndLowVacancies()
    {
        static double Built(long places, double investment, double pressure) =>
            MarketDynamics.Housing(null, 1000, places, investment, 100, .04, .95, .6, annualPressure: pressure).Built;
        Assert.True(Built(1010, 20, .06) > Built(1010, 20, 0));
        Assert.Equal(Built(1010, 0, 0), Built(1010, 0, .06));
        Assert.Equal(Built(1300, 20, 0), Built(1300, 20, .06));
        Assert.Equal(Built(1010, 20, .10), Built(1010, 20, .50), 10);
    }

    [Fact]
    public void BorrowingAndDebtReportsUseTwelveMonthsIncludingOnlyOneHarvest()
    {
        static EconomicPoint Point(double output) => new(default, 0, 0, 0, output, 0, 0, 0, 0, 0);
        var months = Enumerable.Repeat(Point(10), 11).ToImmutableArray();
        Assert.Equal(150, EconomicFinance.AnnualNominal([Point(40)], 10));
        Assert.Equal(150, EconomicFinance.AnnualNominal([Point(700), .. months, Point(40)], 10));
        Assert.Equal(150, EconomicFinance.AnnualNominal([Point(700), .. months], 10, 40));
    }

    [Fact]
    public void ArrearsUseOnlyUncommittedMarketCreditAfterCurrentPayments()
    {
        var credit = new SovereignCredit(.03, .04, 10, 8, FundLimit: 2);
        // Of the 8 market units, two finance current spending and two are earmarked.
        var market = Economy.SettleBudget(10, 12, 0, 0, 50, 0, 0, credit, 2);
        Assert.Equal(6, market.NewBorrowing);
        Assert.Equal(6, market.PaymentArrears);
        Assert.Equal(0, market.Cash);
        var restricted = Economy.SettleBudget(10, 12, 0, 0, 50, 0, 0, credit with { Limit = 4 }, 0);
        Assert.Equal(2, restricted.NewBorrowing);
        Assert.Equal(8, restricted.PaymentArrears);
        var cash = Economy.SettleBudget(10, 10, 0, 0, 50, 8, 0, credit, 0);
        Assert.Equal(0, cash.NewBorrowing);
        Assert.Equal(0, cash.PaymentArrears);
        Assert.Equal(0, cash.Cash);
    }

    [Fact]
    public void MonthlyMarketsReconcileNationalAndCrossBorderAccountsAndPreserveSnapshots()
    {
        var scenario = Load();
        var engine = new WorldEngine(scenario);
        var opening = engine.Create();
        var first = Month(engine, opening);
        Assert.Null(opening.Commodities);
        Assert.All(opening.Countries, country => Assert.Null(country.EconomyReport));
        Assert.Equal(8, first.Commodities!.Markets.Length);
        Assert.Single(first.Commodities.Markets, item => item.Name == "Food");
        var reports = first.Countries.Select(c => c.EconomyReport!).ToArray();
        Assert.Equal(8, reports.Sum(r => r.Suppliers.Count(s => s.Historical)));
        var contracts = reports.SelectMany(r => r.Suppliers).ToArray();
        Assert.All(contracts, item => Assert.InRange(item.DeliveredUsd, 0, item.OrderedUsd + 1e-8));
        var owners = scenario.Countries.SelectMany(c => c.Regions.Select(r => (r.Id, Country: c.Id)))
            .ToDictionary(p => p.Id, p => p.Country);
        Close(scenario.IndustrialTrade.Sum(t => t.MonthlyValueUsdMillions *
            (IndustrialAccounts.Route(owners[t.FromRegionId], owners[t.ToRegionId])?.Factor(1) ?? 1)),
            contracts.Where(t => t.Historical).Sum(t => t.OrderedUsd));
        // WDI merchandise exports, WITS global product shares adjusted using BACI,
        // and the scenario's 12% intermediate-use assumption. Millions of USD.
        const double benchmark = 6_485_089 * .4260 * .12 / 12;
        Assert.InRange(contracts.Sum(t => t.DeliveredUsd), .75 * benchmark, 1.25 * benchmark);
        Assert.True(reports.Length > 190);
        Assert.All(reports, report =>
        {
            Assert.NotEmpty(report.Suppliers);
            Assert.Equal(15, report.Industries.Length);
            Assert.Contains(report.Industries, i => i.Name == "Textiles");
            Assert.Equal(5, report.Households.Groups.Length);
            Assert.Null(report.AnnualGrowth);
            Assert.Null(report.QuarterGrowth);
            Assert.Empty(report.Contributions);
            Assert.InRange(report.Households.Gini, 0, 1);
            Assert.InRange(report.Housing.Vacancy, 0, 1);
            Assert.True(report.External.ReservesUsd >= 0);
        });
        Close(reports.Sum(r => r.External.ExportsUsd), reports.Sum(r => r.External.ImportsUsd));
        Close(reports.Sum(r => r.External.InvestmentInUsd), reports.Sum(r => r.External.InvestmentOutUsd));
        Close(reports.Sum(r => r.Finance.InterbankAssetsUsd), reports.Sum(r => r.Finance.InterbankFundingUsd));
        Assert.True(reports.Sum(r => r.Finance.InterbankAssetsUsd) > 0);
        var regions = first.Regions.ToDictionary(r => r.Id);
        foreach (var (country, definition) in first.Countries.Zip(scenario.Countries))
        {
            var report = country.EconomyReport!;
            var rows = definition.Regions.Select(r => regions[r.Id].Accounts!).ToArray();
            var quote = opening.Currencies.Single(c => c.Id == definition.CurrencyId).UnitsPerDollar;
            Close(report.Suppliers.Sum(c => c.DeliveredUsd), rows.Sum(r => r.IndustrialImports) / quote);
            Close(contracts.Where(c => c.Supplier == country.Id).Sum(c => c.DeliveredUsd),
                rows.Sum(r => r.IndustrialExports) / quote);
            foreach (var (region, row) in definition.Regions.Zip(rows))
                Assert.InRange(row.IndustrialExports, 0, region.MonthlyOutputMillions * .77 * region.IndustrialShare * .12 * .60 + 1e-6);
            Close(rows.Sum(r => r.HouseholdIncome), report.Households.Groups.Sum(g => g.Income));
            Close(rows.Sum(r => r.Expenditure.HouseholdConsumption), report.Households.Groups.Sum(g => g.Expenses));
            Close(rows.Sum(r => r.HouseholdSavings), report.Households.Groups.Sum(g => g.Savings));
            Close(country.IncomeTaxCollected, report.Households.Groups.Sum(g => g.DirectTax));
            Close(rows.Sum(r => r.Expenditure.FixedInvestment), report.Industries.Sum(i => i.Investment));
            Close(rows.Sum(r => r.Production.Gdp - r.Production.PublicServices - r.Production.Defense - r.Production.ProductTaxes),
                report.Industries.Sum(i => i.ValueAdded));
            Close(country.Debt, report.Treasury.ShortBonds + report.Treasury.MediumBonds + report.Treasury.LongBonds);
            Close(country.Banking!.Balance.Loans, report.Finance.BusinessLoans + report.Finance.Mortgages + report.Finance.ConsumerLoans);
        }
        // An importer with no industrial branch still buys supplies for services.
        var venezuela = first.Countries.Single(c => c.Id == "VEN").EconomyReport!;
        Assert.True(venezuela.Suppliers.Sum(c => c.DeliveredUsd) > 0);
        var usa = scenario.Countries.Single(c => c.Id == "USA");
        Assert.True(usa.Regions.Count(r => regions[r.Id].Accounts!.IndustrialExports > 0) > 1);
        var second = Month(engine, first);
        foreach (var (before, after) in first.Countries.Zip(second.Countries))
        {
            var a = before.EconomyReport!;
            var b = after.EconomyReport!;
            Close(a.External.ReservesUsd - b.External.InterventionUsd, b.External.ReservesUsd);
            foreach (var (old, current) in a.Industries.Zip(b.Industries))
                Assert.Equal(old.Small + old.Medium + old.Large + current.Opened - current.Closed,
                    current.Small + current.Medium + current.Large);
            foreach (var (old, current) in a.Households.Groups.Zip(b.Households.Groups))
                Close(old.Savings + current.NetSavingsMoved + current.Income, current.Expenses + current.Savings);
            Close(0, b.Households.Groups.Sum(g => g.NetSavingsMoved));
        }
        var selected = second.Countries.Single(c => c.Id == "CZE").EconomyReport!;
        Close(100 * (selected.History[1].Real / selected.History[0].Real - 1), selected.Contributions.Sum(row => row.Points));
        Assert.Single(first.Countries[0].EconomyReport!.History);
        Assert.True(selected.Treasury.Receipts.Total > 0);
        Assert.All(selected.Suppliers, c => Assert.True(c.DeliveredUsd >= 0));
        Assert.Contains(selected.Suppliers, c => c.Supplier == "DEU" && c.Historical && c.DeliveredUsd > 0);
    }

    [Fact]
    public void SavedMarketsReplayAndAnEmbargoStopsNewDeliveries()
    {
        var scenario = ScenarioLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "fixtures", "laboratory.json"))
            with
        { GlobalCalibration = true };
        var engine = new WorldEngine(scenario);
        var state = Month(engine, engine.Create());
        var options = ScenarioLoader.JsonOptions;
        var copy = JsonSerializer.Deserialize<WorldState>(JsonSerializer.Serialize(state, options), options)!;
        var replay = Month(engine, copy);
        var next = Month(engine, state);
        Assert.Equal(JsonSerializer.Serialize(next.Countries[0].EconomyReport, options),
            JsonSerializer.Serialize(replay.Countries[0].EconomyReport, options));
        var country = state.Countries[0];
        var supplier = Assert.Single(country.EconomyReport!.Suppliers.Take(1)).Supplier;
        var dispute = new DisputeState("embargo", "", country.Id, supplier, "", "", -96, -96, null, null, null, "", []);
        var isolated = state with { Security = new([], [dispute]) };
        var regions = scenario.Countries.SelectMany(c => c.Regions).ToArray();
        var lookup = regions.Select((r, i) => (r.Id, i)).ToDictionary();
        var owners = scenario.Countries.SelectMany((c, i) => c.Regions.Select(_ => i)).ToArray();
        var quotes = owners.Select(i => scenario.Currencies.First(c => c.Id == scenario.Countries[i].CurrencyId))
            .Select(c => scenario.Currencies.IndexOf(c)).ToArray();
        var network = new CommercialNetwork(scenario, regions, owners, quotes, lookup);
        Assert.DoesNotContain(network.Match(isolated, new double[scenario.Countries.Length]), o => owners[o.Route.To] == 0 &&
            state.Countries[owners[o.Route.From]].Id == supplier && o.Quota > 0);
    }

    [Fact]
    public void TradeConcessionsCannotOverrideAnActiveEmbargoFromEitherSide()
    {
        var source = ScenarioLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "fixtures", "laboratory.json"));
        var state = new WorldEngine(source).Create();
        var regions = source.Countries.SelectMany(c => c.Regions).ToArray();
        var lookup = regions.Select((r, i) => (r.Id, i)).ToDictionary();
        var owners = source.Countries.SelectMany((c, i) => c.Regions.Select(_ => i)).ToArray();
        var currencies = source.Currencies.Select((c, i) => (c.Id, i)).ToDictionary();
        var quotes = owners.Select(i => currencies[source.Countries[i].CurrencyId]).ToArray();
        var stock = Enumerable.Repeat(100d, source.Countries.Length).ToArray();
        foreach (var (seller, buyer) in new[] { (0, 1), (2, 0) })
        {
            var a = source.Countries[seller];
            var b = source.Countries[buyer];
            var politics = new ConflictPolitics("", 0, 0, "", "", [], [])
            {
                Demand = new(a.Id, b.Id, "Trade concessions", source.Start, "Accepted", .5, .5)
            };
            foreach (var (index, partner) in new[] { (seller, b.Id), (buyer, a.Id) })
            {
                var access = new AccessProfile(0, 0, 0, 0, 0, 0, 100, 100, 0, Embargo: partner);
                var scenario = source with
                {
                    Countries = source.Countries.SetItem(index, source.Countries[index] with { Access = access }),
                    IndustrialTrade = [new(a.Regions[0].Id, b.Regions[0].Id, 10)]
                };
                var network = new CommercialNetwork(scenario, regions, owners, quotes, lookup);
                CommercialNetwork.Offer Trade(int attitude)
                {
                    var dispute = new DisputeState("d", "", a.Id, b.Id, "", "", attitude, attitude,
                        null, null, null, "", [], Politics: politics);
                    return Assert.Single(network.Match(state with { Security = new([], [dispute]) }, stock),
                        o => o.Historical && owners[o.Route.From] == seller && owners[o.Route.To] == buyer);
                }
                Assert.True(Trade(19).Restricted);
                Assert.Equal(0, Trade(19).Quota);
                Assert.True(Trade(20).Quota > 0);
            }
        }
    }

    [Fact]
    public void BidsReflectAvailableInventoryAndPreserveOpeningContracts()
    {
        var scenario = Load();
        var state = new WorldEngine(scenario).Create();
        var regions = scenario.Countries.SelectMany(c => c.Regions).ToArray();
        var lookup = regions.Select((r, i) => (r.Id, i)).ToDictionary();
        var owners = scenario.Countries.SelectMany((c, i) => c.Regions.Select(_ => i)).ToArray();
        var currencies = scenario.Currencies.Select((c, i) => (c.Id, i)).ToDictionary();
        var quotes = owners.Select(i => currencies[scenario.Countries[i].CurrencyId]).ToArray();
        var network = new CommercialNetwork(scenario, regions, owners, quotes, lookup);
        var available = Enumerable.Repeat(1e10, scenario.Countries.Length).ToArray();
        var normal = network.Match(state, available).ToArray();
        var biggest = normal.Where(o => !o.Historical).MaxBy(o => o.Route.Capacity);
        var seller = owners[biggest.Route.From];
        var buyer = owners[biggest.Route.To];
        available[seller] = 0;
        var limited = network.Match(state, available).ToArray();
        Assert.DoesNotContain(limited, o => owners[o.Route.To] == buyer && owners[o.Route.From] == seller);
        Assert.Equal(normal.Where(o => o.Historical).ToArray(), limited.Where(o => o.Historical).ToArray());
        Close(.10, CommercialNetwork.StockScore(-1, 100));
        Close(.55, CommercialNetwork.StockScore(50, 100));
        Close(1, CommercialNetwork.StockScore(125, 100));
    }

    [Fact]
    public void CreditCrisisDrawsOnlyFundedAmountsAndASeparateLiquidityShockAffectsWithdrawals()
    {
        var scenario = Load();
        var engine = new WorldEngine(scenario);
        var state = Month(engine, engine.Create());
        var government = state.Countries.Single(c => c.Id == "CZE");
        var report = government.EconomyReport!;
        var budget = new BudgetAccounts(10, 11, 0, 3, 0, 0, 0, PaymentArrears: 90, InterestPaid: 0, BorrowingLimit: 0);
        var stressed = government with
        {
            Budget = budget,
            Debt = 600,
            EconomyReport = report with
            { Treasury = report.Treasury with { DistressMonths = 2, ShortBonds = 200, MediumBonds = 200, LongBonds = 200 } }
        };
        var receipts = new TaxReceipts(0, 0, 0, 0, 0, 0);
        var supplierArrears = EconomicFinance.Treasury(stressed with { Budget = budget with { InterestPaid = 3 } },
            receipts, 100, 100, .5, .5, 0, 0);
        Assert.NotEqual("D", supplierArrears.Rating);
        Assert.Equal(0, supplierArrears.DistressMonths);
        var defaulted = EconomicFinance.Treasury(stressed, receipts, 100, 100, .5, .5, 0, 0);
        Assert.Equal("D", defaulted.Rating);
        Assert.True(defaulted.Restructured > 0);
        Assert.Equal(12, defaulted.ProgramMonths);
        var excluded = EconomicFinance.Treasury(stressed, receipts, 100, 100, .5, .5, 0, 0, member: false);
        Assert.Equal(0, excluded.ProgramMonths);
        var ineligible = EconomicFinance.Review(new(0, 1, 1), new(.05, .06, 0, 90),
            report with { Treasury = defaulted }, 100, member: false);
        Assert.Equal(0, ineligible.Credit!.Value.FundLimit);
        Assert.Equal(0, defaulted.FundDraw);
        var terms = EconomicFinance.Review(new(0, 1, 1), new(.05, .06, 0, 90), report with { Treasury = defaulted }, 100);
        Assert.Equal(2.5, terms.Credit!.Value.Limit);
        Close(.05 * .86, terms.Credit.Value.OutstandingCoupon);
        var drawn = Economy.SettleBudget(10, 11.25, 0, 0, 600, 0, 0, terms.Credit.Value, 0);
        Close(1.25, drawn.NewBorrowing);
        Close((600 * .05 * .86 + 1.25 * .04) / 601.25, drawn.DebtCoupon!.Value);
        var funded = stressed with
        {
            EconomyReport = report with { Treasury = defaulted },
            Budget = budget with { BorrowingLimit = 2.5, NewBorrowing = 1.25 }
        };
        var settlement = EconomicFinance.Treasury(funded, receipts, 100, 100, .5, .5, 0, 0);
        Assert.Equal(1.25, settlement.FundBalance);
        var bank = government.Banking!;
        var failed = government with { Banking = bank with { Balance = bank.Balance with { Equity = -1 } } };
        var risk = EconomicFinance.Finance(failed, report.Housing, 1, 0, .8, 100);
        Assert.True(risk.RunShare > 0);
        Assert.Equal("Insolvent", risk.Condition);
        var definition = scenario.Banking!.Value.Single(b => b.CountryId == government.Id);
        var model = new BankingModel(definition, .05, true);
        var normal = model.Prepare(bank, state.Date, .05, 100, 0, 0).Close(state.Date.AddMonths(1), 0);
        var run = model.Prepare(bank, state.Date, .05, 100, 0, 0, exposure: risk).Close(state.Date.AddMonths(1), 0);
        Assert.True(run.Flows!.Withdrawals > normal.Flows!.Withdrawals);
        Close(run.Balance.Assets, run.Balance.LiabilitiesAndEquity);
    }

    [Fact]
    public void CyclesUseOnlyCompletedWindowsAndHousingRespondsToPopulationAndBorrowingCosts()
    {
        ImmutableArray<EconomicPoint> History(params double[] values) => [.. values.Select((value, i) =>
            new EconomicPoint(new DateOnly(2000, 1, 1).AddMonths(i), value, 1, 1, value, 0, 0, 0, 0, 0))];
        Assert.Null(MarketDynamics.Activity(History(1, 1), .9, null, false).Quarter);
        Assert.Equal("Recession", MarketDynamics.Activity(History(12, 12, 12, 11, 11, 11, 10, 10, 10), .9, null, false).Phase);
        Assert.Equal("Recovery", MarketDynamics.Activity(History(12, 12, 12, 11, 11, 11, 12, 12, 12), .9, null, false).Phase);
        var baseCase = MarketDynamics.Housing(null, 1000, 1200, 20, 100, .04, .95, .6);
        var tight = MarketDynamics.Housing(baseCase, 1550, 1200, 20, 100, .04, .95, .6);
        var expensive = MarketDynamics.Housing(baseCase, 1550, 1200, 20, 100, .15, .95, .6);
        Assert.True(tight.Rent > baseCase.Rent && tight.Vacancy < baseCase.Vacancy);
        Assert.True(expensive.MortgageBurden > tight.MortgageBurden && expensive.Built < tight.Built);
    }

    [Fact]
    public void ReserveSalesStopAtZeroAndOnlyAStressedPegCanBreak()
    {
        var scenario = ScenarioLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "fixtures", "laboratory.json"))
            with
        { GlobalCalibration = true };
        var engine = new WorldEngine(scenario);
        var government = Month(engine, engine.Create()).Countries[0];
        var prior = government.EconomyReport!;
        var stressed = government with
        {
            Budget = new(0, 0, 0, 0, 0, 0, 0, PaymentArrears: 1),
            EconomyReport = prior with { External = prior.External with { ReservesUsd = 5, Credibility = .2 } }
        };
        ExternalAccounts Shock(bool peg) => EconomicFinance.External(stressed, 100, 0, 120, 0, 0, 0, 0, .15, .02, peg, .9);
        var result = Shock(true);
        Close(5, result.InterventionUsd);
        Close(0, result.ReservesUsd);
        Close(0, result.CurrentUsd + result.PortfolioUsd + result.InterventionUsd);
        Assert.True(result.FloatingAfterCrisis);
        Assert.False(Shock(false).FloatingAfterCrisis);

        ExternalAccounts Board(double credibility)
        {
            var country = stressed with
            {
                EconomyReport = prior with { External = prior.External with { ReservesUsd = 5, Credibility = credibility } }
            };
            return EconomicFinance.External(country, 100, 0, 120, 0, 0, 0, 0, .15, .02, true, .9, currencyBoard: true);
        }
        var stable = Board(.9);
        Close(0, stable.ReservesUsd);
        Assert.True(stable.ExchangePressure > .05);
        Assert.False(stable.FloatingAfterCrisis);
        Assert.True(Board(.2).FloatingAfterCrisis);
    }

    [Fact]
    public void HighShortRatesOnlyRepriceTheFloatingPartOfOpeningDebt()
    {
        Close(.05, FiscalBaseline.OpeningCoupon(.05));
        Close(.065 + .15 * (.40 - .065), FiscalBaseline.OpeningCoupon(.40));
        var credit = new SovereignCredit(.06, .20, 7, 0, FundLimit: 2);
        Close(0, credit.Draw(5));
        Close(1, credit.Draw(6));
        Close(2, credit.Draw(7));
    }

    [Fact]
    public void StressPropagatesFromSettledTradeAndThenDecays()
    {
        var scenario = ScenarioLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "fixtures", "laboratory.json"))
            with
        { GlobalCalibration = true, RandomEvents = [] };
        var engine = new WorldEngine(scenario);
        var first = Month(engine, engine.Create());
        var buyer = first.Countries[0];
        var seller = buyer.EconomyReport!.Suppliers.First(s => s.DeliveredUsd > 0).Supplier;
        var index = first.Countries.IndexOf(first.Countries.Single(c => c.Id == seller));
        var country = first.Countries[index];
        var prior = country.EconomyReport!;
        var stressed = country with { EconomyReport = prior with { Funding = new(.8, 1, 0, 0) } };
        var baseline = Month(engine, first);
        var propagated = Month(engine, first with { Countries = first.Countries.SetItem(index, stressed) });
        var risk = propagated.Countries[0].EconomyReport!.Funding!;
        Assert.True(risk.PartnerStress > 0);
        Assert.True(risk.Stress > baseline.Countries[0].EconomyReport!.Funding!.Stress);
        Assert.True(propagated.Countries[index].EconomyReport!.Funding!.Stress < 1);
        Assert.Equal(0, first.Countries[index].EconomyReport!.Funding!.Stress);
        Assert.True(propagated.Countries[0].EconomyReport!.DemandFactor < baseline.Countries[0].EconomyReport!.DemandFactor);
    }

    [Fact]
    public void GlobalCreditShockRequiresExposureAndUsesTheSeededStream()
    {
        var scenario = ScenarioLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "fixtures", "laboratory.json"))
            with
        { GlobalCalibration = true };
        var engine = new WorldEngine(scenario);
        var initial = Month(engine, engine.Create());
        Assert.False(FundingCycle.Squeeze(initial, 0));
        var leveraged = initial with
        {
            Countries = [.. initial.Countries.Select(c => c with
            {
                EconomyReport = c.EconomyReport! with { Funding = new(.9, 0, 0, 0) }
            })]
        };
        Assert.True(FundingCycle.Squeeze(leveraged, .001));
        Assert.False(FundingCycle.Squeeze(leveraged, .5));
        double Sample(int seed) => RandomEventCalendar.Sample(seed, initial.Date, "wholesale-funding", "world");
        Assert.Equal(Sample(2000), Sample(2000));
        Assert.NotEqual(Sample(2000), Sample(2047));
        var reversal = FundingCycle.Close(leveraged.Countries[0], 100, 0, true, 1);
        Assert.True(reversal.Stress > 0 && reversal.Vulnerability < .9);
    }

    [Fact]
    public void ConcessionalAndDeferredClaimsStayInsideOpeningDebtAndHaveNoEffectOnceRepaid()
    {
        var soft = new OpeningIssues(.75, .50, .10, .20, .02);
        var ordinary = soft with { Concessional = 0, Unsettled = 0 };
        Assert.Equal((25d, 60d), EconomicFinance.OpeningLoans(soft, 100));
        Assert.Equal((75d, 0d), EconomicFinance.OpeningLoans(ordinary, 100));
        Assert.Equal((0d, 75d), EconomicFinance.OpeningLoans(ordinary with { Amortization = .04 }, 100));
        Assert.Equal((0d, 0d), EconomicFinance.OpeningLoans(soft, 0));
        Assert.Equal((0d, 0d), EconomicFinance.OpeningLoans(null, 100));
    }

    [Fact]
    public void SurplusCannotRetireLaterBondsOrUseRestrictedSavings()
    {
        var credit = new SovereignCredit(.03, .04, 0, 0);
        var first = Economy.SettleBudget(90, 20, 0, 0, 180, 0, 0, credit, 0, reserveSaving: 31, principalDue: 10);
        Close(10, first.PrincipalRepaid);
        Close(60, first.Cash);
        var second = Economy.SettleBudget(8, 10, 0, 0, 170, first.Cash, 0, credit, 0, reserveSaving: 31, principalDue: 40);
        Close(27, second.PrincipalRepaid);
        Close(31, second.Cash);
        Close(0, second.NewBorrowing);
        var bills = Economy.SettleBudget(30, 20, 0, 0, 170, 0, 0, credit with { OpeningArrears = 8 }, 0, principalDue: 10);
        Close(2, bills.PrincipalRepaid);
        Close(0, bills.PaymentArrears);
        Close(0, bills.Cash);
    }

    [Fact]
    public void RepeatFactoryContractsApplyToGoodsButNotServices()
    {
        Close(0, WorldEngine.IndustrialOrders(0, 0, 0));
        Close(.82, WorldEngine.IndustrialOrders(100, 0, 0));
        Close(.82 * .7 + .30, WorldEngine.IndustrialOrders(100, 25, 5));
        Close(1, WorldEngine.IndustrialOrders(100, 80, 20));
    }

    [Fact]
    public void SuppliersPrefundInvestmentOnlyWhileTheyNeedCash()
    {
        static double Retain(double cash, double integration) =>
            RegionalEconomy.RetainedEarnings(100, cash, 120, 0, integration);
        Close(52, Retain(0, 0));
        Close((Retain(0, 0) + Retain(0, 1)) / 2, Retain(0, .5));
        Assert.True(Retain(0, .5) > Retain(0, 0));
        Close(20, Retain(100, 1));
        Close(0, Retain(120, 1));
        Close(0, Retain(140, 0));
        Close(0, RegionalEconomy.RetainedEarnings(0, 0, 120, 1, 1));
        Assert.InRange(RegionalEconomy.RetainedEarnings(10, 0, 120, 1, 1), 0, 10);
    }

    [Fact]
    public void MatchedInvoicesReduceCurrencyExposureWithoutRepricingGrossTrade()
    {
        // The same bilateral settlement covers different shares on each side.
        Close(.25, EconomicFinance.ClearedShare(25, 100));
        Close(.50, EconomicFinance.ClearedShare(25, 50));
        Close(1, EconomicFinance.ClearedShare(25, 20));
        Close(0, EconomicFinance.ClearedShare(25, 0));
        Close(0, EconomicFinance.ClearedShare(0, 100));

        var open = ExportMarkets.CashExposure(200, 100, 100, 0);
        Close(.25, open);
        Close(0, ExportMarkets.CashExposure(200, 0, 100, 0));
        Close(open / 2, ExportMarkets.CashExposure(200, 100, 100, 50));
        var cleared = ExportMarkets.CashExposure(200, 100, 100, 100);
        Assert.InRange(cleared, .01, open / 2);
        // A prior offset cannot turn today's smaller sale into a capital inflow.
        Close(cleared, ExportMarkets.CashExposure(2000, 1000, 1000, 2000));
        Assert.True(ExportMarkets.CashExposure(500, 100, 100, 0) < open);
    }

    [Fact]
    public void RenewalFollowsOutstandingContractsAndRecoversWithIntegration()
    {
        Close(1, WorldEngine.RenewalCapacity(0, 0));
        var annual = WorldEngine.RenewalCapacity(12, 0);
        Assert.InRange(annual, .5, .99);
        Close((1 + annual) / 2, WorldEngine.RenewalCapacity(6, 0));
        Close(annual, WorldEngine.RenewalCapacity(24, 0));
        Close(1, WorldEngine.RenewalCapacity(24, .5));
    }

    [Fact]
    public void SpareCapacityDoesNotRewriteBuyersFundedOrders()
    {
        double[] demand = [100, 0, 0];
        double[] supply = [0, 200, 400];
        double[] quotes = [0, 4, 1, 0, 0, 1, 0, 1, 0];
        WorldEngine.Shortlist(quotes, demand, supply, 1);
        WorldEngine.MatchOrders(quotes, demand, supply, new double[3], 1);
        Close(80, quotes[1]);
        Close(20, quotes[2]);
        Close(100, quotes.Sum());

        // Losing a supplier frees the budget for a different funded offer.
        supply[1] = 0;
        quotes[1] = 0;
        WorldEngine.Shortlist(quotes, demand, supply, 2);
        WorldEngine.MatchOrders(quotes, demand, supply, new double[3], 1);
        Close(0, quotes[1]);
        Close(100, quotes[2]);
    }

    [Fact]
    public void NormalImportCostsCoverOnlyPhysicalGoodsInTheRegularBasket()
    {
        Close(8.2, WorldEngine.ImportAllowance(100, 100, .07, .03));
        Close(8.2, WorldEngine.ImportAllowance(100, 150, .07, .03));
        Close(4.1, WorldEngine.ImportAllowance(100, 50, .07, .03));
        Close(0, WorldEngine.ImportAllowance(0, 100, .07, .03));
        Close(0, WorldEngine.ImportAllowance(100, 0, .07, .03));
        Close(0, WorldEngine.ImportAllowance(100, 100, 0, 0));
    }

    [Fact]
    public void ShortlistKeepsFundedBidsForSmallExportersWithoutOpeningBlockedLanes()
    {
        const int buyers = 48, n = 78, small = n - 2, blocked = n - 1;
        var demand = new double[n];
        var supply = new double[n];
        var quotes = new double[n * n];
        for (var i = 0; i < buyers; i++)
        {
            demand[i] = i + 1;
            for (var j = buyers; j < small; j++) quotes[i * n + j] = j;
            // The strongest relative preference is in the smallest market.
            // The largest buyer cannot import the small exporter's goods.
            if (i != buyers - 1) quotes[i * n + small] = i == 0 ? .02 : .01;
        }
        Array.Fill(supply, 42, buyers, small - buyers);
        supply[small] = 1;
        supply[blocked] = 100;
        WorldEngine.Shortlist(quotes, demand, supply, 1);
        double Sales(int j) => Enumerable.Range(0, n).Sum(i => quotes[i * n + j]);
        Close(1, Sales(small));
        Close(0, Sales(blocked));
        Assert.All(Enumerable.Range(buyers - 9, 8), i => Assert.True(quotes[i * n + small] > 0));
        Close(0, quotes[(buyers - 1) * n + small]);
        WorldEngine.MatchOrders(quotes, demand, supply, new double[n], 1);
        Assert.InRange(Sales(small), .90, 1.000001);
        Close(0, Sales(blocked));
        for (var i = 0; i < n; i++)
        {
            Assert.InRange(quotes.AsSpan(i * n, n).ToArray().Sum(), 0, demand[i] + 1e-8);
            Assert.InRange(Sales(i), 0, supply[i] + 1e-8);
        }
    }

    [Fact]
    public void OrdersReachSmallerSuppliersWithoutReopeningBlockedLinksOrOverbooking()
    {
        double[] orders = [0, 98, 2, 0, 0, 0, 0, 0, 0];
        WorldEngine.MatchOrders(orders, [100, 0, 0], [0, 55, 45], new double[3], 1);
        Assert.InRange(orders.Sum(), 98, 100);
        Assert.InRange(orders[1], 54.5, 55.000001);
        Assert.InRange(orders[2], 43, 45.000001);
        orders[2] = 0;
        WorldEngine.MatchOrders(orders, [100, 0, 0], [0, 55, 45], new double[3], 1);
        Close(55, orders.Sum());
        Close(0, orders[2]);
    }

    [Fact]
    public void FailedRefinancingExtendsPrincipalOnlyWhenCashAndCreditAreInsufficient()
    {
        var scenario = ScenarioLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "fixtures", "laboratory.json"))
            with
        { GlobalCalibration = true };
        var engine = new WorldEngine(scenario);
        var country = Month(engine, engine.Create()).Countries[0];
        var report = country.EconomyReport!;
        var prior = report.Treasury with
        {
            ShortBonds = 240,
            MediumBonds = 300,
            LongBonds = 60,
            ForeignHeld = 150,
            FundBalance = 0,
            ProgramMonths = 0,
            DistressMonths = 2
        };
        var full = country with
        {
            Debt = 600,
            Budget = new(12, 10, 0, 2, 0, 0, 0, BorrowingLimit: 0, InterestPaid: 2),
            EconomyReport = report with { Treasury = prior, Funding = new(.7, 1, 0, 0) }
        };
        TreasuryReport CloseTreasury(CountryState c) => EconomicFinance.Treasury(c, prior.Receipts, 100, 100, .5, .5, 0, 0);
        var excluded = CloseTreasury(full);
        Close(7.4, excluded.ForcedExtension);
        var afterRepayment = CloseTreasury(full with
        {
            Debt = 540,
            Budget = full.Budget! with { PrincipalRepaid = 60 }
        });
        Close(7.4 * .9, afterRepayment.ForcedExtension);
        var calendar = BondMaturities.Close(null, prior, 1);
        var onTime = full with
        {
            Maturities = calendar,
            Debt = 600 - calendar.Due,
            Budget = full.Budget! with { PrincipalRepaid = calendar.Due }
        };
        var current = CloseTreasury(onTime);
        Close(0, current.Refinanced);
        Close(0, current.ForcedExtension);
        var retained = EconomicFinance.CarryFactor(onTime, 600, calendar, out var paid);
        Close(calendar.Due, paid);
        var next = BondMaturities.Close(calendar, current, retained);
        Close(calendar.ShortTerm[1], next.ShortTerm[0]);
        Close(calendar.MediumTerm[1], next.MediumTerm[0]);
        Close(calendar.LongTerm[1], next.LongTerm[0]);
        Assert.Equal("D", excluded.Rating);
        Close(600, excluded.ShortBonds + excluded.MediumBonds + excluded.LongBonds);
        foreach (var funded in new[] { full.Budget! with { Cash = 8 }, full.Budget! with { BorrowingLimit = 8 } })
        {
            var result = CloseTreasury(full with { Budget = funded });
            Close(0, result.ForcedExtension);
            Assert.NotEqual("D", result.Rating);
            Close(excluded.Refinanced + excluded.ForcedExtension, result.Refinanced);
        }
    }

    [Fact]
    public void FiscalTargetAllowsGrowthButTightensWithDebtAndFundingStress()
    {
        var neutral = FundingCycle.TargetBalance(.60, .60, 0);
        Close(-.60 * .045 / 1.045, neutral);
        Assert.True(FundingCycle.TargetBalance(.60, .90, 0) > neutral);
        Assert.True(FundingCycle.TargetBalance(.60, .60, .8) > neutral);
        Assert.True(FundingCycle.TargetBalance(.20, .60, 0) > neutral);
        Close(.025, FundingCycle.TargetBalance(.20, 2, 1));
        Close(-.035, FundingCycle.TargetBalance(1.4, 0, 0));
    }

    private static void Close(double a, double b) => Assert.Equal(a, b, 1e-8 * Math.Max(1, Math.Abs(a)));
}
