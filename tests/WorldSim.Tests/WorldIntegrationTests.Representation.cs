using System.Collections.Immutable;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Theory]
    [InlineData("FSM")]
    [InlineData("CZE")]
    public void RepresentationPartialPollCannotRenewOrRemoveAnAtLargePresident(string id)
    {
        var def = Scenario.Countries.Single(d => d.Id == "FSM") with { Id = id };
        var c = RegimeCountry("FSM") with { Id = id };
        var government = c.Institutions!.Government!;
        var last = def.ElectionLaw!.PreviousElection;
        var intermediate = last.AddYears(2);
        var full = last.AddYears(4);
        var review = new DateOnly(intermediate.Year, intermediate.Month, 1).AddMonths(1);
        var held = new IndirectMandate(null, last, full, 8, 1) { LastPoll = last, Terms = 2 };
        var initial = WithOrder(c with
        {
            Assembly = c.Assembly! with { Election = intermediate },
            Politics = c.Politics! with
            {
                Power = c.Politics.Power with
                { Leader = c.Politics.Power.Leader with { Age = 48, Health = 95 }, Approval = 100, Loyalty = 100 }
            },
            NextElection = full
        }, government with { Reviewed = review.AddMonths(-1), Indirect = held, Cooldown = 18 });
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var partial = RegimeCalendar.Review(def, initial, new(), review, 2000, events);
        Assert.Equal(initial.GovernmentTerm, partial.GovernmentTerm);
        Assert.Equal(held with { LastPoll = intermediate }, partial.Institutions!.Government!.Indirect);
        Assert.Single(events, e => e.Title == "Partial legislative renewal");

        events.Clear();
        var complete = partial with { Assembly = partial.Assembly! with { Election = full }, NextElection = full.AddYears(2) };
        var elected = RegimeCalendar.Review(def, complete, new(), review.AddYears(2), 2000, events);
        for (var month = 1; elected.Institutions!.Government!.Indirect!.Acting && month <= 10; month++)
            elected = RegimeCalendar.Review(def, elected, new(), review.AddYears(2).AddMonths(month), 2000, events);
        var final = elected.Institutions!.Government!.Indirect!;
        Assert.Single(events, e => e.Title == "Independent executive elected");
        Assert.Equal(initial.GovernmentTerm + 1, elected.GovernmentTerm);
        Assert.True(final.Since >= full);
        Assert.Equal(1, final.Terms);
        Assert.Equal(full.AddYears(4), final.Next);
        Assert.InRange(final.Votes, 8, 14);
        Assert.Null(final.Party);
        Assert.Equal("Independent", elected.NationalOffice!.Affiliation);
        Assert.Equal(final, RegimeCalendar.Review(def, elected, new(),
            elected.Institutions.Government.Reviewed.AddMonths(1), 2000, events).Institutions!.Government!.Indirect);
    }

    [Fact]
    public void RepresentationProfilesFollowTheLawWhenBordersOrIdentifiersChange()
    {
        foreach (var def in Scenario.Countries)
        {
            var law = def.Charter!;
            var transplanted = def with { Id = "XYZ" };
            Assert.Equal(PoliticalBallots.Rules(def, 60), PoliticalBallots.Rules(transplanted, 60));
            if (law.Representation?.Compulsory == true)
                Assert.True(transplanted.Charter!.Representation!.Compulsory);
        }
        var profiles = Scenario.Countries.Where(d => d.Charter!.Representation?.Compulsory == true).ToArray();
        Assert.Equal(17, profiles.Length);
        Assert.Contains(profiles, d => d.Id == "FJI");
        Assert.Contains(profiles, d => d.Id == "URY");
        Assert.DoesNotContain(profiles, d => d.Id == "WSM");
        var regional = Scenario.Countries.Single(d => d.Id == "AUT").Charter!.Representation!;
        Assert.True(regional.RequiresParticipation("AT-7"));
        Assert.False(regional.RequiresParticipation("AT-9"));
        var c = Scenario.Countries.Single(d => d.Id == "JPN");
        var changed = c with { Charter = new(ExecutiveModel.Parliamentary, HeadSelection.Parliament, 5) };
        Assert.Equal(0, PoliticalBallots.Rules(changed).UpperSeats);
        Assert.Null(changed.Charter.Representation);
        Assert.Throws<InvalidDataException>(() => (changed.Charter with { Representation = new(Delegations: 4) }).Validate(c.Id));
        Assert.Throws<InvalidDataException>(() => (changed.Charter with { Representation = new(Upper: 7, Renewal: new(2, 8, 6)) }).Validate(c.Id));
        Assert.Throws<InvalidDataException>(() => (changed.Charter with { Representation = new(IndirectLimit: 2, MemberVotes: true) }).Validate(c.Id));
        Assert.True(AuthorityBloc.Invalid([new(BlocRole.Local, "Community"), new(BlocRole.Local, "Delegates")]));
    }
}
