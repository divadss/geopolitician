using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void PoliticalFormAndSuccessionTravelWithTheConstitutionAndExpireWithIt()
    {
        Assert.Equal(198, Scenario.Countries.Length);
        foreach (var item in Scenario.Countries)
        {
            var country = item with { Institutions = null };
            var charter = Assert.IsType<ConstitutionalRules>(country.Charter);
            var opening = InstitutionProfiles.Opening(country);
            Assert.Equal(charter.Form, opening.Form);
            if (charter is { Head: HeadSelection.PartyCongress, Leadership.Basis: LeadershipBasis.Family })
            {
                Assert.Equal("Party leadership election", charter.Succession);
                Assert.Equal("Dynastic succession", opening.Succession);
            }
            else Assert.Equal(charter.Succession, opening.Succession);
            var other = InstitutionProfiles.Opening(country with { Id = "renamed" });
            Assert.Equal(opening, other);
            var republic = new ConstitutionalRules(ExecutiveModel.Presidential, HeadSelection.Popular, 69);
            var changed = InstitutionProfiles.Opening(country with { Charter = republic });
            Assert.Equal("Republic", changed.Form);
            Assert.Equal("Direct presidential election", changed.Succession);
        }
    }

    [Theory]
    [InlineData("MCO", "Principality", "Dynastic succession")]
    [InlineData("LIE", "Principality", "Dynastic succession")]
    [InlineData("LUX", "Grand duchy", "Dynastic succession")]
    [InlineData("VAT", "Elective monarchy", "Papal conclave")]
    [InlineData("AND", "Co-principality", "Joint heads of state by office")]
    [InlineData("TON", "Constitutional monarchy", "Dynastic succession")]
    public void PoliticalFormUsesTheLegalOfficeEvenWhenPracticeDiffers(string id, string form, string succession)
    {
        var definition = Scenario.Countries.Single(d => d.Id == id);
        var charter = definition.Charter!;
        var profile = InstitutionProfiles.Opening(definition);
        Assert.Equal(form, profile.Form);
        Assert.Equal(succession, profile.Succession);
        var state = RegimeCountry(id).Institutions!.Government!;
        Assert.True(state.Monarchy);
        Assert.True((state with { Charter = null, Form = form }).Monarchy);
        Assert.False((state with { Charter = new(ExecutiveModel.Parliamentary, HeadSelection.Parliament, 9) }).Monarchy);
        var foreign = charter.Head == HeadSelection.RoyalElection ? RoyalOffice.Prince : RoyalOffice.Pontiff;
        var conflicting = charter with { Crown = charter.Crown! with { Office = foreign } };
        Assert.Throws<InvalidDataException>(() => conflicting.Validate(id));
    }

    [Fact]
    public void PoliticalFormDoesNotMistakeKnowledgeOfThePollDateForOpenCompetition()
    {
        var country = Scenario.Countries.Single(c => c.Id == "TON");
        var law = country.ElectionLaw!;
        var rules = country.Charter! with { Rights = new(27, 24, 31) };
        InstitutionalProfile At(ElectionLaw? schedule) =>
            InstitutionProfiles.Opening(country with { Id = "changed", Institutions = null, ElectionLaw = schedule, Charter = rules });
        var recorded = At(law with { HasObservedFirstPoll = true });
        Assert.Equal(27, recorded.Laws.Axes.Competition);
        Assert.Equal(recorded.Laws.Axes.Competition, At(null).Laws.Axes.Competition);
        Assert.Equal(recorded.Laws.Axes.Competition, At(law with { HasObservedFirstPoll = false }).Laws.Axes.Competition);
    }
}
