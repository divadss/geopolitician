using System.Text.Json;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    private static CountryState DistrictElectorate(string id)
    {
        var c = NegotiatingAuthority(id);
        var life = c.Politics!;
        var on = c.Institutions!.Government!.Reviewed;
        var order = c.Institutions.Government with
        {
            Since = on.AddMonths(-18),
            EmergencyMonths = 18,
            CalmMonths = 8,
            NegotiationMonths = 0,
            Protest = 0,
            Districts = [],
            TransitionTerm = null,
            Polling = null
        };
        var unit = life.Regions[0] with
        {
            Eligible = 100,
            Authority = 85,
            Turnout = 72,
            RegionalVote = new(on.AddYears(-1))
        };
        return WithOrder(c, order) with
        {
            Society = c.Society! with { Administration = 18 },
            Politics = life with
            {
                Regions = [unit with { Id = "south" }, unit with { Id = "capital", Eligible = 400 },
                    unit with { Id = "north" }]
            }
        };
    }

    [Theory]
    [InlineData("CZE")]
    [InlineData("IRL")]
    public void BallotAssistanceNeedsTwoMajoritiesAndOnlyProvidesAccessToAnActualVote(string id)
    {
        var c = DistrictElectorate(id);
        var life = c.Politics!;
        var g = c.Institutions!.Government!;
        Assert.Equal(ProvisionalStage.Capacity, CivilSettlement.Stage(c, g));
        Assert.True(BallotAssistance.CanOrganize(c, g));
        var small = RegimeCalendar.ConsultDistricts(life, g, key => key.EndsWith("/capital", StringComparison.Ordinal) ? 1 : 0);
        Assert.Equal(new CouncilAgreement(3, 2, 600, 200), small.Tally(life, g));
        Assert.False(small.Supports(c, g));
        var capital = RegimeCalendar.ConsultDistricts(life, g, key => key.EndsWith("/capital", StringComparison.Ordinal) ? 0 : 1);
        Assert.Equal(new CouncilAgreement(3, 1, 600, 400), capital.Tally(life, g));
        Assert.False(capital.Supports(c, g));
        var yes = RegimeCalendar.ConsultDistricts(life, g, key => key.EndsWith("/north", StringComparison.Ordinal) ? 1 : 0);
        var signed = g with { Polling = yes };
        Assert.Equal(new CouncilAgreement(3, 2, 600, 500), yes.Tally(life, g));
        Assert.True(yes.Supports(c, signed));
        Assert.Equal(ProvisionalStage.PublicVote, CivilSettlement.Stage(c, signed));
        Assert.Equal(ProvisionalStage.NoDelegates, CivilSettlement.Stage(c with { Assembly = null }, signed));
        Assert.Equal(RegimeState.Interim, signed.Authority);
        Assert.True(signed.Suspended);
        Assert.False(signed.PermitsElections(c));
        var loaded = JsonSerializer.Deserialize<RegimeState>(JsonSerializer.Serialize(signed))!;
        Assert.Null(CivilSettlement.Barrier(c, loaded));
        var shifted = life.Regions.SetItem(2, life.Regions[2] with { Eligible = 700 });
        Assert.False(yes.Supports(c with { Politics = life with { Regions = shifted } }, loaded));
        var occupied = signed with
        {
            Districts = [new("capital", LocalRule.Foreign, "occupation", g.Reviewed, 1, 1, 1)]
        };
        Assert.False(yes.Supports(c, occupied));
        Assert.False(yes.Supports(c, signed with { Authority = RegimeState.Junta }));
        Assert.False(yes.Supports(c, signed with { EmergencyMonths = 11 }));
        Assert.False(yes.Supports(c, signed with { CalmMonths = 5 }));
        Assert.False(yes.Supports(c, signed with { StrikeMonths = 1 }));
        Assert.False(yes.Supports(c, signed with { RivalControl = 35 }));
        Assert.False(yes.Supports(c with { Society = c.Society! with { Administration = 10 } }, signed));
        Assert.True(yes.Supports(c, signed with { Reviewed = g.Reviewed.AddMonths(11), CalmMonths = 19 }));
        Assert.False(yes.Supports(c, signed with { Reviewed = g.Reviewed.AddMonths(12), CalmMonths = 20 }));
        Assert.False(yes.Supports(c, signed with { Reviewed = g.Reviewed.AddMonths(7), CalmMonths = 6 }));
        Assert.False(yes.Supports(c, signed with { Since = g.Reviewed.AddDays(1) }));
    }

    [Theory]
    [InlineData("CZE")]
    [InlineData("IRL")]
    public void BallotAssistanceEndsIfAccessIsLostOrAdministrationRecovers(string id)
    {
        var c = DistrictElectorate(id);
        var g = c.Institutions!.Government!;
        var agreement = RegimeCalendar.ConsultDistricts(c.Politics!, g, _ => 0);
        var covered = WithOrder(c, g with { Polling = agreement });
        var conflict = ReviewOrder(covered, new(Army: false, Fighting: true));
        Assert.Null(conflict.Institutions!.Government!.Polling);
        Assert.True(conflict.Institutions.Government.Suspended);
        Assert.Equal(0, conflict.Institutions.Government.CalmMonths);
        var service = covered with { Society = c.Society! with { Administration = 32 } };
        Assert.Null(ReviewOrder(service, new(Army: false, Fighting: false)).Institutions!.Government!.Polling);
    }
}
