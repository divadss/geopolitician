using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using WorldSim.Application;
using WorldSim.Core;
using WorldSim.Data;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed class EconomicAccountsTests
{
    [Fact]
    public void ProductionAndSpendingSubtractIntermediateInputsAndCountInventoryOnce()
    {
        var inputProducer = new SectorAccounts(0, 0, 0, 40, 0, 0);
        var processor = new SectorAccounts(0, 0, 0, 100, 40, 0);
        Assert.Equal(110, new ProductionAccounts(processor, inputProducer, 0, 0, 0, 10).Gdp);
        Assert.Equal(110, new ExpenditureAccounts(110, 0, 0, 0, 0, 0).Gdp);

        var importedInput = processor with { IntermediateInputs = 30 };
        var idle = inputProducer with { GrossOutput = 0 };
        Assert.Equal(70, new ProductionAccounts(importedInput, idle, 0, 0, 0, 0).Gdp);
        Assert.Equal(70, new ExpenditureAccounts(80, 0, 0, 20, 0, 30).Gdp);
        Assert.Equal(0, new ExpenditureAccounts(20, 0, 0, -20, 0, 0).Gdp);
    }

    [Fact]
    public void BudgetCarriesCashAndDrawsItBeforeIssuingDebt()
    {
        var surplus = Economy.SettleBudget(120, 100, 8, 2, openingDebt: 4, openingCash: 0);
        Assert.Equal(12, surplus.PrimaryBalance);
        Assert.Equal(10, surplus.Balance);
        Assert.Equal(4, surplus.PrincipalRepaid);
        Assert.Equal(6, surplus.Cash);

        var deficit = Economy.SettleBudget(100, 104, 4, 4, openingDebt: 200, openingCash: surplus.Cash);
        Assert.Equal(-8, deficit.PrimaryBalance);
        Assert.Equal(-12, deficit.Balance);
        Assert.Equal(6, deficit.NewBorrowing);
        Assert.Equal(0, deficit.PrincipalRepaid);
        Assert.Equal(0, deficit.Cash);
    }

    [Fact]
    public void DomesticSupplyUsesOnlyLocalSurplusAndPreservesContractedTrade()
    {
        var scenario = LoadScenario("laboratory.json");
        var countries = scenario.Countries.Select(c => c with
        {
            Regions = [.. c.Regions.Select(r => r with
            {
                EnergyProduction = r.EnergyProduction + (r.Id switch
                {
                    "ARV-01" => 10, "ARV-02" => -15, "LYD-02" => 40, _ => 0
                })
            })]
        }).ToImmutableArray();
        var engine = new WorldEngine(scenario with { Countries = countries, GlobalCalibration = true });
        var opening = engine.Create();
        var settled = AdvanceMonth(engine, opening, false);
        var supplier = settled.Regions.Single(r => r.Id == "ARV-01");
        var buyer = settled.Regions.Single(r => r.Id == "ARV-02");
        CloseEnough(-10, supplier.Accounts!.DomesticEnergyNet);
        CloseEnough(10, buyer.Accounts!.DomesticEnergyNet);
        CloseEnough(25d / 30, buyer.EnergyCoverage);
        CloseEnough(opening.Regions.Single(r => r.Id == buyer.Id).EnergyCoverage, buyer.EnergyCoverage);
        CloseEnough(0, settled.Regions.Single(r => r.Id == "LYD-02").Accounts!.DomesticEnergyNet);
        CloseEnough(76, settled.EnergyFlows.Sum());
        CloseEnough(86, supplier.EnergyExports);
    }

    [Theory]
    [InlineData("00-world.json")]
    [InlineData("laboratory.json")]
    public void ReconcilesTwentyFourMonthsOfProductionSpendingAndAssetBalances(string file)
    {
        var scenario = LoadScenario(file);
        var engine = new WorldEngine(scenario);
        var state = engine.Create();
        var definitions = scenario.Countries.SelectMany(country => country.Regions.Select(region =>
            (Region: region, (region.Opening ?? country.Opening ?? OpeningStatistics.Default).LaborForceShare, country.Id))).ToArray();
        var rates = scenario.Currencies.ToDictionary(c => c.Id, c => c.UnitsPerDollar);
        var openingOutput = scenario.Countries.Sum(c => c.Regions.Sum(r => r.MonthlyOutputMillions) / rates[c.CurrencyId]);
        var monthlyRatios = new List<double>();
        var historicalSample = scenario.Countries.Where(country => country.Id is "CZE" or "DEU" or "JPN" or "POL" or "SVK" or "USA")
            .ToDictionary(country => country.Id, _ => new double[2]);
        for (var month = 0; month < 24; month++)
        {
            var beforeSettlement = state;
            while (beforeSettlement.Date.AddDays(1).Day != 1) beforeSettlement = engine.Advance(beforeSettlement, true);
            var next = engine.Advance(beforeSettlement, true);
            var presence = DisplacementLedger.PresenceChanges(beforeSettlement.Security, beforeSettlement.Migration);

            var children = scenario.GlobalCalibration ? beforeSettlement.Security?.VitalBalances?.ToDictionary(
                balance => balance.RegionId, balance => balance.ChildrenBelow(15), StringComparer.Ordinal) : null;

            for (var index = 0; index < definitions.Length; index++)
            {
                var (definition, laborForceShare, owner) = definitions[index];
                var before = state.Regions[index];
                var region = next.Regions[index];
                var accounts = Assert.IsType<MonthlyAccounts>(region.Accounts);
                Assert.Equal(new DateOnly(state.Date.Year, state.Date.Month, 1), accounts.Month);
                CloseEnough(accounts.Production.Gdp, accounts.Expenditure.Gdp);
                CloseEnough(accounts.Production.Gdp, region.NominalOutput);
                CloseEnough(accounts.RealGdp, region.RealOutput);
                CloseEnough(before.EnergyStock + definition.EnergyProduction + region.EnergyImports,
                    accounts.EnergyIndustrialUse + accounts.EnergyHouseholdUse + region.EnergyExports + region.EnergyStock);
                Assert.True(accounts.HouseholdSavings >= 0);
                Assert.True(accounts.IndustryInventory >= 0);
                Assert.True(accounts.ProductiveCapital >= 0);
                Assert.True(accounts.Depreciation >= 0);
                Assert.InRange(accounts.InstitutionalInvestmentFunding, 0, accounts.Expenditure.PrivateInvestment);
                Assert.True(accounts.BusinessCash is null or >= 0);
                if (before.Accounts is { } past)
                {
                    CloseEnough(past.HouseholdSavings + accounts.HouseholdIncome - accounts.Expenditure.HouseholdConsumption
                        + accounts.UnpaidPurchases - past.UnpaidPurchases,
                        accounts.HouseholdSavings, accounts.Expenditure.HouseholdConsumption);
                    var serviceInvestment = accounts.Expenditure.PrivateInvestmentServices;
                    var goodsInvestment = accounts.Expenditure.PrivateInvestment - serviceInvestment + accounts.CapitalRenewal;
                    var additions = goodsInvestment / past.NextPrices.Industry + serviceInvestment / past.NextPrices.Services;
                    CloseEnough(past.ProductiveCapital + (past.PendingCapital?.Total ?? 0) + additions + accounts.DirectCapital
                        - accounts.Depreciation - accounts.ConflictCapitalLoss - accounts.DisasterCapitalLoss,
                        accounts.ProductiveCapital + (accounts.PendingCapital?.Total ?? 0));
                    if (scenario.GlobalCalibration)
                    {
                        var immediate = Math.Min(additions, accounts.Depreciation + (accounts.CapitalRecovery?.Restored ?? 0));
                        var commissioned = (past.PendingCapital?.EquipmentDue ?? 0) + (past.PendingCapital?.ServicesDue ?? 0);
                        CloseEnough(past.ProductiveCapital - accounts.Depreciation - accounts.ConflictCapitalLoss - accounts.DisasterCapitalLoss
                            + immediate + commissioned + accounts.DirectCapital, accounts.ProductiveCapital);
                    }
                }

                var industry = accounts.Production.Industry;
                var services = accounts.Production.Services;
                Assert.InRange(industry.WorkedHours, 0, industry.AvailableHours);
                Assert.InRange(services.WorkedHours, 0, services.AvailableHours);
                var residents = definition.Population + presence.GetValueOrDefault(definition.Id);
                var government = beforeSettlement.Countries.First(c => c.Id == owner);
                var development = government.Development;
                var equivalent = development is null ? residents - (children?.GetValueOrDefault(definition.Id) ?? 0)
                    : Math.Round(residents * Math.Clamp(development.Ages.WorkingAge /
                        (development.Observation.Population * development.Ages.InitialWorkingShare), 0.5, 2));
                // The change in residents is already included above. Only the
                // extra participation of net arrivals affects the workforce.
                if (ExporterProfile.For(owner) is { ContractShare: > .30 } contracts && development is not null &&
                    beforeSettlement.Migration?.Regions.FirstOrDefault(r => r.RegionId == definition.Id) is { } moves)
                {
                    var net = Math.Max(0, moves.TotalArrivals - moves.TotalDepartures);
                    equivalent += Math.Round(Math.Min(.32 * equivalent, contracts.ContractShare * net));
                }
                if (development is not null && government.EconomyReport is { } report &&
                    (government.PublicAccounts?.Law.Retirement is { } age && report.Labour.RetirementAge != age.OpeningMean ||
                        MatureEconomy.Applies(government)))
                {
                    var baseline = scenario.Countries.First(c => c.Id == owner).Regions.Sum(r => r.Population);
                    var pensionShare = (double)scenario.Pensions!.Value.First(p => p.CountryId == owner).OpeningBeneficiaries / baseline;
                    var pensionBasis = Math.Round(residents * Math.Clamp(development.Ages.Seniors /
                        (development.Observation.Population * development.Ages.InitialSeniorShare), 0.5, 2));
                    if (MatureEconomy.Applies(government))
                    {
                        var additionalSeniors = Math.Clamp((double)development.Ages.Seniors / development.Observation.Population
                            - development.Ages.InitialSeniorShare, 0, .22);
                        var participation = Math.Clamp(10 * report.Labour.Vacancies / Math.Max(1, report.Labour.Workforce), 0, .35);
                        equivalent += Math.Round(pensionBasis * additionalSeniors * participation);
                    }
                    equivalent += Math.Round(pensionBasis * pensionShare * (1 - RetirementRules.Eligible(government)));
                }
                var workforce = equivalent * laborForceShare - accounts.RecoveringServicePersonnel;
                CloseEnough(workforce, accounts.LaborForce!.Value);
                var modeledEmployment = workforce > 0 ? (industry.Jobs + services.Jobs + accounts.DefensePersonnel) / workforce : 0;
                Assert.True(Math.Abs(modeledEmployment - region.Employment) <= 1e-10,
                    $"{region.Id} {accounts.Month:yyyy-MM}: expected {modeledEmployment}, actual {region.Employment}, recovery {accounts.RecoveringServicePersonnel}");
            }

            var offset = 0;
            double exportsInDollars = 0, importsInDollars = 0;
            double royaltiesPaidUsd = 0, royaltiesReceivedUsd = 0;
            for (var index = 0; index < scenario.Countries.Length; index++)
            {
                var definition = scenario.Countries[index];
                var regions = next.Regions.Skip(offset).Take(definition.Regions.Length).Select(region => region.Accounts!);
                if (historicalSample.TryGetValue(definition.Id, out var output)) output[month / 12] += regions.Sum(item => item.RealGdp);
                var country = next.Countries[index];
                if (country.Banking is { } bank) CloseEnough(bank.Balance.Assets, bank.Balance.LiabilitiesAndEquity);
                var opening = state.Countries[index];
                var budget = Assert.IsType<BudgetAccounts>(country.Budget);
                var exchangeRate = state.Currencies.Single(currency => currency.Id == definition.CurrencyId).UnitsPerDollar;
                exportsInDollars += regions.Sum(item => item.Expenditure.Exports) / exchangeRate;
                importsInDollars += regions.Sum(item => item.Expenditure.Imports) / exchangeRate;
                CloseEnough(regions.Sum(item => item.Production.ProductTaxes), country.SalesTaxCollected);
                CloseEnough(regions.Sum(item => item.IncomeTax), country.IncomeTaxCollected);
                CloseEnough(regions.Sum(item => item.PayrollContributions), budget.PayrollContributions);
                var companyTaxes = regions.Sum(item => item.BusinessTaxes?.Total ?? 0);
                CloseEnough(companyTaxes, country.EconomyReport?.Treasury.Receipts.Total ?? 0);
                // The holder receives property income without selling or taxing a second barrel.
                Assert.True(budget.SharedRoyalties >= 0 && budget.OutwardRoyaltiesUsd >= 0);
                CloseEnough(country.IncomeTaxCollected + country.SalesTaxCollected + budget.PayrollContributions +
                    companyTaxes + budget.SharedRoyalties, budget.Revenue);
                CloseEnough(budget.SharedRoyalties, country.PublicAccounts?.Months[^1].SharedRoyalties ?? 0);
                royaltiesReceivedUsd += budget.SharedRoyalties / exchangeRate;
                royaltiesPaidUsd += budget.OutwardRoyaltiesUsd;
                CloseEnough(regions.Sum(item => item.Transfers), budget.Transfers);
                CloseEnough(regions.Sum(item => item.Expenditure.GovernmentConsumption), budget.PublicConsumption);
                // The regional capital account can buy equipment directly,
                // outside central appropriations. Reconcile both ledgers.
                var local = regions.Sum(item => item.Expenditure.LocalInvestment);
                var held = regions.Sum(item => item.Expenditure.LocalGrantBalance);
                var prior = state.Regions.Skip(offset).Take(definition.Regions.Length)
                    .Sum(r => r.Accounts?.Expenditure.LocalGrantBalance ?? 0);
                // Direct project instalments settle after the production close. Only the installed
                // part enters the capital stock, while the budget pays the full invoice.
                CloseEnough(regions.Sum(item => item.Expenditure.PublicInvestment + item.DirectInvestment), budget.PublicInvestment + local);
                Assert.All(regions, a => Assert.InRange(a.DirectCapital * Math.Max(.001, a.NextPrices.Industry), 0, a.DirectInvestment + 1e-8));
                if (country.PublicAccounts is { Months.Length: > 0 } book)
                {
                    var period = book.Months[^1];
                    CloseEnough(budget.Cash, period.Cash);
                    CloseEnough(budget.Balance, period.Balance, budget.PublicInvestment);
                    CloseEnough(budget.PublicInvestment, period.Charges.Amount(BudgetChapter.Construction));
                    if (book.Archive.LastOrDefault()?.Accounts is { } year && year.Last == period.Last)
                    {
                        CloseEnough(budget.Cash, year.Cash);
                        CloseEnough(book.Months.TakeLast(year.Months).Sum(p => p.Charges.Amount(BudgetChapter.Construction)),
                            year.Charges.Amount(BudgetChapter.Construction));
                    }
                }
                CloseEnough(prior + budget.CompactLocal.Capital, local + held);
                CloseEnough(local, country.PublicAccounts?.Months[^1].LocalInvestment ?? 0);
                CloseEnough(held, country.PublicAccounts?.Months[^1].LocalGrantBalance ?? 0);
                Assert.All(regions, a => Assert.InRange(a.Expenditure.LocalInvestment, 0, a.CapitalRenewal + 1e-8));
                CloseEnough(opening.Debt + budget.NewBorrowing - budget.PrincipalRepaid - budget.DebtRelief +
                    (country.ForeignPrincipal?.Revaluation ?? 0), country.Debt);
                Assert.InRange(budget.StabilizationFund, 0, budget.Cash);
                CloseEnough((opening.Budget?.Cash ?? 0) + budget.Balance + budget.NewBorrowing - budget.PrincipalRepaid -
                    budget.BankEquityPurchase - budget.ForeignFundPurchase + budget.PaymentArrears - (opening.Budget?.PaymentArrears ?? 0),
                    budget.Cash, Math.Abs(budget.Balance));
                offset += definition.Regions.Length;
            }
            CloseEnough(exportsInDollars, importsInDollars);
            CloseEnough(royaltiesPaidUsd, royaltiesReceivedUsd);
            if (scenario.GlobalCalibration)
            {
                var ratio = next.Countries.Sum(c => c.Development!.Observation.RealOutputUsd) / openingOutput;
                monthlyRatios.Add(ratio);
                CloseEnough(0, next.Regions.Sum(r => r.Accounts!.DomesticEnergyNet), next.EnergyFlows.Sum());
            }
            state = next;
        }
        if (scenario.GlobalCalibration)
        {
            // Opening data describe the year 2000, so compare a full year's volume at opening
            // exchange rates as well as the first close and the worst monthly dislocation.
            var firstYear = monthlyRatios.Take(12).Average();
            Assert.InRange(monthlyRatios[0], 0.96, 1.04);
            Assert.All(monthlyRatios.Take(12), ratio => Assert.InRange(ratio, 0.93, 1.10));
            Assert.InRange(firstYear, 0.98, 1.02);
            Assert.InRange(monthlyRatios.Skip(12).Average() / firstYear - 1, 0, 0.06);
        }
        foreach (var (country, output) in historicalSample)
        {
            var growth = output[1] / output[0] - 1;
            Assert.True(growth is >= -0.07 and <= 0.12, $"{country} 2001 growth was {growth:P2}.");
        }
        if (historicalSample.Count > 0)
            Assert.True(state.Countries.Count(country => country.Banking?.CapitalConstrained == true) < state.Countries.Length / 3);
    }

    [Fact]
    public void IndustryLosesMoreOutputAndJobsThanPrivateServicesDuringTheEnergyShock()
    {
        var engine = new WorldEngine(LoadScenario("laboratory.json"));
        var observed = engine.Create();
        var control = observed;
        for (var month = 0; month < 3; month++)
        {
            observed = AdvanceMonth(engine, observed, true);
            control = AdvanceMonth(engine, control, false);
        }

        var observedValley = observed.Regions.Single(region => region.Id == "LYD-01").Accounts!.Production;
        var controlValley = control.Regions.Single(region => region.Id == "LYD-01").Accounts!.Production;
        Assert.True(observedValley.Industry.GrossOutput < controlValley.Industry.GrossOutput);
        Assert.True(observedValley.Industry.Jobs / controlValley.Industry.Jobs <
            observedValley.Services.Jobs / controlValley.Services.Jobs);
        Assert.True(observedValley.Industry.GrossOutput / controlValley.Industry.GrossOutput <
            observedValley.Services.GrossOutput / controlValley.Services.GrossOutput);
    }

    [Fact]
    public void LegacySnapshotKeepsItsHistoryAndCanCloseANewMonth()
    {
        var directory = Directory.CreateTempSubdirectory("worldsim-legacy-");
        try
        {
            var path = Path.Combine(directory.FullName, "worlds.db");
            using var store = new SqliteRunStore(path);
            var scenario = LoadScenario("laboratory.json");
            var runner = new WorldRunner(scenario, store, TimeProvider.System);
            var savedDate = scenario.Start.AddYears(1);
            while (runner.Current.World.Date < savedDate)
            {
                runner.Execute(new(Guid.NewGuid(), "month", null));
            }
            var legacy = JsonSerializer.SerializeToNode(runner.Current, ScenarioLoader.JsonOptions)!;
            foreach (var region in legacy["world"]!["regions"]!.AsArray())
            {
                region!.AsObject().Remove("accounts");
            }
            foreach (var country in legacy["world"]!["countries"]!.AsArray())
            {
                country!.AsObject().Remove("budget");
            }
            var payload = JsonSerializer.SerializeToUtf8Bytes(legacy);
            using (var connection = new SqliteConnection("Data Source=" + path))
            {
                connection.Open();
                using var update = connection.CreateCommand();
                update.CommandText = """
                    UPDATE runs SET payload = $payload, digest = $digest;
                    UPDATE checkpoints SET payload = $payload, digest = $digest WHERE day = $day;
                    """;
                update.Parameters.AddWithValue("$payload", payload);
                update.Parameters.AddWithValue("$digest", SHA256.HashData(payload));
                update.Parameters.AddWithValue("$day", savedDate.DayNumber);
                update.ExecuteNonQuery();
            }
            var resumed = new WorldRunner(scenario, store, TimeProvider.System);
            Assert.Equal(runner.Current.BranchId, resumed.Current.BranchId);
            Assert.All(resumed.Current.World.Regions, region => Assert.Null(region.Accounts));
            var oldOutput = runner.Current.World.Regions[0].NominalOutput;
            resumed.Execute(new(Guid.NewGuid(), "month", null));
            Assert.All(resumed.Current.World.Regions, region => Assert.NotNull(region.Accounts));
            var archived = resumed.Checkpoint(savedDate)!.World.Regions[0];
            Assert.Null(archived.Accounts);
            Assert.Equal(oldOutput, archived.NominalOutput);
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            foreach (var file in directory.EnumerateFiles()) file.Delete();
            directory.Delete();
        }
    }

    private static Scenario LoadScenario(string name) =>
        ScenarioLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", name == "laboratory.json" ? "fixtures" : "scenarios", name));

    private static WorldState AdvanceMonth(WorldEngine engine, WorldState state, bool shock)
    {
        do
        {
            state = engine.Advance(state, shock);
        } while (state.Date.Day != 1);
        return state;
    }

    private static void CloseEnough(double expected, double actual, double transactionScale = 1) =>
        Assert.InRange(Math.Abs(expected - actual), 0, Math.Max(Math.Max(1, transactionScale), Math.Abs(expected)) * 1e-10);
}
