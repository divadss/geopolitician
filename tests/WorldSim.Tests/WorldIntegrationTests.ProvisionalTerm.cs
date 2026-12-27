using System.Text.Json;
using WorldSim.Core;
using WorldSim.Simulation;
using static WorldSim.Core.RegimeState;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Theory]
    [InlineData("COG", 1998, 1, 36, true)]
    [InlineData("RWA", 1999, 7, 48, false)]
    public void ProvisionalTermUsesOnlyTheStartingCommitment(string id, int year, int month, int months, bool flexible)
    {
        var c = RegimeCountry(id);
        var order = c.Institutions!.Government!;
        var start = new DateOnly(year, month, 1);
        var term = Assert.IsType<ProvisionalTerm>(order.TransitionTerm);
        Assert.Equal(Interim, order.Authority);
        Assert.Equal(new ProvisionalTerm(start, months, flexible), term);
        Assert.Equal(start.AddMonths(months), term.Review);
        Assert.True(term.ValidOn(Scenario.Start));
        Assert.False(term.ValidOn(term.Review));
        Assert.False(term.ValidOn(start.AddDays(-1)));
        Assert.False((term with { Months = int.MaxValue }).ValidOn(start));
        Assert.False((term with { Months = 0 }).ValidOn(start));
        Assert.False((term with { From = start.AddDays(1) }).ValidOn(Scenario.Start));
        Assert.Equal(term, JsonSerializer.Deserialize<RegimeState>(JsonSerializer.Serialize(order))!.TransitionTerm);
        Assert.Null(c.ExecutiveCycle);
        Assert.Null(c.ElectionCycle);
        Assert.Equal(DateOnly.MaxValue, c.NextElection);
        Assert.NotNull(c.Assembly);
        Assert.Equal(ProvisionalStage.Waiting, CivilSettlement.Stage(c, order));

        var occupation = ReviewOrder(c, new(Army: false, Invader: "UGA", Occupied: .81));
        Assert.Equal(Occupation, occupation.Institutions!.Government!.Authority);
        Assert.Null(occupation.Institutions.Government.TransitionTerm);
    }

    [Theory]
    [InlineData("CZE")]
    [InlineData("IRL")]
    public void ProvisionalTermAllowsTalksWithoutForcingAResultOrSkippingSafeguards(string id)
    {
        var state = NegotiatingAuthority(id);
        var g = state.Institutions!.Government!;
        var on = g.Reviewed.AddMonths(1);
        var term = new ProvisionalTerm(on.AddMonths(-29), 36);
        var seed = Enumerable.Range(1, 2000).First(s =>
            RandomEventCalendar.Sample(s, on, "constitution/convention", id) < .02 &&
            RandomEventCalendar.Sample(s, on, "constitution/charter support", id) > .65);
        CountryState Close(ProvisionalTerm value, PoliticalSignals? input = null) =>
            ReviewOrder(WithOrder(state, g with { TransitionTerm = value }), input ?? new(Army: false), seed);

        var quiet = Close(term);
        var early = quiet.Institutions!.Government!;
        Assert.Equal(ProvisionalStage.Mandate, CivilSettlement.Stage(quiet, early));
        Assert.Equal(.2, CivilSettlement.ProposalChance(early, .2));
        Assert.Null(early.LastConvention);
        var flexible = Close(term with { Flexible = true });
        Assert.Equal(on, flexible.Institutions!.Government!.LastConvention);
        Assert.False(flexible.Institutions.Government.Suspended);
        Assert.Null(flexible.Institutions.Government.TransitionTerm);

        var ending = term with { Months = 35 };
        Assert.Equal(.25, CivilSettlement.ProposalChance(early with { TransitionTerm = ending }, .2));
        var vote = Close(ending);
        Assert.True(vote.Institutions!.Government!.LastRatification!.Passed);
        Assert.Null(vote.Institutions.Government.TransitionTerm);

        var delayed = Close(term with { Months = 29 }, new(Army: false, Fighting: true));
        Assert.Null(delayed.Institutions!.Government!.LastConvention);
        Assert.True(delayed.Institutions.Government.Suspended);
        Assert.Equal(DateOnly.MaxValue, delayed.NextElection);
        var late = early with { Reviewed = term.Review.AddMonths(1) };
        Assert.Equal(.2, CivilSettlement.ProposalChance(late, .2));
        Assert.Equal(ProvisionalStage.Strike, CivilSettlement.Stage(quiet, late with { StrikeMonths = 1 }));
    }

    [Theory]
    [InlineData("COM")]
    [InlineData("PAK")]
    [InlineData("MMR")]
    public void ProvisionalTermDoesNotInventCivilianDeadlinesForMilitaryGovernments(string id)
    {
        var order = RegimeCountry(id).Institutions!.Government!;
        Assert.True(order.Military);
        Assert.Null(order.TransitionTerm);
        Assert.Equal(.2, CivilSettlement.ProposalChance(order, .2));
    }
}
