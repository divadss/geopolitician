using WorldSim.Core;
using WorldSim.Simulation;
using static WorldSim.Core.RegimeState;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    private static CountryState RepeatedMandate(string id, DateOnly on)
    {
        var c = RegimeCountry(id);
        var life = c.Politics!;
        var party = life.Parties[0].Id;
        var ally = life.Parties[1].Id;
        return c with
        {
            Assembly = c.Assembly! with { Cabinet = [party], Caretaker = false, Provisional = false },
            Politics = life with
            {
                PartiesDetail = life.PartiesDetail! with
                {
                    Cabinets = [
                        new(on.AddYears(-16), 1, "Coalition", [ally, party], null),
                        new(on.AddYears(-12), 2, "Coalition", [party, ally], null),
                        new(on.AddYears(-8), 3, "Single party", [party], null),
                        new(on.AddYears(-4), 4, "Coalition", [party, ally], null),
                        new(on.AddMonths(-2), 5, "Single party", [party], null)]
                }
            }
        };
    }

    [Theory]
    [InlineData("CZE")]
    [InlineData("LSO")]
    public void IncumbencySurvivesRenewalButNotAChangeInLeadingPartyOrLossOfOffice(string id)
    {
        var on = new DateOnly(2054, 3, 1);
        var c = RepeatedMandate(id, on);
        var lead = PoliticalMonth.IncumbentId(c)!;
        var life = c.Politics!;
        var g = c.Institutions!.Government!;
        var power = life.Power with { Competition = 80, MediaControl = 10, Approval = 65 };
        Assert.Equal(144, Incumbency.Months(c, lead, on));
        Assert.Equal(0, Incumbency.Months(c, life.Parties[1].Id, on));
        Assert.Equal(0, Incumbency.Months(c with { Assembly = c.Assembly! with { Caretaker = true } }, lead, on));
        Assert.Equal(0, Incumbency.Months(WithOrder(c, g with { Authority = Junta }), lead, on));
        var records = life.PartiesDetail!;
        var other = records.Cabinets[0] with { Since = on.AddMonths(-3) };
        var switched = c with
        {
            Politics = life with
            {
                PartiesDetail = records with { Cabinets = [records.Cabinets[1], other, records.Cabinets[^1]] }
            }
        };
        Assert.Equal(2, Incumbency.Months(switched, lead, on));
        Assert.Equal(0, Incumbency.Fatigue(switched, power, on, lead, true));
        Assert.Equal(0, Incumbency.Fatigue(c, power, on, lead, false));
        Assert.Equal(0, Incumbency.Fatigue(c, power with { Competition = 16 }, on, lead, true));
        var fatigue = Incumbency.Fatigue(c, power, on, lead, true);
        Assert.InRange(fatigue, 1, 32);
        Assert.True(Incumbency.Fatigue(c, power with { Approval = 25 }, on, lead, true) > fatigue);
        Assert.True(Incumbency.Fatigue(c, power with { MediaControl = 75 }, on, lead, true) < fatigue);
    }

    [Theory]
    [InlineData("CZE")]
    [InlineData("LSO")]
    public void InstitutionalPressureFollowsCivilOrganizationAndTenureWithoutSchedulingTransitions(string id)
    {
        var on = new DateOnly(2054, 3, 1);
        var c = RepeatedMandate(id, on);
        var life = c.Politics!;
        var leader = life.Parties[0];
        var g = c.Institutions!.Government! with
        {
            Organization = 40,
            Protest = 12,
            Level = Liberal,
            ElectoralBias = 0
        };
        var power = life.Power with { ReformPressure = 45 };
        InstitutionalPressure At(RegimeState order, PoliticalParty? party = null, double contested = 1)
            => InstitutionalPressure.Assess(WithOrder(c, order), order, power, party, on, contested, 10);
        Assert.True(At(g, leader).Consolidation > At(g, life.Parties[1]).Consolidation);
        Assert.Equal(At(g).Consolidation, At(g, life.Parties[1]).Consolidation);
        var restricted = g with { Level = Restricted };
        Assert.True(At(restricted with { ElectoralBias = 14 }).Opening > At(restricted).Opening);
        Assert.True(At(restricted with { Level = Closed }, contested: 1.5).Opening >
            At(restricted with { Level = Closed }, contested: .77).Opening);
        Assert.Equal(new InstitutionalPressure(0, 0), At(g with { Authority = Junta }, leader));
    }
}
