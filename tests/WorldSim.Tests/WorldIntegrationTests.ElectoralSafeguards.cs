using System.Text.Json;
using WorldSim.Core;
using WorldSim.Simulation;
using static WorldSim.Core.RegimeState;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    private static CountryState CertifiedChamber(string id)
    {
        var c = RegimeCountry(id);
        var def = PoliticalOpening.Prepare(Scenario.Countries.Single(d => d.Id == id), Scenario.Start);
        var vote = ElectionCalendar.Advance(c, def, c.NextElection, seed: Scenario.EventSeed);
        return vote with
        {
            Assembly = vote.Assembly! with { Caretaker = false },
            Politics = vote.Politics! with { Direction = null }
        };
    }

    [Theory]
    [InlineData("CZE")]
    [InlineData("LSO")]
    public void ElectoralSafeguardsAreImplementedInInstalmentsAndNeverSettleTheSameClaimTwice(string id)
    {
        var c = RegimeCountry(id);
        var on = c.Institutions!.Government!.Reviewed;
        var g = c.Institutions.Government with { ElectoralBias = 14, Petition = new(on, on.AddMonths(8), 4, null) };
        var bill = new Bill("Electoral safeguards", on, on, 61, 100, "Adopted", 0);
        Assert.Same(g, ElectoralSafeguards.Implement(g, bill with { Status = "Proposed" }, 1));
        Assert.Same(g, ElectoralSafeguards.Implement(g, bill with { Status = "Rejected" }, 1));
        Assert.Same(g, ElectoralSafeguards.Implement(g, bill with { Implementation = 1 }, 1));
        var limited = ElectoralSafeguards.Implement(g, bill with { Direction = .75 }, .5);
        Assert.Equal(12.5, limited.ElectoralBias);
        Assert.Equal(2.5, limited.Petition!.Bias);
        var additional = ElectoralSafeguards.SetBias(limited, 20);
        Assert.Equal(2.5, additional.Petition!.Bias);
        var left = ElectoralSafeguards.Implement(additional, bill with { Implementation = .75 }, 1);
        Assert.Equal(19, left.ElectoralBias);
        Assert.Equal(1.5, left.Petition!.Bias);
        Assert.Null(ElectoralSafeguards.Implement(left, bill, .5).Petition);
        Assert.Equal(0, ElectoralSafeguards.Implement(g with { ElectoralBias = 1 }, bill, 1).ElectoralBias);
        Assert.Equal(14, ElectoralSafeguards.Implement(g with { Authority = Junta }, bill, 1).ElectoralBias);
    }

    [Theory]
    [InlineData("CZE")]
    [InlineData("LSO")]
    public void ElectoralSafeguardsFollowTheActualMonthlyImplementationAndRespectASuspension(string id)
    {
        var c = RegimeCountry(id);
        var order = c.Institutions!.Government! with { ElectoralBias = 14 };
        var current = c.Politics!;
        var on = current.AsOf;
        var bill = new Bill("Electoral safeguards", on, on, 61, 100, "Adopted", 0, Direction: .75);
        var law = c with { Politics = current with { Bills = [bill] } };
        var def = Scenario.Countries.Single(d => d.Id == id);
        var next = ClosePoliticalMonth(WithOrder(law, order), def, on.AddMonths(1));
        var step = next.Politics!.Bills.Single(b => b.Title == bill.Title).Implementation;
        Assert.InRange(step, .001, 1);
        Assert.Equal(14 - 3 * step, next.Institutions!.Government!.ElectoralBias, 8);
        var held = ClosePoliticalMonth(WithOrder(law, order with { Authority = Junta }), def, on.AddMonths(1));
        Assert.Equal(14, held.Institutions!.Government!.ElectoralBias);
        Assert.Equal(0, held.Politics!.Bills.Single(b => b.Title == bill.Title).Implementation);
    }

    [Theory]
    [InlineData("CZE")]
    [InlineData("LSO")]
    public void ElectoralSafeguardsRequireAnAccessibleCourtAndPreserveCertifiedVotes(string id)
    {
        var vote = CertifiedChamber(id);
        var day = vote.Assembly!.Election.AddMonths(1);
        var state = vote.Institutions!;
        var axes = state.Practice.Axes with { Competition = 64, ExecutiveChecks = 75, CivilLiberties = 63 };
        var g = state.Government! with
        {
            LastFraud = day,
            ElectoralBias = 14,
            Resilience = 78,
            Cooldown = 18,
            Level = Electoral,
            Offset = 0
        };
        Assert.Null(ElectoralSafeguards.File(vote with { ElectionCycle = null }, g, axes, day));
        Assert.Null(ElectoralSafeguards.File(vote, g with { Authority = Junta }, axes, day));
        Assert.Null(ElectoralSafeguards.File(vote, g, axes with { ExecutiveChecks = 15 }, day));
        var petition = Assert.IsType<ElectoralPetition>(ElectoralSafeguards.File(vote, g, axes, day));
        Assert.True(petition.Hearing > day);
        g = g with { Petition = petition, Reviewed = petition.Hearing.AddMonths(-1) };
        Assert.Null(ElectoralSafeguards.File(vote, g, axes, day));
        Assert.Equal(0, ElectoralSafeguards.Remedy(vote, g, axes, g.Reviewed, 0));
        Assert.Equal(0, ElectoralSafeguards.Remedy(vote, g, axes, petition.Hearing, 1));
        Assert.Equal(0, ElectoralSafeguards.Remedy(vote, g with { Authority = Interim }, axes, petition.Hearing, 0));
        Assert.Equal(0, ElectoralSafeguards.Remedy(vote, g, axes with { ExecutiveChecks = 15 }, petition.Hearing, 0));
        Assert.Equal(petition, JsonSerializer.Deserialize<RegimeState>(JsonSerializer.Serialize(g))!.Petition);
        var seed = Enumerable.Range(1, 2000).First(s =>
            RandomEventCalendar.Sample(s, petition.Hearing, "constitution/electoral petition", id) < .05);
        var reviewed = ReviewOrder(vote with
        {
            Institutions = state with { Government = g, Practice = state.Practice with { Axes = axes } }
        }, new(Army: false), seed);
        var ruling = reviewed.Institutions!.Government!;
        Assert.Null(ruling.Petition);
        Assert.True(ruling.ElectoralBias < g.ElectoralBias);
        Assert.True(reviewed.Institutions.Practice.Axes.ExecutiveChecks > axes.ExecutiveChecks);
        Assert.Equal(vote.Assembly.Ballots, reviewed.Assembly!.Ballots);
        Assert.Equal(vote.Assembly.Seats, reviewed.Assembly.Seats);
        Assert.Contains(ruling.History, h => h.Reason == "Partisan electoral rules annulled");
        var again = ReviewOrder(reviewed, new(Army: false), seed);
        Assert.Equal(ruling.ElectoralBias, again.Institutions!.Government!.ElectoralBias);
        Assert.Single(again.Institutions.Government.History, h => h.Reason == "Partisan electoral rules annulled");
    }

    [Theory]
    [InlineData("CZE")]
    [InlineData("LSO")]
    public void FoundingMandateGraduallyClosesOnlyTheRatifiedGapAfterGovernmentFormation(string id)
    {
        var vote = CertifiedChamber(id);
        var poll = vote.Assembly!.Election;
        var adopted = poll.AddMonths(-4);
        var state = vote.Institutions!;
        var legal = state.Laws.Axes with
        {
            Competition = 64,
            ExecutiveChecks = 61,
            CivilLiberties = 58,
            CivilianControl = 44
        };
        var practice = legal with
        {
            Competition = 49,
            ExecutiveChecks = 42,
            CivilLiberties = 45,
            CivilianControl = 57
        };
        var g = state.Government! with
        {
            LastConvention = adopted,
            Reviewed = poll,
            Since = adopted,
            NewConstitution = true,
            LastRatification = new(adopted, StateStructure.Unitary, StateStructure.Unitary,
                false, 130, 180, true, 70, 60, null, null, null),
            Elections = new(4, 5, 2, new("Largest remainder", 180)) { FoundingCharter = adopted },
            PartyTerms = 1,
            Level = Restricted,
            Authority = Civil,
            Offset = 0,
            Cooldown = 18,
            RivalControl = 0,
            ElectoralBias = 0
        };
        var rules = state with
        {
            Laws = state.Laws with { Axes = legal },
            Practice = state.Practice with { Axes = practice }
        };
        InstitutionState Review(RegimeState order, bool fighting = false, bool caretaker = false)
            => ReviewOrder(vote with
            {
                Institutions = rules with { Government = order },
                Assembly = vote.Assembly with { Caretaker = caretaker }
            }, new(Army: false, Fighting: fighting)).Institutions!;
        var next = Review(g);
        Assert.Equal(legal, next.Laws.Axes);
        Assert.InRange(next.Practice.Axes.Competition, 49.01, 50);
        Assert.InRange(next.Practice.Axes.ExecutiveChecks, 42.01, 43);
        Assert.Equal(57, next.Practice.Axes.CivilianControl);
        Assert.Equal(Restricted, next.Government!.Level);
        var later = g.LastRatification! with { Date = poll, Amendment = true };
        Assert.Equal(next.Practice.Axes, Review(g with { LastRatification = later }).Practice.Axes);
        Assert.Equal(practice, Review(g with { Elections = g.Elections with { FoundingCharter = null } }).Practice.Axes);
        Assert.Equal(practice, Review(g with { PartyTerms = 0 }).Practice.Axes);
        Assert.Equal(practice, Review(g with { ElectoralBias = 10 }).Practice.Axes);
        Assert.Equal(practice, Review(g with { Reviewed = adopted.AddYears(4) }).Practice.Axes);
        Assert.Equal(practice, Review(g, fighting: true).Practice.Axes);
        Assert.Equal(practice, Review(g, caretaker: true).Practice.Axes);
    }
}
