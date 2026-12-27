using WorldSim.Server;

namespace WorldSim.Tests;

public sealed class PoliticalLabelsTests
{
    [Theory]
    [InlineData("Civic list")]
    [InlineData("Civic list · Bristol 2027")]
    [InlineData("Common list · East · West")]
    public void OrdinaryPartyLabelsKeepTheOriginalString(string party)
    {
        Assert.Same(party, PoliticalViews.PartyLabel(party));
    }

    [Theory]
    [InlineData("Civic list · Bristol 2027 · Former leader", "Civic list · Bristol 2027")]
    [InlineData("Civic list · Bristol 2027 · Former leader · Deputy", "Civic list · Bristol 2027")]
    [InlineData("Civic list · office/732212/Chair", "Civic list")]
    [InlineData("nominee/p1/730120", PoliticalViews.Nonpartisan)]
    [InlineData("acting/test/730120", PoliticalViews.Nonpartisan)]
    [InlineData("executive/test/730120", PoliticalViews.Nonpartisan)]
    [InlineData("office/730120/Chair", PoliticalViews.Nonpartisan)]
    [InlineData("Independent list Ivan Grubišić", "Independents")]
    public void ReusedLabelsAndFallbackAffiliationsNeverRevealTheOfficeholder(string raw, string expected)
    {
        Assert.Equal(expected, PoliticalViews.PartyLabel(raw));
        Assert.Equal(expected, PoliticalViews.Affiliation(null, null, fallback: raw));
    }

    [Theory]
    [InlineData("Party congress", "Party · 56.0%", "Party · 56.0%")]
    [InlineData("Party congress", "Party · Former chair · 65.2%", "Party · 65.2%")]
    [InlineData("Party congress", "Party · East 2030 · 64.5%", "Party · East 2030 · 64.5%")]
    [InlineData("Party congress", "Party · East 2030 · Former chair · 64.5%", "Party · East 2030 · 64.5%")]
    [InlineData("Party congress", "Party · office/730120/Chair · 63.0%", "Party · 63.0%")]
    [InlineData("Party congress", "Denmark Democrats - Inger Støjberg · 61%", "Denmark Democrats · 61%")]
    [InlineData("Cabinet", "Minority · Denmark Democrats - Inger Støjberg", "Denmark Democrats")]
    [InlineData("Cabinet", "Coalition · Party · East 2030 · Former chair", "Party · East 2030")]
    [InlineData("Succession", "Party · East 2030 · Former leader confirmed successor", "Party · East 2030")]
    [InlineData("Regime transition", "Assembly → Council", "Assembly → Council")]
    public void HistoricalRecordsKeepThePartyAndVoteWithoutPersonalNames(string kind, string detail, string expected)
    {
        Assert.Equal(expected, PoliticalViews.Detail(kind, detail));
    }
}
