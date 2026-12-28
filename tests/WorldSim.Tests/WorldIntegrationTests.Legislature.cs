using System.Text.Json;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Theory]
    [InlineData(AssentRule.Formal, 51, 51, true, "Assented")]
    [InlineData(AssentRule.Return, 51, 51, false, "Returned for reconsideration")]
    [InlineData(AssentRule.Majority, 51, 51, true, "Veto overridden")]
    [InlineData(AssentRule.ThreeFifths, 59, 70, true, "Vetoed")]
    [InlineData(AssentRule.ThreeFifths, 60, 60, true, "Veto overridden")]
    [InlineData(AssentRule.TwoThirds, 66, 75, true, "Vetoed")]
    [InlineData(AssentRule.TwoThirds, 99, 66, true, "Vetoed")]
    [InlineData(AssentRule.TwoThirds, 67, 67, true, "Veto overridden")]
    [InlineData(AssentRule.Absolute, 100, 100, true, "Vetoed")]
    [InlineData(AssentRule.Judicial, 90, 90, true, "Constitutional objection")]
    public void LegislativeVetoRequiresTheRightMajorityInEachChamber(AssentRule rule, int lower,
        int upper, bool secondReading, string result)
    {
        Assert.Equal(result, LegislativeConsent.Assent(rule, true, lower, 100, upper, 100, secondReading));
        Assert.Equal("Assented", LegislativeConsent.Assent(rule, false, lower, 100, upper, 100, secondReading));
    }

    [Fact]
    public void LegislativeDissolutionObservesConfidenceTimeAndTheGoverningCharter()
    {
        var c = RegimeCountry("FRA");
        var g = c.Institutions!.Government!;
        var on = g.Reviewed;
        Assert.True(LegislativeConsent.MayDissolve(c, on, false));
        Assert.False(LegislativeConsent.MayDissolve(c, on, true, emergency: true));
        Assert.False(LegislativeConsent.MayDissolve(WithOrder(c, g with
        {
            Legislature = new(0, 0, "Funded", on.AddMonths(-11))
        }), on, true));
        Assert.True(LegislativeConsent.MayDissolve(WithOrder(c, g with
        {
            Legislature = new(0, 0, "Funded", on.AddMonths(-12))
        }), on, true));
        var german = RegimeCountry("DEU").Institutions!.Government!.Charter!;
        var fixedTerm = RegimeCountry("USA").Institutions!.Government!.Charter!;
        var revised = WithOrder(c, g with { Charter = german });
        Assert.False(LegislativeConsent.MayDissolve(revised, on, false));
        Assert.True(LegislativeConsent.MayDissolve(revised, on, true));
        Assert.False(LegislativeConsent.MayDissolve(WithOrder(c, g with { Charter = fixedTerm }), on, true));
        Assert.False(LegislativeConsent.CanReplace(german, false, true));
        Assert.True(LegislativeConsent.CanReplace(german, true, false));
        Assert.True(LegislativeConsent.CanReplace(g.Charter, false, true));
    }

    [Fact]
    public void LegislativeBudgetLapsesThenRecoversWithoutStackingFundingRestrictions()
    {
        var c = RegimeCountry("FRA");
        var order = c.Institutions!.Government!;
        var g = order with
        {
            Charter = order.Charter! with { Articles = new(AppropriationMonths: 1) }
        };
        var blocked = c with { Assembly = c.Assembly! with { Caretaker = true, ConfidenceLostOn = order.Reviewed } };
        var on = new DateOnly(2104, c.PublicAccounts!.Law.Start.Month, 1);
        Assert.Equal("Funded", LegislativeConsent.Track(blocked, g, on.AddMonths(-1), 0).Appropriations);
        var provisional = LegislativeConsent.Track(blocked, g, on, 0);
        Assert.Equal("Continuing resolution", provisional.Appropriations);
        var restored = JsonSerializer.Deserialize<LegislativeCrisis>(JsonSerializer.Serialize(provisional))!;
        var suspended = LegislativeConsent.Track(blocked, g with { Legislature = restored }, on.AddMonths(1), 0);
        Assert.Equal("Shutdown", suspended.Appropriations);
        Assert.Equal(.88, LegislativeConsent.Spending(c.Politics!, g with { Legislature = suspended }));
        var agreed = LegislativeConsent.Track(c, g with { Legislature = suspended }, on.AddMonths(2), 1);
        Assert.Equal("Funded", agreed.Appropriations);
        Assert.Equal(0, agreed.BudgetMonths);
        Assert.Equal(1, LegislativeConsent.Spending(c.Politics!, g with { Legislature = agreed }));
        var us = RegimeCountry("USA");
        Assert.Equal(FederalPolitics.Funding(us.Politics!.Congress),
            LegislativeConsent.Spending(us.Politics, us.Institutions!.Government! with { Legislature = suspended }));
    }

    [Fact]
    public void LegislativeImpeachmentCanRemoveOrAcquitWithoutKillingTheHolder()
    {
        var c = RegimeCountry("USA");
        var g = c.Institutions!.Government!;
        var holder = c.ExecutiveCycle!.Officeholder;
        var charge = new ImpeachmentCase(g.Reviewed, holder.PartyId, 90, 300, 218, "Indicted");
        var subject = WithOrder(c, g with
        {
            Cooldown = 6,
            Legislature = new(0, 0, "Funded", Case: charge)
        }) with
        {
            Politics = c.Politics! with
            {
                Senate = new Dictionary<string, int> { ["opposition"] = 100 },
                Power = c.Politics.Power with { Corruption = 99, Approval = 6 }
            }
        };
        var judgement = Enumerable.Range(1, 150).Select(seed => ReviewOrder(subject, new(), seed))
            .First(s => s.Institutions!.Government!.Legislature?.Case?.Status == "Removed");
        Assert.True(judgement.ExecutiveCycle!.Officeholder.Acting);
        Assert.Equal(c.ExecutiveCycle.DeceasedOfficeholders, judgement.ExecutiveCycle.DeceasedOfficeholders);
        Assert.True(judgement.ExecutiveCycle.NextElection < c.ExecutiveCycle.NextElection);
        Assert.Equal(c.Assembly, judgement.Assembly);
        var insufficient = subject with
        {
            Politics = subject.Politics with
            {
                Senate = new Dictionary<string, int> { [holder.PartyId!] = 100 },
                Power = subject.Politics.Power with { Corruption = 0, Approval = 90 }
            }
        };
        var acquitted = ReviewOrder(insufficient, new());
        Assert.Equal("Acquitted", acquitted.Institutions!.Government!.Legislature!.Case!.Status);
        Assert.Equal(c.ExecutiveCycle, acquitted.ExecutiveCycle);
    }

    [Fact]
    public void LegislativeInvestiturePreservesTheExistingParliamentAndItsTerm()
    {
        var c = RegimeCountry("ZAF");
        var g = c.Institutions!.Government!;
        var active = WithOrder(c, g with { Indirect = g.Indirect! with { Next = g.Reviewed.AddMonths(1) } });
        var result = ReviewOrder(active, new());
        var office = result.Institutions!.Government!.Indirect!;
        Assert.True(office.Votes > 0);
        Assert.False(office.Acting);
        Assert.Equal(result.NextElection, office.Next);
        Assert.Equal(result.Assembly, c.Assembly);
        Assert.Equal(c.NextElection, result.NextElection);
        Assert.Equal(office.Party, PoliticalMonth.IncumbentId(result));
        Assert.Equal(office, ReviewOrder(result, new()).Institutions!.Government!.Indirect);
    }
}
