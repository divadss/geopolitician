using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void BrazilPreservesNationalEmploymentAndHarvestAcrossTheFederation()
    {
        var c = Scenario.Countries.Single(x => x.Id == "BRA");
        Assert.Equal(27, c.Regions.Length);
        Assert.All(c.Regions, r => Assert.True(RegionalProfile.For(r.Id)?.Farm > 0));
        var workforce = c.Regions.Sum(r => r.Population) * c.Opening!.LaborForceShare;
        Assert.Equal(workforce, c.Regions.Sum(r => r.Population * r.Opening!.LaborForceShare), 4);
        Assert.Equal(workforce * c.Opening.Employment,
            c.Regions.Sum(r => r.Population * r.Opening!.LaborForceShare * r.Opening.Employment), 4);
        var crops = Scenario.FoodMarket!.Regions.Where(r => r.RegionId.StartsWith("BR-", StringComparison.Ordinal)).ToArray();
        Assert.Equal(27, crops.Length);
        Assert.All(crops, r =>
        {
            Assert.True(r.SecondShare > 0);
            Assert.Equal(1d, Enumerable.Range(1, 12).Sum(r.Fraction), 10);
        });
        Assert.Contains(crops, r => r.AnnualHarvest > 20 * r.MonthlyDemand);
        Assert.Contains(crops, r => r.AnnualHarvest < 8 * r.MonthlyDemand);
        Assert.Equal(1.0086079246, crops.Sum(r => r.AnnualHarvest) / (12 * crops.Sum(r => r.MonthlyDemand)), 8);
    }

    [Fact]
    public void BrazilianStateAccountsConsolidateAndDoNotDuplicateTransfers()
    {
        var world = February.Value;
        var states = world.Regions.Where(r => r.Id.StartsWith("BR-", StringComparison.Ordinal))
            .Select(r => r.Community!.StateBudget!).ToArray();
        Assert.Equal(27, states.Length);
        Assert.Equal(0, states.Sum(x => x.NetTransfer), 7);
        Assert.Contains(states, x => x.NetTransfer > 0);
        Assert.All(states, x =>
        {
            Assert.Equal(x.OpeningDebt + x.Borrowing - x.Repayment, x.Debt, 8);
            Assert.Equal(x.OwnReceipts + x.SharedRevenue + x.NetTransfer + x.Borrowing,
                x.Spending + x.Interest + x.Repayment, 8);
            Assert.InRange(x.InformalWork, 0, 1);
            Assert.InRange(x.Coverage, 0, 1);
        });
        var cycle = world.Countries.Single(x => x.Id == "BRA").EconomyReport!.ExportCycle!;
        Assert.True(cycle.Spread > 0 && cycle.InvestmentFactor > 0 && cycle.FlightShare > 0);
    }

    [Fact]
    public void BrazilAndParaguayShareParanaConditionsAndOnlyBillPhysicalOutput()
    {
        var grid = February.Value.Power!.Countries;
        var b = grid["BRA"];
        Assert.Equal(3, b.Basins!.Length);
        var parana = Assert.Single(b.Basins, r => r.Name == "Paraná");
        Assert.Equal(parana.Drought, Assert.Single(grid["PRY"].Basins!).Drought);
        Assert.All(b.Basins, r => Assert.Equal(r.Opening + r.Inflow, r.Release + r.Spill + r.Stored, 9));
        Assert.Equal(b.ReservoirTwh, b.Basins.Sum(r => r.Stored), 9);
        Assert.Equal(b.Plants[4].Output, b.Basins.Sum(r => r.Release), 9);
        var contract = Assert.Single(b.Contracts!, c => c.Carrier == 4 && c.Supplier == "PRY");
        Assert.Equal(240, contract.Months);
        Assert.InRange(b.Imports, 2, grid["PRY"].Exports + .1);
    }

    [Fact]
    public void BrazilianDistrictsAndPresidentialRunoffHaveSeparateMandates()
    {
        var c = February.Value.Countries.Single(x => x.Id == "BRA");
        var definition = Scenario.Countries.Single(x => x.Id == "BRA");
        var life = c.Politics!;
        var pact = life.PresidentialPact!;
        Assert.Null(c.Assembly!.Cabinet);
        Assert.Equal(c.ExecutiveCycle!.Officeholder.PartyId, pact.President);
        Assert.Equal(pact.Seats, pact.Partners.Sum(id => c.Assembly.Seats.GetValueOrDefault(id)));
        Assert.Equal(life.Regions.Length, definition.Assembly!.Map!.OpenLists!.Count);
        var (seats, ballots) = PoliticalBallots.Count(definition, c.Assembly, life, new(2002, 10, 6), false);
        Assert.Equal(513, seats.Values.Sum());
        Assert.Equal(27, ballots.Count);
        Assert.All(ballots, b => Assert.Equal(b.Turnout, b.Votes.Values.Sum()));
        Assert.Equal(70, ballots.Single(b => b.RegionId == "BR-SP").Seats!.Values.Sum());
        Assert.Equal(8, ballots.Single(b => b.RegionId == "BR-DF").Seats!.Values.Sum());
        foreach (var party in life.Parties.Where(p => p.Admitted))
            Assert.Contains(ballots, b => b.Votes.ContainsKey(party.Id));
        var first = ExecutiveCalendar.Advance(c, definition, new(2002, 10, 6));
        Assert.NotNull(first.ExecutiveCycle!.Runoff);
        Assert.Equal(new DateOnly(2002, 10, 27), first.ExecutiveCycle.NextElection);
        var second = ExecutiveCalendar.Advance(first, definition, first.ExecutiveCycle.NextElection);
        Assert.Null(second.ExecutiveCycle!.Runoff);
        Assert.Equal(new DateOnly(2003, 1, 1), second.ExecutiveCycle.PendingTransition!.Inauguration);
    }
}
