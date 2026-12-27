using System.Collections.Immutable;
using System.Text.Json;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    private static CountryState NegotiatingAuthority(string id)
    {
        var c = RegimeCountry(id);
        var g = c.Institutions!.Government!;
        return WithOrder(c, g with
        {
            Authority = RegimeState.Interim,
            NewConstitution = true,
            Level = RegimeState.Restricted,
            Cooldown = 0,
            EmergencyMonths = 15,
            CalmMonths = 0,
            NegotiationMonths = 5,
            StrikeMonths = 0,
            LastStrikeEnd = g.Reviewed,
            Organization = 90,
            Protest = 98,
            RivalControl = 0,
            Resilience = 90
        }) with
        {
            GovernmentSupport = 75,
            Society = c.Society! with { Administration = 65 },
            Assembly = c.Assembly! with { Cabinet = [], Caretaker = true, Premier = null },
            ElectionCycle = null,
            ExecutiveCycle = null,
            NextElection = DateOnly.MaxValue
        };
    }

    [Theory]
    [InlineData("CZE")]
    [InlineData("IRL")]
    public void CivilSettlementNeedsSustainedAccessAndAnActualVoteUnderDemonstrations(string id)
    {
        var state = NegotiatingAuthority(id);
        var g = state.Institutions!.Government!;
        var on = g.Reviewed.AddMonths(1);
        var seed = Enumerable.Range(1, 2000).First(s =>
            RandomEventCalendar.Sample(s, on, "constitution/convention", id) < .02 &&
            RandomEventCalendar.Sample(s, on, "constitution/charter support", id) > .65);
        CountryState Close(CountryState c, PoliticalSignals? input = null) =>
            ReviewOrder(c, input ?? new(Army: false), seed);
        Assert.Equal(ProvisionalStage.Protests, CivilSettlement.Stage(state, g));
        var early = Close(WithOrder(state, g with { NegotiationMonths = 4 }));
        Assert.Equal(5, early.Institutions!.Government!.NegotiationMonths);
        Assert.Null(early.Institutions.Government.LastConvention);
        var held = WithOrder(state, g with { Cooldown = 2 });
        var paused = Close(held);
        Assert.Null(paused.Institutions!.Government!.LastConvention);
        Assert.Equal(CivilSettlement.AccessMonths, paused.Institutions.Government.NegotiationMonths);
        var restored = JsonSerializer.Deserialize<RegimeState>(JsonSerializer.Serialize(paused.Institutions.Government))!;
        Assert.Equal(CivilSettlement.AccessMonths, restored.NegotiationMonths);
        var vote = Close(state);
        var changed = vote.Institutions!.Government!;
        var decision = Assert.IsType<CharterDecision>(changed.LastRatification);
        Assert.Equal(0, decision.Delegates);
        Assert.Equal(on, decision.Date);
        Assert.True(decision.Turnout > 0);
        Assert.True(decision.Support > 50);
        Assert.True(decision.Passed);
        Assert.False(changed.Suspended);
        Assert.Equal(0, changed.NegotiationMonths);
        Assert.True(changed.NewConstitution);
        Assert.InRange(vote.NextElection, on.AddDays(1), on.AddYears(1));
    }

    [Fact]
    public void CivilSettlementInterruptedByWarCannotUsePreviousMonthsAsAnAgreement()
    {
        var state = NegotiatingAuthority("CZE");
        var g = state.Institutions!.Government!;
        var day = g.Reviewed.AddMonths(1);
        var seed = Enumerable.Range(1, 2000).First(i =>
            RandomEventCalendar.Sample(i, day, "constitution/convention", state.Id) < .02);
        foreach (var input in new PoliticalSignals[]
        {
            new(Army: false, Fighting: true),
            new(Army: false, Occupied: .15),
            new(Army: false, Rebellion: true),
            new(Army: false, Divided: true)
        })
        {
            var step = ReviewOrder(state, input, seed);
            var active = step.Institutions!.Government!;
            Assert.True(active.Suspended);
            Assert.Equal(0, active.NegotiationMonths);
            Assert.Null(active.LastConvention);
            Assert.Equal(DateOnly.MaxValue, step.NextElection);
        }
        var government = g with { NegotiationMonths = CivilSettlement.AccessMonths };
        Assert.Equal(ProvisionalStage.Negotiating, CivilSettlement.Stage(state, government));
        Assert.Equal(ProvisionalStage.Strike, CivilSettlement.Stage(state, government with { StrikeMonths = 1 }));
        Assert.Equal(ProvisionalStage.Capacity, CivilSettlement.Stage(state with
        { Society = state.Society! with { Administration = 24 } }, government));
        Assert.Equal(ProvisionalStage.Capacity, CivilSettlement.Stage(state with
        { Politics = state.Politics! with { Regions = [] } }, government));
        Assert.Equal(ProvisionalStage.Waiting, CivilSettlement.Stage(state, government with { Cooldown = 1 }));
    }

    [Fact]
    public void CivilSettlementCannotTurnAnOutgoingChamberIntoAConstituentMajority()
    {
        var state = NegotiatingAuthority("CZE");
        var g = state.Institutions!.Government!;
        var civic = g.Charter?.Civic;
        CharterDecision Count(CountryState c, double support) => CharterRatification.Count(c,
            StateStructure.Unitary, StateStructure.Unitary, civic, false, support, g.Reviewed, _ => .5);
        var vote = Count(state, 90);
        Assert.True(vote.Passed);
        Assert.Equal(0, vote.Delegates);
        Assert.True(vote.Turnout > 0);
        var empty = Count(state with { Politics = state.Politics! with { Regions = [] } }, 90);
        Assert.False(empty.Passed);
        Assert.False(Count(state, 45).Passed);
        var appointed = state with
        {
            Assembly = new(g.Reviewed, ImmutableDictionary<string, int>.Empty.Add("delegates", 130))
            { Constituent = true }
        };
        var accepted = Count(appointed, 90);
        Assert.True(accepted.Passed);
        Assert.Equal(130, accepted.Delegates);
        Assert.Equal(117, accepted.Yes);
        Assert.Null(accepted.Turnout);
    }
}
