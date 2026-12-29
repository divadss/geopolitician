using System.Collections.Immutable;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Theory]
    [InlineData("CZE")]
    [InlineData("LSO")]
    public void AppointmentsOutlastANewTermOnlyWhileTheSamePartyRemainsInOffice(string id)
    {
        var on = new DateOnly(2054, 3, 1);
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var recent = RepeatedMandate(id, on);
        var life = PoliticalDirection.Close(recent, on, 42, events).Politics!;
        var office = life.Direction! with { Appointments = .7 };
        var other = life.Parties.First(p => p.Admitted && p.Id != office.Party).Id;
        var renewed = recent with { GovernmentTerm = office.Term + 1 };

        GovernmentDirection Review(string prior) => PoliticalDirection.Close(renewed with
        {
            Politics = life with { Direction = office with { Party = prior } }
        }, on.AddMonths(1), 42, events).Politics!.Direction!;

        var returned = Review(office.Party);
        Assert.Equal(renewed.GovernmentTerm, returned.Term);
        Assert.Equal(on.AddMonths(1), returned.Since);
        Assert.InRange(returned.Appointments, .63, .73);
        Assert.InRange(Review(other).Appointments, 0, .09);
        var broken = life.PartiesDetail! with
        {
            Cabinets = [life.PartiesDetail!.Cabinets[^1] with { Parties = [other] }]
        };
        var resumed = PoliticalDirection.Close(renewed with
        {
            Politics = life with { Direction = office, PartiesDetail = broken }
        }, on.AddMonths(1), 42, events);
        Assert.InRange(resumed.Politics!.Direction!.Appointments, 0, .09);
    }

    [Theory]
    [InlineData("CZE")]
    [InlineData("LSO")]
    public void AppointmentLeverageNeedsSustainedPowerAWorkingMajorityAndWeakenedOversight(string id)
    {
        var on = new DateOnly(2054, 3, 1);
        var state = PoliticalDirection.Close(RepeatedMandate(id, on), on, 42,
            ImmutableArray.CreateBuilder<WorldEvent>());
        var life = state.Politics!;
        var cabinet = life.Direction! with { Appointments = .7, Veto = false };
        var lead = cabinet.Party;
        var rival = life.Parties.First(p => p.Admitted && p.Id != lead).Id;
        var government = state.Institutions!.Government!;
        var legal = new InstitutionalWeights(10, 30, 30, 20, 10, 0, 0, 0, 0, 0);
        var actual = legal with { Courts = 12, Cabinet = 38 };
        var influence = new InstitutionalAuthority(legal, actual, default, ExecutiveRelationship.Unified,
            12, lead, lead, 0, 0, 1, 0);
        var g = government with { Influence = influence, Level = RegimeState.Liberal };
        var house = new AssemblyState(on.AddMonths(-3),
            new Dictionary<string, int> { [lead] = 60, [rival] = 40 }, [lead]);
        var country = state with
        {
            Assembly = house,
            ElectionCycle = new(on.AddMonths(-3), 4),
            Politics = life with { Direction = cabinet }
        };
        double Risk(CountryState? c = null, InstitutionalAuthority? offices = null, int months = 144) =>
            InstitutionalPressure.AppointmentLeverage(c ?? country, g with { Influence = offices ?? influence },
                lead, months);
        Assert.InRange(Risk(), .39, .41);
        Assert.Equal(0, Risk(months: 96));
        Assert.Equal(0, Risk(country with { ElectionCycle = new(house.Election, 6) }));
        Assert.Equal(0, Risk(offices: influence with { Actual = legal }));
        Assert.Equal(0, Risk(offices: influence with { Relationship = ExecutiveRelationship.Cohabitation }));
        Assert.Equal(0, Risk(country with { Assembly = house with { Caretaker = true } }));
        Assert.Equal(0, Risk(country with
        {
            Assembly = house with
            {
                Seats = new Dictionary<string, int> { [lead] = 50, [rival] = 50 }
            }
        }));
        Assert.Equal(0, Risk(country with { Politics = life with { Direction = cabinet with { Veto = true } } }));
        Assert.Equal(0, Risk(country with { Politics = life with { Direction = cabinet with { Appointments = 0 } } }));
    }
}
