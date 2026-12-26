using System.Text.Json;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Theory]
    [InlineData("D’Hondt")]
    [InlineData("Sainte-Laguë")]
    [InlineData("Plurality")]
    [InlineData("Mixed compensatory")]
    public void ReplacementConstitutionKeepsEverySeatAndItsOwnLawAfterReload(string method)
    {
        var c = RegimeCountry("FRA");
        var def = Scenario.Countries.Single(d => d.Id == c.Id);
        var date = new DateOnly(2120, 3, 5);
        var government = c.Institutions!.Government!;
        var order = government with
        {
            NewConstitution = true,
            Since = date.AddMonths(-3),
            System = RegimeState.Dual,
            Authority = RegimeState.Civil,
            Elections = new(3, 5, 1, new(method, 223, 2, Upper: 18))
        };
        var state = WithOrder(c, order) with { ExecutiveCycle = null, NextElection = date };
        var first = ElectionCalendar.Advance(state, def, date);
        Assert.Equal(223, PoliticalBallots.Occupied(first.Assembly!));
        Assert.Equal(c.Politics!.Regions.Length, first.Assembly!.Ballots!.Count);
        Assert.Equal(date.AddYears(3), first.NextElection);
        Assert.Equal(date.AddYears(5), first.Institutions!.Government!.Presidency!.Next);
        var restored = JsonSerializer.Deserialize<CountryState>(JsonSerializer.Serialize(first))!;
        var second = ElectionCalendar.Advance(restored, def, restored.NextElection);
        Assert.Equal(first.Institutions.Government.Presidency, second.Institutions!.Government!.Presidency);
        Assert.True(second.Assembly!.Caretaker);
        Assert.Equal(restored.Assembly!.Cabinet, second.Assembly.Cabinet);
        Assert.Equal(restored.NextElection, second.Assembly.OutgoingSince);
        Assert.False(second.Assembly.IndependentCaretaker);
        var pending = Assert.IsType<CabinetAppointment>(second.Assembly.Pending);
        Assert.True(ElectionCalendar.IsDue(second, def, pending.Date));
        var cabinet = ElectionCalendar.Advance(second, def, pending.Date);
        Assert.False(cabinet.Assembly!.Caretaker);
        Assert.Null(cabinet.Assembly.OutgoingSince);
        Assert.Null(cabinet.Assembly.Pending);
        Assert.Equal(pending.Parties, cabinet.Assembly.Cabinet);
        Assert.Equal(pending.Parties[0], cabinet.Institutions!.Government!.GoverningParty);
        var on = first.Institutions.Government.Presidency.Next;
        Assert.True(ElectionCalendar.IsDue(cabinet, def, on));
        var third = ElectionCalendar.Advance(cabinet, def, on);
        Assert.Equal(cabinet.Assembly, third.Assembly);
        Assert.Equal(cabinet.GovernmentTerm, third.GovernmentTerm);
        Assert.Equal(on, third.Institutions!.Government!.Presidency!.Since);
        Assert.Equal(1, third.Institutions.Government.Presidency.Terms);
        Assert.Equal(on.AddYears(5), third.Institutions.Government.Presidency.Next);
        Assert.False(ElectionCalendar.IsDue(third, def, on));
    }

    [Fact]
    public void NewStateStartsWithNoParentalMandateAndRecoversItsOwnCharter()
    {
        var c = RegimeCountry("FRA");
        var born = new DateOnly(2250, 4, 17);
        var order = CharterDraft.Founding(c, born, 1);
        Assert.True(order.Suspended);
        Assert.Equal(born, order.Since);
        Assert.Null(order.Presidency);
        Assert.Null(order.GoverningParty);
        Assert.Equal(StateStructure.Unitary, order.Charter!.Structure);
        Assert.Equal(ExecutiveModel.Transitional, order.Charter.Executive);
        var legacy = order with
        {
            System = RegimeState.Parliamentary,
            Form = "Republic",
            Authority = RegimeState.Civil,
            Charter = null
        };
        var recovered = CharterDraft.Recover(legacy);
        Assert.Equal(ExecutiveModel.Parliamentary, recovered.Executive);
        Assert.Equal(HeadSelection.Parliament, recovered.Head);
        Assert.NotEqual(c.Institutions!.Government!.Charter, recovered);
    }

    [Fact]
    public void ConstitutionalBargainDependsOnActualSupportAndNotNationality()
    {
        var c = RegimeCountry("CZE");
        var power = c.Institutions!.Government!;
        var axes = c.Institutions.Practice.Axes with { Decentralization = 82, ExecutiveChecks = 90 };
        var chamber = c.Politics!;
        var coalition = c with { Politics = chamber with { Parties = [.. chamber.Parties.Select(p => p with { Support = 20 })] } };
        var fragmented = CharterDraft.Negotiate(coalition, power, axes, false, false, _ => .1);
        Assert.Equal(ExecutiveModel.Directory, fragmented.Executive);
        static double Vote(string topic) => topic == "district compromise" ? .85 : .2;
        var election = CharterDraft.Elections(coalition, fragmented, axes, Vote);
        Assert.Equal("Mixed compensatory", CharterDraft.Elections(coalition, fragmented, axes, _ => .2).Ballot.Method);
        Assert.Equal("Sainte-Laguë", election.Ballot.Method);
        Assert.Equal(3, election.TermYears);
        Assert.Equal(election, CharterDraft.Elections(coalition with { Id = "clone" }, fragmented, axes, Vote));
        var popular = coalition with { Politics = chamber with { Parties = [chamber.Parties[0] with { Support = 100 }] } };
        var weak = axes with { ExecutiveChecks = 10 };
        var personal = CharterDraft.Negotiate(popular, power, weak, false, false, _ => .6);
        Assert.Equal(ExecutiveModel.Presidential, personal.Executive);
        var majority = CharterDraft.Elections(popular, personal, weak, _ => .6);
        Assert.Equal(5, majority.TermYears);
        Assert.Equal("Plurality", majority.Ballot.Method);
        Assert.Equal(ExecutiveModel.Parliamentary, CharterDraft.Negotiate(popular, power, weak, true, false, _ => .6).Executive);
        Assert.Equal(HeadSelection.ReligiousCouncil, CharterDraft.Negotiate(popular, power, weak, false, true, _ => .6).Head);
    }
}
