using System.Text.Json;
using WorldSim.Core;
using WorldSim.Data;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed class WorldCalibrationTests
{
    [Fact]
    public void OpeningAccountsUseHistoricalUnitsAndTheWholePopulationExactlyOnce()
    {
        var scenario = Load();
        var countries = scenario.Countries.ToDictionary(c => c.Id);
        var rates = scenario.Currencies.ToDictionary(c => c.Id, c => c.UnitsPerDollar);
        foreach (var (id, rate) in new (string, double)[] {
            ("AZE", 4474.15375), ("ECU", 25000), ("GBR", .6609308333), ("KOS", 2.117587079),
            ("SLV", 8.755), ("SOM", 9571.5), ("SRB", 63.1659), ("SUR", 1322.49051548) })
            Assert.Equal(rate, rates[countries[id].CurrencyId], 6);

        foreach (var (id, population, millions) in new (string, int, double)[] {
            ("COK", 15876, 99.984), ("KOS", 1802493, 1699.721), ("SOM", 8838713, 3412.797),
            ("FIN", 5176209, 125967.821), ("NIU", 2068, 7.6), ("GBR", 59310452, 1688158.563) })
        {
            var c = countries[id];
            Assert.Equal(population, c.Regions.Sum(r => r.Population));
            Assert.Equal(millions, c.Regions.Sum(r => r.MonthlyOutputMillions) * 12 / rates[c.CurrencyId], 3);
        }
        Assert.Equal(947667, countries["CYP"].Regions.Sum(r => r.Population));
        foreach (var (id, net) in new[] { ("COK", -900), ("NIU", -81), ("TWN", -45743) })
        {
            var history = countries[id].Historical!;
            Assert.Equal(6, history.Count);
            Assert.Equal(net, history[0].NetMigration);
        }
        Assert.Equal(.023416, countries["COK"].Historical![0].BirthRate);
        Assert.Equal(-.009, countries["ARG"].Regions[0].OpeningInflation);
        Assert.Equal(1d, countries["ZWE"].Historical![4].Inflation);
        foreach (var (id, net) in new[] { ("PSX", -11496), ("KOS", -9150), ("SDN", -90803), ("SRB", -18102) })
        {
            var rows = countries[id].Historical!;
            Assert.Equal(Enumerable.Range(2000, 6), rows.Select(r => r.Year));
            Assert.Equal(net, rows[0].NetMigration);
        }
        Assert.Equal((27816745d * .040836 + 6032267d * .049816) / 33849012,
            countries["SDN"].Historical![0].BirthRate!.Value, 9);
        foreach (var id in new[] { "AGO", "BLR", "COD" })
        {
            Assert.Equal(1d, countries[id].Historical![0].Inflation);
            Assert.All(countries[id].Regions, region => Assert.Equal(1d, region.OpeningInflation));
        }
    }

    [Fact]
    public void World2000CalibratesEveryCountryAndRegionAndSettlesTheirFirstMonth()
    {
        var scenario = Load();
        var engine = new WorldEngine(scenario);
        var state = engine.Create();
        var countries = scenario.Countries.Select(item => item.Id).Order().ToArray();
        var regions = scenario.Countries.SelectMany(item => item.Regions.Select(region => region.Id)).Order().ToArray();

        Assert.Equal(countries, scenario.Pensions!.Value.Select(item => item.CountryId).Order());
        Assert.Equal(countries, scenario.Banking!.Value.Select(item => item.CountryId).Order());
        Assert.Equal(countries, state.Security!.Defense.Select(item => item.CountryId).Order());
        Assert.Equal(regions, scenario.FoodMarket!.Regions.Select(item => item.RegionId).Order());
        Assert.Equal(regions, scenario.HarvestWeather!.Areas.SelectMany(item => item.RegionIds).Order());
        Assert.Equal(regions, scenario.PublicServices!.Regions.Select(item => item.RegionId).Order());
        Assert.Equal(regions, scenario.Migration!.Regions.Select(item => item.RegionId).Order());
        var fiji = scenario.Countries.Single(c => c.Id == "FJI");
        var islands = fiji.Regions.Select(r => r.Id).ToHashSet();
        var capacity = scenario.Migration.Regions.Where(r => islands.Contains(r.RegionId))
            .Sum(r => Math.Floor(r.MonthlyDepartureShare * fiji.Regions.Single(x => x.Id == r.RegionId).Population));
        Assert.True(capacity * 12 >= -fiji.Historical![0].NetMigration);
        Assert.Contains(scenario.FoodMarket.Links, link => islands.Contains(link.ToRegionId)
            && !islands.Contains(link.FromRegionId) && link.MonthlyCapacity > 0);
        Assert.Equal(regions, scenario.Tourism!.Destinations.Select(item => item.RegionId).Order());
        Assert.Equal(regions, scenario.Security!.VitalRates!.Value.Select(item => item.RegionId).Order());
        Assert.Equal(countries, state.Security.Disputes.SelectMany(item => new[] { item.SideA, item.SideB }).Distinct().Order());
        foreach (var force in state.Security.Defense)
        {
            Assert.NotNull(force.ApprovedMonthlyBudget);
            Assert.NotNull(force.ActivePersonnel);
            Assert.NotNull(force.Reserves);
        }

        foreach (var countryId in (string[])["CRI", "ISL", "PAN"])
        {
            var force = state.Security.Defense.Single(item => item.CountryId == countryId);
            Assert.Equal(0, force.ActivePersonnel);
            Assert.Equal(0, force.Reserves);
            Assert.Equal(0, force.ApprovedMonthlyBudget);
            Assert.Empty(force.Composition!.Presence);
        }
        foreach (var countryId in (string[])["CZE", "FIN", "SVK"])
        {
            var force = state.Security.Defense.Single(item => item.CountryId == countryId);
            Assert.NotNull(force.ServiceSystem);
            Assert.NotNull(force.CommitmentMonths);
            Assert.True(force.Composition!.Services.Single(service => service.Plan.Branch == MilitaryBranch.Unallocated).Plan.Reserves > 0);
        }

        while (state.Date < scenario.Start.AddMonths(1)) state = engine.Advance(state, true);

        Assert.All(state.Countries, country =>
        {
            Assert.NotNull(country.Budget!.Pensions);
            var bank = Assert.IsType<BankingState>(country.Banking);
            Assert.Equal(bank.Balance.Assets, bank.Balance.LiabilitiesAndEquity,
                Math.Max(0.0001, bank.Balance.Assets * 1e-10));
        });
        Assert.All(state.Regions, region =>
        {
            var accounts = region.Accounts!;
            Assert.NotNull(accounts.Food);
            Assert.InRange(accounts.PublicServiceWages, 0, accounts.Expenditure.GovernmentConsumption);
        });
        var tiny = scenario.Countries.SelectMany(country => country.Regions).Single(region => region.Id == "HMD");
        var food = state.Regions.Single(region => region.Id == tiny.Id).Accounts!.Food!;
        Assert.Equal(tiny.Population / 40_000d, food.Demand, 10);
        Assert.Equal(0, food.UnmetDemand, 10);
        Assert.Contains(state.Regions, region => region.Accounts!.PublicServiceWages > 0);
        Assert.Equal(8, scenario.IndustrialTrade.Count);
        foreach (var route in scenario.IndustrialTrade)
        {
            Assert.True(state.Regions.Single(region => region.Id == route.FromRegionId).Accounts!.IndustrialExports > 0);
            Assert.True(state.Regions.Single(region => region.Id == route.ToRegionId).Accounts!.IndustrialImports > 0);
        }
        Assert.Contains("JP-13", scenario.SeismicRegions!);
        Assert.DoesNotContain("CZ-10", scenario.SeismicRegions!);
        Assert.Contains("JP-13", scenario.VolcanicRegions!);
        Assert.DoesNotContain("CZ-10", scenario.VolcanicRegions!);
        var australianRegions = scenario.Countries.Single(country => country.Id == "AUS").Regions.Select(region => region.Id).ToHashSet();
        Assert.All(scenario.PublicServices.Regions.Where(region => australianRegions.Contains(region.RegionId)),
            region => Assert.Equal(2, region.AdmissionMonth));
        Assert.Contains(state.Migration!.Flows, move => move.Id.StartsWith("historical-net-", StringComparison.Ordinal) && move.Moved > 0);
        Assert.Equal(state.Migration.Regions.Sum(region => region.Arrivals), state.Migration.Regions.Sum(region => region.Departures));
        var pragueVitals = state.Security!.VitalBalances!.Value.Single(region => region.RegionId == "CZ-10");
        Assert.True(pragueVitals.LastMonthBirths > 0);
        Assert.Equal(pragueVitals.LastMonthBirths, pragueVitals.ChildrenBelow(6));
        Assert.Equal(pragueVitals.ChildrenBelow(6), pragueVitals.ChildrenBelow(15));
        var next = state;
        while (next.Date < scenario.Start.AddMonths(2)) next = engine.Advance(next, true);
        var profiles = scenario.FoodMarket.Regions.ToDictionary(item => item.RegionId);
        Assert.Contains(next.Regions, region => Math.Abs(region.Accounts!.Food!.Demand - profiles[region.Id].MonthlyDemand) > 1e-6);
        Assert.Same(next, engine.RestoreStapleStocks(next));
        Assert.Contains(state.CivilTransport!.Movements, item => item.Traffic == "passengers" && item.Delivered > 0);
        Assert.Contains(scenario.CivilTransport!.Connections, item => item.Traffic == "food");
        Assert.Contains(scenario.CivilTransport.Connections, item => item.Traffic == "energy" &&
            item.FromTerminalId != "korsakov-energy-terminal");
        Assert.Contains(scenario.Security.Disputes, item => item.Modeled);
        Assert.True(scenario.Security.AutomaticAirRaids);
        Assert.Contains(scenario.Security.TransportRestrictions!.Value, item => item.ScenarioTemplate && item.IssuerCountryId is not null);
    }

    [Fact]
    public void OpeningEvidenceReachesTheFirstMonthlyAccounts()
    {
        var scenario = Load();
        var engine = new WorldEngine(scenario);
        var opening = engine.Create();
        var prague = opening.Regions.Single(region => region.Id == "CZ-10");
        var german = scenario.Countries.Single(country => country.Id == "DEU").Regions.First();
        var berlin = scenario.Countries.Single(country => country.Id == "DEU").Regions.Single(region => region.Id == "DE-BE");
        Assert.Equal(0.958, prague.Employment, 8);
        Assert.Equal(0.84, opening.Regions.Single(region => region.Id == "CZ-42").Employment, 8);
        Assert.InRange(prague.PurchasingPower, 230, 238);
        Assert.InRange(prague.Technology, 0.71, 0.73);
        Assert.Equal(prague.Technology, prague.TechnologyReference);
        Assert.Equal(prague.Technology, opening.Technology!.Countries.Single(country => country.CountryId == "CZE").Knowledge.Industry);
        Assert.Equal(scenario.Countries.Single(country => country.Id == "CZE").Regions.Single(region => region.Id == "CZ-10")
            .MonthlyOutputMillions, prague.NominalOutput);
        Assert.Equal(122.16148374, german.Labor!.MonthlyHoursPerJob, 8);
        Assert.Equal(0.041, opening.Countries.Single(country => country.Id == "DEU").Banking!.Balance.CapitalRatio, 10);
        Assert.Contains(opening.Regions, region => region.EnergyCoverage < 1);
        Assert.All(opening.EnergyFlows, flow => Assert.Equal(0, flow));
        Assert.Empty(opening.Events);

        var beforeClose = opening with { Date = new(2000, 1, 31) };
        var settled = engine.Advance(beforeClose, true);
        var germanAccounts = settled.Regions.Single(region => region.Id == german.Id).Accounts!;
        Assert.Equal(german.Labor.MonthlyHoursPerJob,
            germanAccounts.Production.Services.AvailableHours / germanAccounts.Production.Services.Jobs, 8);
        var januaryEnergy = berlin.HouseholdEnergySeason![0] * berlin.EssentialEnergy;
        var settledBerlin = settled.Regions.Single(region => region.Id == berlin.Id);
        Assert.Equal(januaryEnergy, settledBerlin.Accounts!.EnergyHouseholdDemand!.Value, 8);
        Assert.Equal(Math.Round(24_170 * (365d / 12) * 0.85 / 10.1), settledBerlin.PublicServices!.Healthcare!.Capacity.PhysicalUnits);
        var withoutInflation = scenario with
        {
            Countries = [.. scenario.Countries.Select(country => country.Id == "DEU" ? country with
            {
                Regions = [.. country.Regions.Select(region => region with { OpeningInflation = null })],
            } : country)],
        };
        var comparison = new WorldEngine(withoutInflation).Advance(beforeClose, true);
        Assert.True(settledBerlin.PriceIndex > comparison.Regions.Single(region => region.Id == berlin.Id).PriceIndex);
        var shorterHours = scenario with
        {
            Countries = [.. scenario.Countries.Select(country => country.Id == "DEU" ? country with
            {
                Regions = [.. country.Regions.Select(region => region.Id == berlin.Id ? region with
                {
                    Labor = region.Labor! with { MonthlyHoursPerJob = region.Labor!.MonthlyHoursPerJob * 0.5 },
                } : region)],
            } : country)],
        };
        var shorter = new WorldEngine(shorterHours).Advance(beforeClose, true).Regions.Single(region => region.Id == berlin.Id).Accounts!;
        Assert.True(shorter.Production.Services.RealOutput < settledBerlin.Accounts.Production.Services.RealOutput);
        Assert.Equal(settledBerlin.Accounts.Production.Services.AvailableHours * 0.5,
            shorter.Production.Services.AvailableHours, 6);
        Assert.Contains(settled.Migration!.Flows,
            flow => flow.FromRegionId == "CZ-32" && flow.ToRegionId == "DE-BY" && flow.Moved > 0);
        var research = settled.Technology!.Countries.Single(country => country.CountryId == "CZE");
        Assert.InRange(research.FundedResearch / research.ResearchOutput, 0.0001, 0.01104);

        var destinations = scenario.Tourism!.Destinations;
        Assert.Equal(0.1324, destinations.Single(item => item.RegionId == "DE-BE").SeasonWeights[7], 4);
        Assert.Equal(0.1390, destinations.Single(item => item.RegionId == "AT-9").SeasonWeights[7], 4);
        var april = engine.Advance(opening with { Date = new(2000, 4, 30) }, true);
        Assert.Equal(new DateOnly(2000, 4, 1), april.Regions.Single(region => region.Id == "JP-13").PublicServices!.Education!.IntakeMonth);
        Assert.Null(april.Regions.Single(region => region.Id == "CZ-10").PublicServices!.Education);
    }

    [Fact]
    public void NationalFoodCalibrationPreservesPilotsAndAccountsForTheHistoricalDroughtOnce()
    {
        var scenario = Load();
        var market = scenario.FoodMarket!;
        var prague = market.Regions.Single(item => item.RegionId == "CZ-10");
        Assert.Equal(31.429, prague.MonthlyDemand);
        Assert.Equal(24.207, prague.AnnualHarvest);
        Check("CZE", 3300.109, 3693.519, 2814.795, 0);
        Check("SVK", 1565.194, 1258.583, 1058.118, 0.298);

        var engine = new WorldEngine(scenario);
        var next = engine.Advance(engine.Create() with { Date = new(2000, 8, 31) }, true);
        Assert.Equal(3693.519, Harvest("CZE"), 6);
        Assert.Equal(1258.583, Harvest("SVK"), 6);

        double Harvest(string id)
        {
            var regions = scenario.Countries.Single(country => country.Id == id).Regions.Select(region => region.Id).ToHashSet();
            return next.Regions.Where(region => regions.Contains(region.Id)).Sum(region => region.Accounts!.Food!.Harvest);
        }

        void Check(string id, double demand, double harvest, double stock, double drought)
        {
            var regions = scenario.Countries.Single(country => country.Id == id).Regions.Select(region => region.Id).ToHashSet();
            var food = market.Regions.Where(region => regions.Contains(region.RegionId)).ToArray();
            Assert.Equal(demand, food.Sum(item => item.MonthlyDemand) * 12, 6);
            Assert.Equal(harvest, food.Sum(item => item.AnnualHarvest) * (1 - drought), 6);
            Assert.Equal(stock, food.Sum(item => item.OpeningStock), 6);
        }
    }

    [Fact]
    public void SlovakRestructuringExchangesImpairedLoansForAClaimInJuneOnly()
    {
        var engine = new WorldEngine(Load());
        var opening = engine.Create();
        var june = engine.Advance(opening with { Date = new(2000, 6, 30) }, true);
        var original = opening.Countries.Single(country => country.Id == "SVK").Banking!.Balance;
        var updated = june.Countries.Single(country => country.Id == "SVK").Banking!;
        var flows = updated.Flows!;
        Assert.Equal(22_700, flows.ImpairedLoansTransferred);
        Assert.Equal(original.OtherAssets + flows.ImpairedLoansTransferred - flows.AssetSaleProceeds - flows.AssetSaleLoss,
            updated.Balance.OtherAssets, 7);
        Assert.Equal(original.Loans - flows.ImpairedLoansTransferred - flows.PrincipalPaid - flows.WrittenOff + flows.NewLoans,
            updated.Balance.Loans, 7);
        Assert.Equal(updated.Balance.Assets, updated.Balance.LiabilitiesAndEquity, 7);
        var july = engine.Advance(june with { Date = new(2000, 7, 31) }, true);
        Assert.Equal(0, july.Countries.Single(country => country.Id == "SVK").Banking!.Flows!.ImpairedLoansTransferred);
    }

    [Fact]
    public void ReadinessSensitivityPreservesOrderingAfterOneMonth()
    {
        var scenario = ScenarioLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "scenarios", "10-m4-laboratory.json"));
        var rules = scenario.Security!;
        var force = rules.Defense.Single(item => item.CountryId == "ARV");
        var low = Close(40);
        var baseline = Close(50);
        var high = Close(60);
        Assert.True(low < baseline && baseline < high);

        double Close(double readiness)
        {
            var engine = new WorldEngine(scenario with
            {
                Security = rules with { Defense = rules.Defense.Replace(force, force with { OpeningReadiness = readiness }) },
            });
            var opening = engine.Create();
            Assert.Equal(readiness, opening.Security!.Defense.Single(item => item.CountryId == force.CountryId).Readiness);
            var settled = engine.Advance(opening with { Date = scenario.Start.AddMonths(1).AddDays(-1) }, false);
            return settled.Security!.Defense.Single(item => item.CountryId == force.CountryId).Readiness;
        }
    }

    [Fact]
    public void SovereignDebtRaisesThePriceOfNewCreditAndEventuallyClosesTheMarket()
    {
        var scenario = Load();
        var engine = new WorldEngine(scenario);
        var opening = engine.Create() with { Date = scenario.Start.AddMonths(1).AddDays(-1) };
        var index = scenario.Countries.IndexOf(scenario.Countries.Single(item => item.Id == "USA"));
        var country = scenario.Countries[index];
        var output = country.Regions.Sum(item => item.MonthlyOutputMillions);
        var initialRate = scenario.Currencies.Single(item => item.Id == country.CurrencyId).ReferenceRate;
        var low = Close(0.25);
        var high = Close(1.25);
        var blocked = Close(10);

        Assert.True(low.BorrowingLimit > high.BorrowingLimit);
        Assert.True(high.BorrowingLimit > 0);
        Assert.True(high.NewBorrowingRate > low.NewBorrowingRate);
        Assert.Equal(0, blocked.BorrowingLimit);
        Assert.Equal(0, blocked.NewBorrowing);
        Assert.True(blocked.PaymentArrears > 0);
        Assert.Equal(initialRate, blocked.DebtCoupon!.Value, 12);
        Assert.Equal(120 * output * (Math.Pow(1 + initialRate, 1d / 12) - 1), blocked.Interest, 7);

        BudgetAccounts Close(double debtToGdp) => engine.Advance(opening with
        {
            Countries = opening.Countries.SetItem(index, opening.Countries[index] with { Debt = debtToGdp * 12 * output })
        }, false).Countries[index].Budget!;
    }

    [Fact]
    public void EstimatesAllOpeningRelationshipsAndMigratesLegacyScoresWithoutOpeningWars()
    {
        var scenario = Load();
        var rules = scenario.Security!;
        var relationships = rules.OpeningRelationships!;
        var countries = scenario.Countries.Select(item => item.Id).ToHashSet(StringComparer.Ordinal);
        Assert.Equal(countries.Count, relationships.Count);
        foreach (var (country, partners) in relationships)
        {
            Assert.Equal(countries.Count - 1, partners.Length);
            Assert.Equal(countries.Where(id => id != country).Order(), partners.Select(item => item.PartnerId).Order());
            foreach (var partner in partners)
            {
                Assert.InRange(partner.TowardPartner, -100, 100);
                var reverse = relationships[partner.PartnerId].Single(item => item.PartnerId == country);
                Assert.Equal(partner.TowardPartner, reverse.FromPartner);
            }
        }

        Assert.Equal(new("SVK", 74, 77), relationships["CZE"].Single(item => item.PartnerId == "SVK"));
        Assert.Equal(-58, relationships["USA"].Single(item => item.PartnerId == "CUB").TowardPartner);
        Assert.True(relationships["CZE"].Select(item => item.TowardPartner).Distinct().Count() >= 15);
        var engine = new WorldEngine(scenario);
        var world = engine.Create();
        var security = world.Security!;
        var dispute = security.Disputes.Single(item => item.Id == "relations-CZE-SVK");
        var legacy = world with
        {
            Security = security with
            {
                BilateralBaselinesApplied = false,
                Disputes = security.Disputes.Replace(dispute, dispute with { AttitudeA = -14, AttitudeB = -8 })
            }
        };
        var restored = engine.RestoreSecurity(legacy);
        var adjusted = restored.Security!.Disputes.Single(item => item.Id == dispute.Id);
        Assert.Equal(68, adjusted.AttitudeA);
        Assert.Equal(77, adjusted.AttitudeB);
        Assert.Null(adjusted.WarSince);
        Assert.Same(restored, engine.RestoreSecurity(restored));
        Assert.Equal(security.Disputes.Where(item => item.WarSince is not null), restored.Security.Disputes.Where(item => item.WarSince is not null));
        Assert.True(rules.Disputes.Length < relationships.Values.Sum(items => items.Length) / 10);
    }

    [Fact]
    public void CzechWorkplaceDataAndSchoolIntakeKeepSeparateCapacityAndEmploymentMeasures()
    {
        var scenario = Load();
        var capital = scenario.Countries.Single(item => item.Id == "CZE").Regions.Single(item => item.Id == "CZ-10");
        Assert.Equal(0.21788884549652102, capital.Labor!.IndustrialJobShare, 12);
        Assert.Equal(166.4933762457342, capital.Labor.MonthlyHoursPerJob, 10);
        var education = scenario.PublicServices!.Regions.Single(item => item.RegionId == "CZ-80").Education!;
        Assert.Equal(16_021, education.Demand);
        Assert.Equal(17_625, education.PhysicalUnits);
        Assert.NotEmpty(scenario.Countries.Select(item => item.Safety!.Violence).Distinct().Skip(1));
    }

    [Fact]
    public void FleetsCanTravelThroughEqualAreaSeaRegionsAcrossSaveAndRestore()
    {
        var scenario = Load();
        var network = scenario.Security!.FormationNetwork!;
        var sea = network.SeaRegions!.Value.ToDictionary(item => item.Id, StringComparer.Ordinal);
        var area = sea.Values.First().AreaKm2;
        Assert.All(sea.Values, item => Assert.Equal(area, item.AreaKm2, 6));
        Assert.DoesNotContain(sea.Keys, ArmyFormations.RegionOwners(scenario).ContainsKey);

        var engine = new WorldEngine(scenario);
        var world = engine.Create();
        var australian = world.Security!.Defense.Single(item => item.CountryId == "AUS");
        var harbor = ArmyFormations.For(australian.Composition!).First(item => item.Branch == MilitaryBranch.Navy &&
            network.Links.Any(link => link.From == item.RegionId && sea.ContainsKey(link.To)));
        var coastal = network.Links.First(link => link.From == harbor.RegionId && sea.ContainsKey(link.To)).To;
        var offshore = network.Links.Where(link => link.From == coastal || link.To == coastal)
            .Select(link => link.From == coastal ? link.To : link.From).First(sea.ContainsKey);
        var routes = new FormationRoutes(scenario, network);
        Assert.False(routes.CanStation(MilitaryBranch.Land, offshore));
        Assert.False(routes.CanStation(MilitaryBranch.Air, offshore));
        Assert.Null(routes.Find(harbor, "GBR", new HashSet<string>()));

        Assert.Throws<InvalidOperationException>(() => engine.OrderFleet(world, new(Guid.NewGuid(), "fleet-transfer", null,
            Army: new("AUS", harbor.Id, world.Revision, offshore))));
        // A journey already underway in a previous version remains loadable.
        var route = routes.Find(harbor, offshore, new HashSet<string>())!;
        var moving = harbor with
        {
            Movement = new(offshore, world.Date.AddDays(route.Days), "legacy",
            Route: route.Regions, StartedOn: world.Date, LegArrivalDays: route.LegArrivalDays)
        };
        var groups = ArmyFormations.For(australian.Composition!).Replace(harbor, moving);
        var force = australian with { Composition = ArmyFormations.Apply(australian.Composition!, groups, world.Date) };
        var ordered = world with { Security = world.Security with { Defense = world.Security.Defense.Replace(australian, force) } };
        var persisted = JsonSerializer.Deserialize<WorldState>(JsonSerializer.Serialize(ordered, ScenarioLoader.JsonOptions),
            ScenarioLoader.JsonOptions)!;
        Assert.True(engine.CanRestore(persisted));
        for (var day = 0; day < 90 && Fleet(persisted).Movement is not null; day++) persisted = engine.Advance(persisted, false);
        var group = Fleet(persisted);
        Assert.Equal(offshore, group.RegionId);
        Assert.Equal(offshore, group.Home);
        Assert.Null(group.Movement);
        Assert.Equal(harbor.Personnel, group.Personnel);
        Assert.Equal(australian.ActivePersonnel, persisted.Security!.Defense.Single(item => item.CountryId == "AUS").ActivePersonnel);

        ArmyFormation Fleet(WorldState state) => ArmyFormations.For(state.Security!.Defense.Single(item => item.CountryId == "AUS").Composition!)
            .Single(item => item.Id == harbor.Id);
    }

    [Fact]
    public void RestoresLegacyStocksAndKeepsExistingEnergyFlows()
    {
        var scenario = Load();
        var engine = new WorldEngine(scenario);
        var opening = engine.Create();
        var oldEnergyRouteCount = scenario.OriginalEnergyRouteCount!.Value;
        var legacyFlows = opening.EnergyFlows.Take(oldEnergyRouteCount).ToArray();
        legacyFlows[0] = 2;
        var sample = scenario.Countries.Single(item => item.Id == "KEN").Regions[0].Id;
        var regionIndex = Array.FindIndex(opening.Regions.ToArray(), region => region.Id == sample);
        var legacy = opening with
        {
            EnergyFlows = [.. legacyFlows],
            Regions = opening.Regions.SetItem(regionIndex, opening.Regions[regionIndex] with { FoodStock = 1.5 })
        };
        Assert.True(engine.CanRestore(legacy));
        var restored = engine.RestoreStapleStocks(engine.RestoreEnergyRoutes(legacy));
        Assert.Equal(legacyFlows, restored.EnergyFlows.Take(oldEnergyRouteCount));
        Assert.Equal(opening.EnergyFlows.Length, restored.EnergyFlows.Length);
        Assert.Equal(opening.Regions[regionIndex].FoodStock, restored.Regions[regionIndex].FoodStock);
        Assert.Same(restored, engine.RestoreStapleStocks(engine.RestoreEnergyRoutes(restored)));
    }

    [Fact]
    public void MembersCanOpenNewWtoConsultationsAndKeepThemThroughSaveAndRestore()
    {
        var engine = new WorldEngine(Load());
        var world = engine.Create();
        var id = ModeledTradeCase.Id("KEN", "CAN");
        var requested = engine.OrderTrade(world, new(Guid.NewGuid(), "trade-request", null,
            Trade: new("KEN", id, world.Revision, "CAN")));
        var saved = JsonSerializer.Deserialize<WorldState>(JsonSerializer.Serialize(requested, ScenarioLoader.JsonOptions),
            ScenarioLoader.JsonOptions)!;
        var replied = engine.OrderTrade(saved, new(Guid.NewGuid(), "trade-reply", null, Trade: new("CAN", id, saved.Revision)));
        Assert.Equal("CAN", Assert.Single(replied.Security!.ModeledTradeCases!.Value).Respondent);
        Assert.Equal(world.Date, replied.Security.TradeCases!.Value.Single(item => item.CaseId == id).RepliedOn);
        Assert.Throws<InvalidOperationException>(() => engine.OrderTrade(world, new(Guid.NewGuid(), "trade-request", null,
            Trade: new("KEN", ModeledTradeCase.Id("KEN", "CHN"), world.Revision, "CHN"))));
    }

    private static Scenario Load() => ScenarioLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "scenarios", "00-world.json"));
}
