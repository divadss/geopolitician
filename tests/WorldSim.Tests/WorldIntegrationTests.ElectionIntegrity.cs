using System.Collections.Immutable;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    private static CountryState ElectoralAdministration(double freedom, double bias = 0, int months = 36,
        ExecutiveRelationship relationship = ExecutiveRelationship.Unified)
    {
        var c = RegimeCountry("CZE");
        var institutions = c.Institutions!;
        var order = institutions.Government!;
        var axes = institutions.Practice.Axes with
        {
            Competition = freedom,
            CivilLiberties = freedom,
            ExecutiveChecks = freedom
        };
        var lead = c.Assembly!.Cabinet![0];
        return c with
        {
            Assembly = c.Assembly with { Caretaker = false },
            Politics = c.Politics! with { Direction = null },
            Institutions = institutions with
            {
                Practice = institutions.Practice with { Axes = axes },
                Government = order with
                {
                    ElectoralBias = bias,
                    Influence = order.Influence! with { CabinetParty = lead, Relationship = relationship, Months = months }
                }
            }
        };
    }

    private static ImmutableArray<PoliticalParty> TestCount(CountryState c, bool admit = true,
        double media = 80, double competition = 30)
    {
        var life = c.Politics!;
        var power = life.Power with { Competition = competition, MediaControl = media };
        var roster = life.Parties.Take(3).ToArray();
        roster[0] = roster[0] with { Id = RegimeCountry("CZE").Assembly!.Cabinet![0], Admitted = admit };
        roster[1] = roster[1] with { Id = "challenger", Admitted = true };
        roster[2] = roster[2] with { Id = "third", Admitted = true };
        return PoliticalMonth.BallotWeights(c, [.. roster], [30, 45, 25], power, life.System, _ => .5);
    }

    [Fact]
    public void ElectionIntegritySeparatesVoterSupportSurveyPressureAndCertification()
    {
        var fair = TestCount(ElectoralAdministration(100), competition: 100);
        var open = TestCount(ElectoralAdministration(90), competition: 90);
        var freeMedia = TestCount(ElectoralAdministration(30, 20), media: 0);
        var captured = TestCount(ElectoralAdministration(20, 20));
        Assert.Equal(30, fair[0].Official, 8);
        Assert.Equal(30, fair[0].Poll, 8);
        Assert.True(open[0].Poll > open[0].Official);
        Assert.InRange(open[0].Official, 30, 30.1);
        Assert.Equal(30, freeMedia[0].Poll, 8);
        Assert.True(freeMedia[0].Official > 30);
        Assert.True(captured[0].Official > freeMedia[0].Official);
        Assert.True(captured[0].Poll > open[0].Poll);
        foreach (var poll in new[] { fair, open, freeMedia, captured })
        {
            Assert.Equal(100, poll.Sum(p => p.Official), 8);
            Assert.Equal(100, poll.Sum(p => p.Poll), 8);
            Assert.Equal(30, poll[0].Support);
            Assert.Equal(45, poll[1].Support);
        }
    }

    [Fact]
    public void ElectionIntegrityKeepsAdvantagesAwayFromAnUnrelatedChallenger()
    {
        var state = ElectoralAdministration(10, 30);
        var chamber = state.Assembly!;
        var caretaker = state with { Assembly = chamber with { Caretaker = true, Cabinet = null } };
        var absent = state with { Assembly = chamber with { Cabinet = ["other"] } };
        var outgoing = state with { Assembly = chamber with { Caretaker = true, OutgoingSince = state.Politics!.AsOf } };
        var suspended = WithOrder(state, state.Institutions!.Government! with { Authority = RegimeState.Interim });
        foreach (var c in new[] { caretaker, absent, outgoing, suspended })
        {
            var poll = TestCount(c);
            Assert.Equal(45, poll[1].Official, 8);
            Assert.Equal(45, poll[1].Poll, 8);
        }
        var excluded = TestCount(state, admit: false);
        Assert.Equal(0, excluded[0].Official);
        Assert.Equal(45d / 70 * 100, excluded[1].Official, 8);
        Assert.Equal(45, excluded[1].Poll, 8);
    }

    [Fact]
    public void ElectionIntegrityDoesNotCarryThePreviousLeadershipIntoACreditAdjustment()
    {
        var c = ElectoralAdministration(10, 25);
        var life = c.Politics!;
        var order = c.Institutions!.Government!;
        var party = life.Parties.First(x => x.Id == c.Assembly!.Cabinet![0]);
        var old = RegimeCountry("CZE").Politics!.Direction! with { Party = "other", Appointments = 1 };
        var changed = c with { Politics = life with { Direction = old } };
        var power = life.Power with { Competition = 10, MediaControl = 70 };
        var rival = life.Parties.First(p => p.Admitted && p.Id != party.Id);
        var result = PoliticalMonth.BallotWeights(changed, [party, rival], [49, 51], power, life.System);
        Assert.Equal(49, result[0].Official, 8);
        var newStaff = changed with { Politics = life with { Direction = old with { Party = party.Id, Appointments = 0 } } };
        var loyal = changed with { Politics = life with { Direction = old with { Party = party.Id } } };
        var withNewStaff = ElectionIntegrity.For(newStaff, power, party.Id);
        var withLoyalists = ElectionIntegrity.For(loyal, power, party.Id);
        Assert.True(withNewStaff.Certification < withLoyalists.Certification);
        Assert.Equal(default, ElectionIntegrity.For(WithOrder(loyal, order with
        {
            Influence = order.Influence! with { Relationship = ExecutiveRelationship.Collective }
        }), power, party.Id));
    }

    [Fact]
    public void ElectionIntegrityRespondsToAppointmentsHandoverAndDividedAuthority()
    {
        var state = ElectoralAdministration(20, 20);
        var order = state.Institutions!.Government!;
        var old = WithOrder(state, order with
        {
            Influence = order.Influence! with { CabinetParty = "previous" }
        });
        var newCabinet = TestCount(ElectoralAdministration(20, 20, 1));
        var divided = TestCount(ElectoralAdministration(20, 20, relationship: ExecutiveRelationship.Cohabitation));
        var unified = TestCount(state);
        Assert.Equal(30, TestCount(old)[0].Official, 8);
        Assert.True(newCabinet[0].Official > 30);
        Assert.True(divided[0].Official > newCabinet[0].Official);
        Assert.True(unified[0].Official > divided[0].Official);
    }
}
