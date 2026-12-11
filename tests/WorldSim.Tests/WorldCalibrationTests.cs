using System.Text.Json;
using WorldSim.Core;
using WorldSim.Data;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed class WorldCalibrationTests
{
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
        Assert.Equal(regions, scenario.Tourism!.Destinations.Select(item => item.RegionId).Order());
        Assert.Equal(regions, scenario.Security!.VitalRates!.Value.Select(item => item.RegionId).Order());
        Assert.Equal(countries, state.Security.Disputes.SelectMany(item => new[] { item.SideA, item.SideB }).Distinct().Order());
        foreach (var force in state.Security.Defense)
        {
            Assert.NotNull(force.ApprovedMonthlyBudget);
            Assert.NotNull(force.ActivePersonnel);
            Assert.NotNull(force.Reserves);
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
        Assert.Contains(state.Regions, region => region.Accounts!.PublicServiceWages > 0);
        Assert.Contains(state.CivilTransport!.Movements, item => item.Traffic == "passengers" && item.Delivered > 0);
        Assert.Contains(scenario.CivilTransport!.Connections, item => item.Traffic == "food");
        Assert.Contains(scenario.CivilTransport.Connections, item => item.Traffic == "energy" &&
            item.FromTerminalId != "korsakov-energy-terminal");
        Assert.Contains(scenario.Security.Disputes, item => item.Modeled);
        Assert.True(scenario.Security.AutomaticAirRaids);
        Assert.Contains(scenario.Security.TransportRestrictions!.Value, item => item.ScenarioTemplate && item.IssuerCountryId is not null);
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

        var ordered = engine.OrderFleet(world, new(Guid.NewGuid(), "fleet-transfer", null,
            Army: new("AUS", harbor.Id, world.Revision, offshore)));
        var persisted = JsonSerializer.Deserialize<WorldState>(JsonSerializer.Serialize(ordered, ScenarioLoader.JsonOptions),
            ScenarioLoader.JsonOptions)!;
        Assert.True(engine.CanRestore(persisted));
        var arrival = Fleet(persisted).Movement!.ArrivesOn;
        while (persisted.Date < arrival) persisted = engine.Advance(persisted, false);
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
