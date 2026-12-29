using System.Collections.Immutable;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    private static CountryState CharterSponsor(string id)
    {
        var c = DistrictElectorate(id);
        var life = c.Politics!;
        var order = c.Institutions!.Government!;
        var on = order.Reviewed;
        var party = life.Parties[0].Id;
        var power = life.Power with { ReformPressure = 60, CrisisMonths = 0, Blocs = [] };
        var congress = ExecutiveCommittee.Opening(ExecutiveCommittee.Collective, party, on.AddYears(-8),
            on, power, 55) with
        { Seats = 11, ReformSeats = 7, Congress = on.AddMonths(-2) };
        var g = order with
        {
            Level = RegimeState.Closed,
            Authority = RegimeState.Civil,
            GoverningParty = null,
            Charter = new(ExecutiveModel.Party, HeadSelection.PartyCongress, 60),
            Committee = congress,
            Cooldown = 0,
            LastConvention = null,
            Organization = 30,
            RivalControl = 0,
            StrikeMonths = 0
        };
        return WithOrder(c, g) with
        {
            Society = c.Society! with { Administration = 55 },
            Assembly = null,
            Politics = life with { Power = power }
        };
    }

    [Theory]
    [InlineData("CZE")]
    [InlineData("IRL")]
    public void CharterInitiativeNeedsRecentMajorityUnpurgedLeadershipAndReachableVoters(string id)
    {
        var c = CharterSponsor(id);
        var g = c.Institutions!.Government!;
        var council = g.Committee!;
        var on = g.Reviewed;
        var life = c.Politics!;
        double Support(RegimeState order, CountryState? country = null) =>
            InstitutionalPressure.CharterInitiative(country ?? c, order, life.Power, on);
        Assert.Equal(7d / 11, Support(g), 8);
        Assert.Equal(0, Support(g with { Committee = council with { ReformSeats = 5 } }));
        Assert.Equal(0, Support(g with { Committee = council with { LastPurge = council.Congress } }));
        Assert.Equal(0, Support(g with { Committee = council with { Congress = on.AddYears(-1) } }));
        Assert.Equal(0, Support(g with { Committee = council with { Vacancy = 1 } }));
        Assert.Equal(0, Support(g with { LastConvention = on.AddYears(-6) }));
        Assert.Equal(0, Support(g with { Authority = RegimeState.Junta }));
        Assert.Equal(0, Support(g with { Level = RegimeState.Restricted }));
        Assert.Equal(0, Support(g, c with
        {
            Politics = life with { Regions = [.. life.Regions.Select(d => d.Id == "capital" ? d with { Turnout = 10 } : d)] }
        }));
    }

    [Theory]
    [InlineData("CZE")]
    [InlineData("IRL")]
    public void CharterInitiativeDuringAStalemateNeedsOrganizedCivilianSupport(string id)
    {
        var c = CharterSponsor(id);
        var g = c.Institutions!.Government! with { Committee = null };
        var group = new PowerBloc("Regional administrations", 25, 20, 100, 0, "");
        var demand = c.Politics!.Power with { CrisisMonths = 4, Pillar = "Party", Blocs = [group] };
        double Support(PowerBalance b, RegimeState? ruling = null) =>
            InstitutionalPressure.CharterInitiative(c, ruling ?? g, b, g.Reviewed);
        Assert.Equal(1, Support(demand));
        Assert.Equal(0, Support(demand with { CrisisMonths = 3 }));
        Assert.Equal(0, Support(demand with { Blocs = ImmutableArray<PowerBloc>.Empty }));
        Assert.Equal(0, Support(demand with { Blocs = [group with { Name = "Security services" }] }));
        Assert.Equal(0, Support(demand with { Blocs = [group with { Name = demand.Pillar }] }));
        Assert.Equal(0, Support(demand with { Blocs = [group with { Loyalty = 55 }] }));
        Assert.Equal(0, Support(demand, g with { Organization = 9 }));
        Assert.Equal(0, Support(demand with { ReformPressure = 15 }));
    }
}
