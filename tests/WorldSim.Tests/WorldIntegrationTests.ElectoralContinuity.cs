using System.Collections.Immutable;
using System.Text.Json;
using WorldSim.Core;
using WorldSim.Simulation;
using static WorldSim.Core.RegimeState;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Theory]
    [InlineData("BRA")]
    [InlineData("MEX")]
    public void ElectoralContinuitySurvivesDowngradesUnderAnEnactedCharter(string id)
    {
        var c = RegimeCountry(id);
        var def = Scenario.Countries.Single(d => d.Id == id);
        var g = c.Institutions!.Government!;
        var on = g.Reviewed.AddMonths(1);
        var due = on.AddMonths(2);
        var presidential = due.AddMonths(4);
        var leader = c.Politics!.Parties.First(p => p.Admitted).Id;
        var settlement = new ElectionSettlement(4, 5, 2, new("Largest remainder", 120));
        var order = g with
        {
            Since = on.AddYears(-2),
            Level = Restricted,
            Offset = -100,
            Cooldown = 12,
            Candidate = Closed,
            CandidateMonths = 3,
            Authority = Restricted,
            PartyTerms = 1,
            NewConstitution = true,
            Elections = settlement,
            System = Presidential,
            Charter = new(ExecutiveModel.Presidential, HeadSelection.Popular, 65),
            Presidency = new(leader, presidential.AddYears(-5), presidential, 1)
        };
        var state = WithOrder(c, order) with
        {
            ExecutiveCycle = null,
            NextElection = due,
            ElectionCycle = new(due.AddYears(-4), 4)
        };
        var after = ReviewOrder(state, new());
        var lowered = after.Institutions!.Government!;
        Assert.Equal(Closed, lowered.Level);
        Assert.Equal(order.Presidency, lowered.Presidency);
        Assert.Equal(leader, lowered.Presidency!.Party);
        Assert.True(lowered.PermitsElections(after));
        Assert.Equal(due, after.NextElection);
        Assert.Equal(state.ElectionCycle, after.ElectionCycle);
        Assert.True(ElectionCalendar.IsDue(after, def, due));

        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var vote = ElectionCalendar.Advance(after, def, due, events, seed: Scenario.EventSeed);
        Assert.Equal(due, vote.Assembly!.Election);
        Assert.Equal(due.AddYears(4), vote.NextElection);
        Assert.Equal(order.Presidency, vote.Institutions!.Government!.Presidency);
        Assert.Contains(events, e => e.Type == "constitutional_poll");
        Assert.DoesNotContain(events, e => e.Type == "constitutional_presidency");

        events.Clear();
        var executive = ElectionCalendar.Advance(vote, def, presidential, events, seed: Scenario.EventSeed);
        Assert.Same(vote.Assembly, executive.Assembly);
        Assert.Equal(presidential.AddYears(5), executive.Institutions!.Government!.Presidency!.Next);
        Assert.Contains(events, e => e.Type == "constitutional_presidency");
        Assert.DoesNotContain(events, e => e.Type == "constitutional_poll");
        var junta = WithOrder(after, lowered with { Authority = Junta });
        Assert.Same(junta, ElectionCalendar.Advance(junta, def, due));
        var abolished = lowered with { Elections = null, Presidency = null, Authority = "Single-party state" };
        var stopped = WithOrder(after, abolished);
        Assert.False(abolished.PermitsElections(after));
        Assert.False(ElectionCalendar.IsDue(stopped, def, due));
        Assert.Same(stopped, ElectionCalendar.Advance(stopped, def, due));
        Assert.Equal("Internal appointment", CharterBallot.Rules(abolished, after.Institutions, due).Method);
        Assert.Same(after, CharterBallot.Hold(after, abolished, due, null));
    }

    [Fact]
    public void ElectoralContinuityRepairsOnlyASurvivingMandateWithoutBackdatingAnElection()
    {
        var c = RegimeCountry("BRA");
        var def = Scenario.Countries.Single(d => d.Id == c.Id);
        var law = new ElectionSettlement(4, 5, 2, new("Largest remainder", 120));
        var order = c.Institutions!.Government! with
        {
            Level = Closed,
            Authority = "Personalist rule",
            NewConstitution = true,
            System = Presidential,
            PartyTerms = 1,
            Elections = law
        };
        var last = c.Assembly!.Election;
        var legacy = WithOrder(c, order) with
        {
            NextElection = DateOnly.MaxValue,
            ElectionCycle = null,
            ExecutiveCycle = null,
            Politics = c.Politics! with { System = new("Internal appointment", 0, 0, false) }
        };
        var snapshot = JsonSerializer.Deserialize<CountryState>(JsonSerializer.Serialize(legacy))!;
        var onTime = ElectionCalendar.Restore(snapshot, def, last.AddYears(2), null);
        Assert.Equal(last.AddYears(4), onTime.NextElection);
        Assert.Equal(last, onTime.ElectionCycle!.LastElection);
        Assert.NotEqual("Internal appointment", onTime.Politics!.System.Method);
        Assert.Same(snapshot.Assembly, onTime.Assembly);
        Assert.Same(onTime, ElectionCalendar.Restore(onTime, def, last.AddYears(3), null));

        var date = last.AddYears(7);
        var renewed = ElectionCalendar.Restore(snapshot, def, date, null);
        Assert.Equal(date.AddMonths(3), renewed.NextElection);
        Assert.Equal(last, renewed.Assembly!.Election);
        Assert.Equal(snapshot.GovernmentTerm, renewed.GovernmentTerm);
        Assert.Same(snapshot, ElectionCalendar.Restore(snapshot, def, DateOnly.MaxValue, null));
        foreach (var stopped in new[] { order with { Elections = null }, order with { Authority = Junta } })
        {
            var withoutLaw = WithOrder(legacy, stopped);
            Assert.Same(withoutLaw, ElectionCalendar.Restore(withoutLaw, def, date, null));
        }
    }

    [Fact]
    public void ElectoralContinuityKeepsParliamentaryConfidenceSeparateFromRegimeClassification()
    {
        var c = RegimeCountry("LSO");
        var order = c.Institutions!.Government!;
        Assert.Equal(Closed, order.Level);
        Assert.True(order.PermitsElections(c));
        Assert.True(CabinetSurvival.ParliamentChooses(c, order.Charter));
        Assert.False(CabinetSurvival.ParliamentChooses(c with { ElectionCycle = null }, order.Charter));
        var occupied = WithOrder(c, order with { Authority = Occupation });
        Assert.False(CabinetSurvival.ParliamentChooses(occupied, order.Charter));
        Assert.False(RegimeCountry("PRK").Institutions!.Government!.PermitsElections(RegimeCountry("PRK")));
    }
}
