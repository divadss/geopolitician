using System.Collections.Immutable;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Theory]
    [InlineData("PSX")]
    [InlineData("CZE")]
    public void InterimElectionsNeedAgreementAndReturnTwoIndependentMandates(string id)
    {
        var definition = PoliticalOpening.Prepare(Scenario.Countries.Single(d => d.Id == "PSX"), Scenario.Start)
            with
        { Id = id };
        var original = RegimeCountry("PSX") with { Id = id };
        var g = original.Institutions!.Government!;
        Assert.True(g.Charter!.Representation!.ByAgreement);
        Assert.Null(g.Indirect);
        Assert.Equal(DateOnly.MaxValue, original.NextElection);
        var date = g.Reviewed.AddMonths(1);
        var seed = Enumerable.Range(1, 50000).First(i =>
            RandomEventCalendar.Sample(i, date, "constitution/joint election agreement", id) < .001);
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var ready = g with { Cooldown = 0, CalmMonths = 6, RivalControl = 0, Protest = 0 };
        var state = WithOrder(original, ready);
        CountryState Month(CountryState c, bool war = false)
        {
            var day = c.Institutions!.Government!.Reviewed.AddMonths(1);
            var prior = ElectionCalendar.Advance(c, definition, day, events, seed: seed);
            return RegimeCalendar.Review(definition, prior, new(Army: false, Fighting: war), day, seed, events);
        }

        Assert.Equal(DateOnly.MaxValue, Month(state, true).NextElection);
        Assert.Equal(DateOnly.MaxValue, Month(state with { Assembly = null }).NextElection);
        Assert.Equal(DateOnly.MaxValue, Month(state with
        { Assembly = state.Assembly! with { Election = date.AddMonths(-12) } }).NextElection);
        var withdrawn = WithOrder(state, ready with
        { Charter = g.Charter with { Representation = g.Charter.Representation with { ByAgreement = false } } });
        Assert.Equal(DateOnly.MaxValue, Month(withdrawn).NextElection);
        events.Clear();
        var called = Month(state);
        var due = date.AddMonths(3);
        Assert.Equal(due, called.NextElection);
        var campaign = Month(Month(called));
        Assert.Equal(original.Assembly!.Election, campaign.Assembly!.Election);
        Assert.Null(campaign.Institutions!.Government!.Presidency);
        Assert.Single(events, e => e.Title == "Joint elections agreed");
        var interrupted = Month(campaign, true);
        Assert.Equal(original.Assembly.Election, interrupted.Assembly!.Election);
        Assert.Null(interrupted.Institutions!.Government!.Presidency);
        Assert.Equal(DateOnly.MaxValue, interrupted.NextElection);
        Assert.Single(events, e => e.Title == "Joint elections postponed");
        var politics = campaign.Politics!;
        var empty = Month(campaign with
        { Politics = politics with { Regions = [.. politics.Regions.Select(r => r with { Turnout = 0 })] } });
        Assert.Equal(original.Assembly.Election, empty.Assembly!.Election);
        Assert.Null(empty.Institutions!.Government!.Presidency);
        events.Clear();

        var result = Month(campaign);
        var chamber = result.Assembly!;
        var government = result.Institutions!.Government!;
        Assert.Equal(due, chamber.Election);
        Assert.Equal(88, chamber.Seats.Values.Sum());
        Assert.NotEmpty(chamber.Ballots!);
        Assert.All(chamber.Ballots!, b => Assert.Equal(b.Turnout, b.Votes.Values.Sum()));
        Assert.Equal(due, government.Presidency!.Since);
        Assert.Equal(government.Presidency.Party, government.GoverningParty);
        Assert.Equal(DateOnly.MaxValue, government.Presidency.Next);
        Assert.Equal(DateOnly.MaxValue, result.NextElection);
        Assert.Null(result.NationalOffice!.Name);
        Assert.False(government.NewConstitution);
        Assert.Null(government.Indirect);
        Assert.Equal(original.GovernmentTerm + 1, result.GovernmentTerm);
        Assert.Single(events, e => e.Type == "constitutional_presidency");
        Assert.Single(events, e => e.Type == "constitutional_poll");
        Assert.DoesNotContain(events, e => e.Type == "general_election");
        Assert.Equal(DateOnly.MaxValue, Month(result).NextElection);
    }

    [Fact]
    public void InterimElectionsRequireAPopularExecutiveAndASeparateCouncilBallot()
    {
        var representation = new RepresentationRules("Plurality") { ByAgreement = true };
        var rules = new ConstitutionalRules(ExecutiveModel.Transitional, HeadSelection.Popular, 55)
        { Representation = representation };
        rules.Validate("XYZ");
        Assert.Throws<InvalidDataException>(() => (rules with { Head = HeadSelection.Appointment }).Validate("XYZ"));
        Assert.Throws<InvalidDataException>(() => (rules with { Executive = ExecutiveModel.Presidential }).Validate("XYZ"));
        Assert.Throws<InvalidDataException>(() => (rules with
        { Representation = representation with { Method = "Two rounds" } }).Validate("XYZ"));
    }
}
