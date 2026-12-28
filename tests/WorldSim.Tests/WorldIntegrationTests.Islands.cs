using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void PalauKeepsFourRegionsWithSeparateArrivalAndLodging()
    {
        var regions = Scenario.Countries.Single(c => c.Id == "PLW").Regions;
        Assert.Equal(4, regions.Length);
        Assert.Equal(19178, regions.Sum(r => r.Population));
        Assert.Equal("PW-227", regions.MaxBy(r => r.Population)!.Id);
        var sites = Scenario.CivilTransport!.Terminals.Where(t => regions.Any(r => r.Id == t.RegionId));
        Assert.Equal("PW-224", Assert.Single(sites, t => t.Mode == "airport").RegionId);
        Assert.Contains(sites, t => t.RegionId == "PW-227" && t.MonthlyCapacity.Food > 0);
        var visits = February.Value.Tourism!.Flows.Where(f => f.CrossBorder && f.ToRegionId == "PW-227").ToArray();
        Assert.NotEmpty(visits);
        Assert.All(visits, f => Assert.Equal("PW-224", f.GatewayRegionId));
        Assert.True(visits.Sum(f => f.BedNights) > 0);
        Assert.Contains(visits, f => f.FromRegionId.StartsWith("JP-", StringComparison.Ordinal));
    }

    [Fact]
    public void IslandFoodHarvestAndImportsCoverConsumptionWithoutInventingCrops()
    {
        var market = Scenario.FoodMarket!;
        var profiles = market.Regions.Where(r => r.RegionId.StartsWith("PW-", StringComparison.Ordinal)).ToArray();
        Assert.Equal(4, profiles.Length);
        foreach (var profile in profiles)
        {
            Assert.Equal(1, Enumerable.Range(1, 12).Sum(profile.Fraction), 10);
            Assert.Equal(3 * profile.MonthlyDemand, profile.OpeningStock, 8);
            Assert.Equal(.22, profile.AnnualHarvest / (12 * profile.MonthlyDemand), 7);
            Assert.Contains(market.Links, link => link.ToRegionId == profile.RegionId && link.FlexibleImport &&
                link.Shipping?.ToPort != null);
        }
        var food = February.Value.Regions.Where(r => profiles.Any(p => p.RegionId == r.Id)).Select(r => r.Accounts!.Food!).ToArray();
        Assert.True(food.Sum(r => r.Imports - r.Exports) > 0);
        Assert.True(food.Sum(r => r.Harvest) < food.Sum(r => r.Demand));
    }

    [Fact]
    public void PalauFuelArrivesBySeaAndInlandCongestionCanLimitDistribution()
    {
        var world = February.Value;
        var grid = world.Power!.Countries["PLW"];
        var fuel = grid.Fuels[3];
        Assert.Equal(0, fuel.Production);
        Assert.True(fuel.Imports > 0);
        Assert.Equal(fuel.Demand * 55 / 30, fuel.TargetStock, 9);
        Assert.Equal(fuel.Opening + fuel.Imports, fuel.Used + fuel.Closing + fuel.Exports, 9);
        Assert.Contains(grid.Purchases, p => p.Carrier == 3 && p.Mode == "freight" && p.Volume > 0);
        var port = world.Regions.Single(r => r.Id == "PW-227");
        var destination = world.Regions.Single(r => r.Id == "PW-224");
        var community = destination.Community!;
        var congested = destination with
        {
            Community = community with { Resilience = community.Resilience! with { Congestion = 1 } }
        };
        Assert.True(RegionalBalance.IslandTransfer(port, congested) < RegionalBalance.IslandTransfer(port, destination));
    }

    [Fact]
    public void IslandCurrenciesUseTheirIssuersPolicyAndRate()
    {
        var cash = February.Value.Currencies.ToDictionary(c => c.Id);
        foreach (var id in new[] { "PLW", "MHL", "FSM", "COK", "NIU", "KIR", "TUV", "NRU" })
        {
            var local = cash["SIM-" + id];
            var issuer = cash[IslandEconomy.Issuer(local.Id)!];
            Assert.Equal(issuer.PolicyRate, local.PolicyRate);
            Assert.Equal(issuer.UnitsPerDollar, local.UnitsPerDollar);
        }
        Assert.Null(IslandEconomy.Issuer("SIM-MDV"));
    }

    [Fact]
    public void PacificFundWithdrawalsReduceAssetsAndDoNotCreateTaxRevenue()
    {
        var budget = February.Value.Countries.Single(c => c.Id == "PLW").Budget!;
        var prior = budget with { ForeignFundUsd = 60 };
        var closed = WorldEngine.CloseCompactFund("PLW", new(2001, 1, 1), budget, prior, 1, 0);
        Assert.True(closed.ForeignFundUsd < prior.ForeignFundUsd);
        Assert.Equal(prior.ForeignFundUsd + budget.Cash, closed.ForeignFundUsd + closed.Cash, 9);
        Assert.Equal(budget.Balance, closed.Balance);
        var funded = budget with { Cash = budget.CompactGrants, PaymentArrears = 0 };
        var other = WorldEngine.CloseCompactFund("FSM", new(2004, 1, 1), funded, prior, 1, 0);
        Assert.True(other.ForeignFundUsd > prior.ForeignFundUsd);
        Assert.Equal(prior.ForeignFundUsd + funded.Cash, other.ForeignFundUsd + other.Cash, 9);
        var overdue = funded with { PaymentArrears = funded.Cash };
        var frozen = WorldEngine.CloseCompactFund("FSM", new(2004, 1, 1), overdue, prior, 1, 0);
        Assert.Equal(prior.ForeignFundUsd, frozen.ForeignFundUsd);
        Assert.Equal(overdue.Cash, frozen.Cash);
    }

    [Fact]
    public void PacificCompactBalancesAidAndKeepsResidentsInOnePopulation()
    {
        var states = February.Value.Countries.ToDictionary(c => c.Id);
        var participants = new[] { "PLW", "FSM", "MHL" };
        var aid = participants.Sum(id => states[id].Budget!.CompactNet + states[id].Budget!.CompactMaterials);
        Assert.True(aid > 0);
        Assert.Equal(aid, states["USA"].Budget!.CompactContribution, 9);
        Assert.Equal(0, states["FJI"].Budget!.CompactNet);
        var owners = Scenario.Countries.SelectMany(c => c.Regions.Select(r => (r.Id, Country: c.Id))).ToDictionary();
        foreach (var id in participants)
        {
            Assert.Contains(Scenario.Migration!.Routes, r => owners[r.FromRegionId] == id && owners[r.ToRegionId] == "USA");
            var workers = states[id].Progress!.Diaspora.Single(d => d.Host == "USA");
            Assert.True(workers.Residents > 0);
            Assert.Equal(0, workers.TemporaryWorkers);
            Assert.False(IslandEconomy.LabourAccess("USA", id));
        }
        var palau = states["PLW"];
        Assert.InRange(palau.Budget!.ForeignFundUsd, 69, 71);
        Assert.True(palau.Budget.ForeignFundPurchase < 0);
        var residents = Assert.IsType<ResidentLabour>(palau.EconomyReport!.Labour.Residents);
        Assert.True(residents.ContractWorkers > 0);
        Assert.Equal(palau.Development!.Observation.Population,
            residents.Citizens + residents.ContractWorkers + residents.OtherResidents);
        Assert.InRange(palau.Society!.ReefHealth!.Value, 0, 1);
        Assert.Equal("Nonpartisan constituencies", palau.Politics!.System.Method);
        Assert.Equal(0, palau.Politics.System.UpperSeats);
        Assert.Equal(16, palau.Assembly!.Seats.Values.Sum());
    }
}
