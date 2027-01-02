using System.Text.Json;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void SwissOpeningDistributesNationalAccountsAndLandWithoutAddingWorkersOrFood()
    {
        var country = Scenario.Countries.Single(c => c.Id == "CHE");
        var regions = country.Regions;
        Assert.Equal(26, regions.Length);
        Assert.All(regions, r => Assert.True(RegionalProfile.For(r.Id)?.Farm > 0));
        Assert.True(regions.Select(r => RegionalProfile.Specialization(r.Id)).Distinct().Count() >= 7);
        Assert.True(regions.Max(r => r.MonthlyOutputMillions / r.Population) >
            2 * regions.Min(r => r.MonthlyOutputMillions / r.Population));
        var workforce = regions.Sum(r => r.Population) * country.Opening!.LaborForceShare;
        Assert.Equal(workforce, regions.Sum(r => r.Population * r.Opening!.LaborForceShare), 4);
        Assert.Equal(workforce * country.Opening.Employment,
            regions.Sum(r => r.Population * r.Opening!.LaborForceShare * r.Opening.Employment), 4);
        var crops = Scenario.FoodMarket!.Regions.Where(r => r.RegionId.StartsWith("CH-", StringComparison.Ordinal)).ToArray();
        Assert.Equal(26, crops.Length);
        Assert.Equal(.59 * 12 * crops.Sum(r => r.MonthlyDemand), crops.Sum(r => r.AnnualHarvest), 5);
        Assert.All(crops, r => Assert.Equal(1d, Enumerable.Range(1, 12).Sum(r.Fraction), 10));
        Assert.True(crops.Select(c => c.HarvestMonth).Distinct().Count() > 1);
    }

    [Fact]
    public void NationalCouncilUsesCantonBallotsAndRotatesTheChairWithoutNames()
    {
        var definition = Scenario.Countries.Single(c => c.Id == "CHE");
        var state = February.Value.Countries.Single(c => c.Id == "CHE");
        var life = state.Politics!;
        Assert.Equal(7, life.Ministers.Length);
        Assert.Equal([1, 2, 2, 2], life.Ministers.GroupBy(m => m.Party).Select(g => g.Count()).Order().ToArray());
        Assert.Equal("Swiss People's Party", state.NationalOffice!.Affiliation);
        Assert.Null(state.NationalOffice.Name);
        var next = ClosePoliticalMonth(state, definition, new(2001, 1, 1));
        Assert.Equal("Social Democratic Party of Switzerland", next.NationalOffice!.Affiliation);
        Assert.Null(next.NationalOffice.Name);
        Assert.Equal(state.GovernmentTerm, next.GovernmentTerm);
        Assert.Equal(SwissInstitutions.Chair(life.Ministers, 2000), SwissInstitutions.Chair(life.Ministers, 2105));
        Assert.Equal(23, life.Regions.Sum(c => CivicCalendar.Weight(definition.Charter!.Civic!, c.Id)));
        Assert.True(life.System.Preferential);
        var (seats, ballots) = PoliticalBallots.Count(definition, state.Assembly!, life, new(2003, 10, 19), false);
        Assert.Equal(200, seats.Values.Sum());
        Assert.Equal(26, ballots.Count);
        Assert.All(ballots, b =>
        {
            Assert.True(b.Seats!.Values.Sum() >= 1);
            Assert.Equal(b.Turnout, b.Votes.Values.Sum());
        });
        Assert.Equal(200, ballots.Sum(b => b.Seats!.Values.Sum()));
        var law = definition.ElectionLaw!;
        Assert.Equal(new DateOnly(2007, 10, 21), ElectionCalendar.ProjectPolling(2007, law.PollingMonth!.Value,
            law.PollingWeekday, law.PollingWeek, law.PollingStartDay));
    }

    [Fact]
    public void DelayedReferendumCanSettleAfterAListLosesAllItsSeats()
    {
        Assert.False(CivicCalendar.Accepted(55, 11.5, 23, true));
        Assert.False(CivicCalendar.Accepted(50, 16, 23, true));
        Assert.True(CivicCalendar.Accepted(51, 12, 23, true));
        Assert.True(CivicCalendar.Accepted(51, 9, 23, false));
        var definition = Scenario.Countries.Single(c => c.Id == "CHE");
        var state = February.Value.Countries.Single(c => c.Id == "CHE");
        var end = new DateOnly(2000, 3, 1);
        var division = state.Assembly!.Seats.ToDictionary();
        var seats = division.ToDictionary();
        seats["CH5"] += seats["CH12"];
        seats.Remove("CH12");
        var bill = new Bill("Tax reform", end.AddDays(-130), null, 130, 200, "Public consultation", 0,
            Division: division)
        { PublicVote = new("Optional referendum", end, 58000) };
        var snapshot = JsonSerializer.Deserialize<Bill>(JsonSerializer.Serialize(bill))!;
        var next = ClosePoliticalMonth(state with
        {
            Assembly = state.Assembly with { Seats = seats },
            Politics = state.Politics! with { Bills = [snapshot] }
        }, definition, end);
        var settled = next.Politics!.Bills.Single(b => b.Title == "Tax reform");
        Assert.Equal(end, settled.Decided);
        Assert.Equal(23, settled.PublicVote!.CantonsTotal);
        Assert.Equal(settled.Referendum > 50 ? "Adopted" : "Rejected", settled.Status);
    }

    [Fact]
    public void NeutralCountriesRequireDomesticMandateAndMilitiaUsesFiniteReserves()
    {
        foreach (var id in new[] { "CHE", "AUT", "IRL" })
        {
            var country = February.Value.Countries.Single(c => c.Id == id);
            Assert.False(CollectiveDefense.CanCommit(country));
            Assert.True(CollectiveDefense.CanCommit(country with { Politics = country.Politics! with { DefenseMandate = true } }));
        }
        var army = Scenario.Security!.Defense.Single(d => d.CountryId == "CHE");
        Assert.True(army.Mobilization!.MonthlyCallups > 10000);
        Assert.True(army.Reserves >= army.Mobilization.MonthlyCallups);
    }

    [Fact]
    public void AlpineMarketsUseBothDirectionsWaterStorageAndBalancedLocalLedgers()
    {
        var power = February.Value.Power!.Countries["CHE"];
        Assert.InRange(power.ReservoirTwh, 0, 8.8);
        Assert.True(power.Imports > 0 && power.Exports > 0);
        var budget = new StateBudget(90, 10, 0, 0, 0, 0, 0, 0, 100, 0, 0, 1);
        Assert.True(AlpineEconomy.Tax(.2, budget) < AlpineEconomy.Tax(.2, budget with { Interest = 12 }));
        Assert.Equal(.2, AlpineEconomy.Tax(.2, null));
        Assert.True(AlpineEconomy.Elasticity("Tourism") > AlpineEconomy.Elasticity("Pharmaceuticals"));
        Assert.True(AlpineEconomy.HavenDemand(.12, .6, .9) > AlpineEconomy.HavenDemand(.12, 0, .9));
        foreach (var r in February.Value.Regions.Where(r => r.Id.StartsWith("CH-", StringComparison.Ordinal)))
        {
            var ledger = r.Community!.StateBudget!;
            Assert.Equal(ledger.OpeningDebt + ledger.Borrowing - ledger.Repayment, ledger.Debt, 6);
            Assert.Equal(ledger.OwnReceipts + ledger.SharedRevenue + ledger.NetTransfer + ledger.Borrowing -
                ledger.Interest - ledger.Repayment, ledger.Spending, 6);
        }
    }
}
