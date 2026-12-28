using System.Collections.Immutable;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void HimalayanTrafficCannotBypassTheIndianBorder()
    {
        var world = February.Value;
        var trade = new InlandTrade(Scenario);
        var country = world.Countries.Single(c => c.Id == "BTN");
        var civic = country.Society!.Civic!;
        CountryState Set(double border) => country with
        {
            Society = country.Society with
            {
                Civic = civic with { Relations = [new("IND", true, 1, 1, 0, border, true, 0, 0, 1)] }
            }
        };
        Assert.Contains("Kolkata", trade.Gateway(world, "BTN")!.Value.Port);
        Assert.Equal(.35, InlandTrade.CorridorAccess(world, Set(.35), "IND"));
        Assert.Equal(0, InlandTrade.CorridorAccess(world, Set(0), "BGD"));
        Assert.Equal(0, trade.Gateway(world with { Countries = world.Countries.Replace(country, Set(0)) }, "BTN")!.Value.Availability);
        Assert.False(trade.Overseas("BTN", "IND"));
        var closed = country.Development! with { Rural = country.Development.Rural! with { TransitAvailability = 0 } };
        Assert.Equal(0, InlandTrade.Factor(country with { Development = closed }, country));
    }

    [Fact]
    public void HimalayanProjectsAndPowerAreSettledOnce()
    {
        var world = February.Value;
        var definition = Scenario.Countries.Single(c => c.Id == "BTN");
        var country = world.Countries.Single(c => c.Id == "BTN");
        var india = world.Countries.Single(c => c.Id == "IND");
        Assert.InRange(definition.OpeningDemand!.InvestmentShare, .52, .53);
        var programs = india.Progress!.Finance.Programs.Where(p => p.Recipient == "BTN").ToArray();
        var works = Assert.Single(programs, p => p.Purpose == "Infrastructure" && p.Organization == "Development partnership");
        Assert.Equal(works.GrantUsd + works.DisbursedUsd, country.Progress!.Finance.ProjectFundingUsd, 7);
        Assert.True(works.DisbursedUsd > 0);
        Assert.Equal(works.OutstandingUsd, works.DisbursedUsd);
        // The voted programme and project grants already exhaust the ODA
        // envelope. Financing for the power projects is a separate loan.
        Assert.Equal("IND", country.Budget!.CompactSponsor);
        Assert.Equal(800d / 12, country.Budget.CompactGrants, 5);
        Assert.Equal(0, country.Budget.CompactProjects);
        Assert.Equal(india.Budget!.CompactContribution, country.Budget.CompactGrants, 5);
        Assert.Equal(0, country.Progress.Finance.AidUsd, 6);
        Assert.Equal(.16 * country.Development!.Observation.NominalOutputUsd, works.DisbursedUsd, 6);
        Assert.InRange(country.Progress.LifeExpectancy, 61, 63);
        var buyer = world.Power!.Countries["IND"];
        var contract = Assert.Single(buyer.Contracts!, c => c.Carrier == 4 && c.Supplier == "BTN");
        Assert.Equal(240, contract.Months);
        Assert.True(contract.Minimum > 0);
        Assert.Equal(12, Enumerable.Range(1, 12).Sum(PowerMarket.Flow), 6);
        Assert.True(PowerMarket.Flow(7) > PowerMarket.Flow(1));
        var regions = world.Regions.Where(r => definition.Regions.Any(d => d.Id == r.Id)).ToArray();
        Assert.True(regions.Sum(r => r.Accounts!.Production.RealElectricity) > 0);
        foreach (var region in regions)
            Assert.Equal(region.Accounts!.Production.Gdp, region.Accounts.Expenditure.Gdp, 6);
    }

    [Fact]
    public void RoyalCharterPausesInACrisisAndLeadsToAnElectedCabinet()
    {
        var world = February.Value;
        var definition = Scenario.Countries.Single(c => c.Id == "BTN");
        var country = world.Countries.Single(c => c.Id == "BTN");
        var power = country.Politics!.Power;
        Assert.Equal("Hereditary monarchy", power.Regime);
        Assert.Equal(44, power.Leader.Age);
        Assert.Contains(power.Blocs, b => b.Name == "Monastic community");
        Assert.Equal(150, country.Assembly!.Seats.Values.Sum());
        var date = new DateOnly(2001, 9, 1);
        Assert.Equal(power.CharterMonths, RoyalReform.Advance(power with { CrisisMonths = 1 }, country.Institutions!, date).Item1.CharterMonths);
        var regions = definition.Regions.Select(r => (r, world.Regions.First(x => x.Id == r.Id), r.Population)).ToArray();
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        for (var today = date; today < date.AddYears(8); today = today.AddDays(1))
        {
            country = ElectionCalendar.Advance(country, definition, today, events);
            if (today.Day == 1) country = new PoliticalMonth(definition, country, today, 2000, events).Close(regions);
            if (country.Politics!.Power.CharterAdopted != null && country.Assembly!.Pending != null) break;
        }
        Assert.NotNull(country.Politics!.Power.CharterAdopted);
        Assert.Equal("Constitutional monarchy", country.Politics.Power.Regime);
        Assert.Equal(150, country.Assembly!.Seats.Values.Sum());
        Assert.NotEmpty(country.Assembly.Ballots!);
        var transferred = country.Politics.WithParties(definition with { Id = "AAA" });
        Assert.Equal(country.Politics.Power.CharterAdopted.Value.AddMonths(3), transferred.ElectionLaw!.FirstElection);
        Assert.NotNull(country.Assembly.Pending);
        var charter = country.Institutions!.Government!;
        Assert.True(charter.Charter!.Confidence);
        Assert.Equal(ExecutiveModel.Parliamentary, charter.Charter.Executive);
        Assert.Equal(definition.Charter!.Crown, charter.Charter.Crown);
        var older = WithOrder(country, charter with { Charter = definition.Charter });
        var restored = ElectionCalendar.Restore(older, definition, country.Assembly.Election, null);
        Assert.Equal(charter.Charter, restored.Institutions!.Government!.Charter);
        var missing = WithOrder(country, charter with { Charter = null });
        var recovered = ElectionCalendar.Restore(missing, definition, country.Assembly.Election, null);
        Assert.Equal(charter.Charter, recovered.Institutions!.Government!.Charter);
        Assert.Equal(ExecutiveModel.Royal, definition.Charter.Executive);
        var later = WithOrder(older, older.Institutions!.Government! with { Since = country.Assembly.Election });
        Assert.Equal(ExecutiveModel.Royal,
            ElectionCalendar.Restore(later, definition, country.Assembly.Election, null).Institutions!.Government!.Charter!.Executive);
        Assert.True(CabinetSurvival.CanAppoint(restored, definition, restored.Assembly!, country.Assembly.Pending));
        var appointed = ElectionCalendar.Advance(country, definition, country.Assembly.Pending.Date, events);
        Assert.Equal(country.ParliamentaryOffices!.HeadOfState.Name, appointed.ParliamentaryOffices!.HeadOfState.Name);
        Assert.NotNull(appointed.ParliamentaryOffices.HeadOfGovernment.Name);
        Assert.NotEmpty(appointed.Assembly!.Cabinet!);
        Assert.Equal(appointed.NextElection, ElectionCalendar.Restore(appointed, definition, appointed.Assembly.Election, null).NextElection);
    }
}
