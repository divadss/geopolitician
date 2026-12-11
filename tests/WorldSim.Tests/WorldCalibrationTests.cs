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
        Assert.All(state.Regions, region => Assert.NotNull(region.Accounts!.Food));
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
