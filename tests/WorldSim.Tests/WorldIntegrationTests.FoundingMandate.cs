using System.Text.Json;
using WorldSim.Cli;
using WorldSim.Core;
using WorldSim.Simulation;
using static WorldSim.Core.RegimeState;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Theory]
    [InlineData("CZE")]
    [InlineData("IRL")]
    public void FoundingMandateSeparatesNewConstitutionFromEffectiveRightsAndTheFirstElection(string id)
    {
        var initial = NegotiatingAuthority(id);
        var institutions = initial.Institutions!;
        var order = institutions.Government!;
        var day = order.Reviewed.AddMonths(1);
        var seed = Enumerable.Range(1, 2000).First(s =>
            RandomEventCalendar.Sample(s, day, "constitution/convention", id) < .02 &&
            RandomEventCalendar.Sample(s, day, "constitution/charter support", id) > .65);
        var practice = institutions.Practice with
        {
            Axes = institutions.Practice.Axes with
            {
                Competition = 18,
                CivilLiberties = 20,
                ExecutiveChecks = 24,
                CivilianControl = 37
            }
        };
        var state = initial with
        {
            Institutions = institutions with
            {
                Practice = practice,
                Transition = new("other", order.Reviewed, 36, null, institutions.Laws, practice, .2)
            }
        };
        var changed = ReviewOrder(state, new(Army: false), seed);
        var rules = changed.Institutions!;
        var elected = rules.Government!;
        Assert.True(elected.LastRatification!.Passed);
        Assert.True(elected.NewConstitution);
        Assert.Equal(Restricted, elected.Level);
        Assert.Equal(0, elected.PartyTerms);
        Assert.NotNull(elected.Elections);
        Assert.False(RegimeCalendar.ContestedMandate(changed, elected, day));
        Assert.False(elected.Democracy);
        Assert.Equal(0, elected.Offset);
        Assert.InRange(rules.Practice.Axes.Competition, 18.01, rules.Laws.Axes.Competition - .01);
        Assert.True(rules.Practice.Axes.CivilLiberties < rules.Laws.Axes.CivilLiberties);
        Assert.True(rules.Practice.Axes.ExecutiveChecks < rules.Laws.Axes.ExecutiveChecks);
        var reform = Assert.IsType<InstitutionalTransition>(rules.Transition);
        Assert.Equal("other", reform.ReformId);
        Assert.Equal(.2, reform.Progress);
        Assert.Equal(rules.Practice.Axes.Competition, reform.StartingPractice.Axes.Competition);
        Assert.NotNull(reform.PracticeTarget);
        var restored = JsonSerializer.Deserialize<InstitutionState>(JsonSerializer.Serialize(rules))!;
        Assert.Equal(rules.Practice.Axes, restored.Practice.Axes);
        Assert.Equal(reform.PracticeTarget, restored.Transition!.PracticeTarget);
        var open = practice.Axes with { Competition = 70, CivilLiberties = 60, ExecutiveChecks = 60 };
        for (var month = 1; month <= 12; month++)
            elected = RegimeCalendar.Classify(elected, open, day.AddMonths(month), changed);
        Assert.False(elected.Democracy);
        Assert.Null(elected.Candidate);
    }

    [Fact]
    public void FoundingMandateRequiresCompetitionAndCompletedGovernmentFormationBeforeClassification()
    {
        var c = RegimeCountry("CZE");
        var def = PoliticalOpening.Prepare(Scenario.Countries.Single(d => d.Id == c.Id), Scenario.Start);
        var vote = ElectionCalendar.Advance(c, def, c.NextElection, seed: Scenario.EventSeed);
        var poll = vote.Assembly!.Election;
        var order = vote.Institutions!.Government! with
        {
            Level = Restricted,
            Authority = Civil,
            Since = poll.AddYears(-1),
            Offset = 0,
            NewConstitution = true,
            Elections = new(4, 5, 2, new("Largest remainder", 200)),
            PartyTerms = 0,
            Candidate = null,
            CandidateMonths = 0
        };
        var rights = vote.Institutions.Practice.Axes with
        {
            Competition = 67,
            ExecutiveChecks = 60,
            CivilLiberties = 62
        };
        Assert.True(RegimeCalendar.ContestedMandate(vote, order, poll));
        RegimeState Review(RegimeState g, CountryState state, PoliticalAxes axes)
        {
            for (var month = 0; month < 4; month++)
                g = RegimeCalendar.Classify(g, axes, poll.AddMonths(month), state);
            return g;
        }
        Assert.Equal(Restricted, Review(order, vote, rights).Level);
        var seated = order with { PartyTerms = 1 };
        Assert.Equal(Restricted, Review(seated, vote with { Assembly = null }, rights).Level);
        Assert.Equal(Restricted, Review(seated, vote, rights with { Competition = 30 }).Level);
        Assert.Equal(Electoral, Review(seated, vote, rights).Level);
    }

    [Theory]
    [InlineData("CZE")]
    [InlineData("GHA")]
    public void FoundingMandateDependsOnInstitutionsAndAccessToTheTerritory(string id)
    {
        var c = RegimeCountry(id);
        var g = c.Institutions!.Government! with { RivalControl = 0, Resilience = 78 };
        var active = c with { Society = c.Society! with { Administration = 80 } };
        var capacity = CharterDraft.Implementation(active, g);
        Assert.InRange(capacity, .50, 1);
        Assert.True(capacity > CharterDraft.Implementation(active, g with { RivalControl = 42 }));
        Assert.True(capacity > CharterDraft.Implementation(active, g with { Resilience = 20 }));
        Assert.True(capacity > CharterDraft.Implementation(active with
        {
            Society = active.Society! with { Administration = 40 }
        }, g));
        var life = c.Politics!;
        var controlled = active with
        {
            Politics = life with { Power = life.Power with { MediaControl = 100 } }
        };
        Assert.True(capacity > CharterDraft.Implementation(controlled, g));
    }

    [Fact]
    public void FoundingMandateAuditCountsOnlyDatedConfirmedMandatesAndSeparatesInterruptedOnes()
    {
        var c = RegimeCountry("CZE");
        var def = PoliticalOpening.Prepare(Scenario.Countries.Single(d => d.Id == c.Id), Scenario.Start);
        var vote = ElectionCalendar.Advance(c, def, c.NextElection, seed: Scenario.EventSeed);
        var poll = vote.Assembly!.Election;
        var adopted = poll.AddDays(-30);
        var order = vote.Institutions!.Government! with
        {
            Level = Restricted,
            Authority = Civil,
            Since = adopted,
            NewConstitution = true,
            Elections = new(4, 5, 2, new("Largest remainder", 200)),
            PartyTerms = 1,
            LastRatification = new(adopted, StateStructure.Unitary, StateStructure.Unitary,
                false, 70, 100, true, null, null, null, null, null)
        };
        var before = February.Value with { Countries = [WithOrder(c, order with { NewConstitution = false })] };
        var tracker = new FoundingMandates();
        JsonElement Report() => JsonSerializer.SerializeToElement(tracker.Report());
        int Count(string name) => Report().GetProperty(name).GetInt32();

        // A stored result dated after the observation is not yet a mandate.
        tracker.Observe(before, vote, order, adopted);
        Assert.Equal(1, Count("pending"));
        Assert.Equal(0, Count("confirmed"));
        tracker.Observe(before, vote, order with { PartyTerms = 0 }, poll);
        Assert.Equal(1, Count("pending"));
        tracker.Observe(before, vote, order, poll.AddDays(1));
        tracker.Observe(before, vote, order, poll.AddDays(2));
        Assert.Equal(1, Count("openings"));
        Assert.Equal(1, Count("confirmed"));
        Assert.Equal(1, Count("contested"));
        Assert.Equal(0, Count("pending"));
        Assert.Equal(31, Report().GetProperty("untilConfirmed").GetProperty("median").GetDouble());

        tracker = new FoundingMandates();
        tracker.Observe(before, vote, order, adopted);
        tracker.CloseMonth([]);
        Assert.Equal(1, Count("interrupted"));
        Assert.Equal(0, Count("confirmed"));
        Assert.Equal(0, Count("pending"));
        Assert.Equal(JsonValueKind.Null, Report().GetProperty("untilConfirmed").GetProperty("median").ValueKind);
    }

    [Fact]
    public void FoundingMandateMilitaryWithdrawalAloneDoesNotEstablishCompetition()
    {
        var state = RegimeCountry("CIV");
        var order = state.Institutions!.Government! with { Level = Closed, Cooldown = 0, EmergencyMonths = 22 };
        var on = order.Reviewed.AddMonths(1);
        var seed = Enumerable.Range(1, 2000).First(s =>
            RandomEventCalendar.Sample(s, on, "constitution/barracks", state.Id) < .01);
        var interim = ReviewOrder(WithOrder(state, order), new(Army: false), seed);
        var civil = interim.Institutions!.Government!;
        Assert.Equal(Interim, civil.Authority);
        Assert.Equal(Closed, civil.Level);
        Assert.True(civil.Suspended);
        Assert.False(civil.PermitsElections(interim));
    }
}
