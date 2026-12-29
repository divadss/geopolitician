using System.Text.Json;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Theory]
    [InlineData("CZE")]
    [InlineData("LSO")]
    public void ExecutiveCompetitionRequiresAnAlternativeOnTheSeparatePresidentialBallot(string id)
    {
        var c = CertifiedChamber(id);
        var life = c.Politics!;
        var on = c.Assembly!.Election.AddMonths(3);
        var party = life.Parties.First(p => p.Admitted);
        var first = on.AddYears(-4);
        var holder = new ExecutiveOfficeholder(party.Leader.Name, first, 1, party.Id, party.Name);
        var rules = new ExecutiveElectionLaw("President", 4, 2, first.AddYears(-4), first,
            first.AddMonths(1), on.DayOfWeek, 1, holder, "", "", "", "");
        var definition = Scenario.Countries.Single(d => d.Id == id) with { ExecutiveElectionLaw = rules };
        var order = c.Institutions!.Government!;
        var direct = order with
        {
            System = RegimeState.Presidential,
            Level = RegimeState.Restricted,
            Presidency = null,
            Charter = order.Charter! with { Executive = ExecutiveModel.Presidential, Head = HeadSelection.Popular }
        };
        var limited = life with
        {
            Parties = [.. life.Parties.Select(p => p with { Admitted = p.Id == party.Id })]
        };
        var ready = WithOrder(c with { ExecutiveCycle = new(holder, first, on) }, direct);
        Assert.True(RegimeCalendar.ContestedMandate(ready, direct, on));
        var election = ExecutiveCalendar.Advance(ready with { Politics = limited }, definition, on);
        var only = election.ExecutiveCycle!;
        Assert.Equal(on, only.LastElection);
        Assert.True(only.Unopposed);
        Assert.True(JsonSerializer.Deserialize<ExecutiveCycle>(JsonSerializer.Serialize(only))!.Unopposed);
        // Returning opponents may contest the *next* ballot. The previous
        // legislature's roll-call cannot replace a presidential challenger.
        Assert.False(RegimeCalendar.ContestedMandate(election with { Politics = life }, direct, on));
        var parliamentary = direct with { Charter = order.Charter };
        Assert.True(RegimeCalendar.ContestedMandate(election with { Politics = life }, parliamentary, on));
        var reopened = ExecutiveCalendar.Advance(ready with
        {
            ExecutiveCycle = ready.ExecutiveCycle! with { Unopposed = true }
        }, definition, on);
        Assert.Equal(on, reopened.ExecutiveCycle!.LastElection);
        Assert.False(reopened.ExecutiveCycle.Unopposed);
        Assert.True(RegimeCalendar.ContestedMandate(reopened, direct, on));

        var charter = direct with
        {
            NewConstitution = true,
            PartyTerms = 1,
            Elections = new(4, 5, 2, new("Largest remainder", 200)),
            Presidency = new(party.Id, first, on, 1)
        };
        var fresh = WithOrder(c with { Politics = limited, ExecutiveCycle = null }, charter);
        var appointed = CharterBallot.Hold(fresh, charter, on, null);
        var result = appointed.Institutions!.Government!;
        Assert.True(result.Presidency!.Unopposed);
        Assert.False(RegimeCalendar.ContestedMandate(appointed with { Politics = life }, result, on));
        var contested = CharterBallot.Hold(fresh with { Politics = life }, charter with
        {
            Presidency = charter.Presidency! with { Unopposed = true }
        }, on, null);
        Assert.False(contested.Institutions!.Government!.Presidency!.Unopposed);
        Assert.True(RegimeCalendar.ContestedMandate(contested, contested.Institutions.Government, on));
    }

    [Fact]
    public void ExecutiveCompetitionCountsJointListsOnceAndLeavesMissingResultsUnknown()
    {
        var charter = RegimeCountry("CZE").Institutions!.Government!.Charter! with
        {
            Sharing = new(Alliances: [new("shared", ["one", "two"])])
        };
        Assert.False(ElectionField.Unopposed(charter, []));
        Assert.True(ElectionField.Unopposed(charter, ["one", "two"]));
        Assert.False(ElectionField.Unopposed(charter, ["one", "three"]));
        Assert.False(ElectionField.Unopposed(null, ["one", "two"]));
    }
}
