using System.Collections.Immutable;
using System.Text.Json;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Theory]
    [InlineData("BIH", 3, 8)]
    [InlineData("SMR", 2, 0)]
    [InlineData("CHE", 7, 12)]
    public void SharingRotatesTheCollectiveOfficeWithoutDismissingTheCabinet(string id, int seats, int interval)
    {
        var c = RegimeCountry(id);
        var g = c.Institutions!.Government!;
        var college = Assert.IsType<CollectivePresidency>(g.College);
        Assert.Equal(seats, college.Delegates.Length);
        Assert.True(college.Vote > g.Reviewed);
        Assert.InRange(college.Consensus, 0, 100);
        Assert.Null(g.Indirect);
        if (id == "BIH")
        {
            Assert.Equal(3, college.Delegates.DistinctBy(x => x.Group).Count());
            Assert.All(college.Delegates, seat => Assert.NotNull(seat.Party));
        }
        var when = interval == 0 ? college.Vote : college.ChairSince.AddMonths(interval);
        var next = ReviewOrder(WithOrder(c, g with { Reviewed = when.AddMonths(-1), Cooldown = 12 }), new(Army: false));
        var after = next.Institutions!.Government!.College!;
        if (interval > 0)
        {
            Assert.Equal(when, after.ChairSince);
            Assert.Equal((college.Chair + 1) % seats, after.Chair);
            Assert.Equal(college.Delegates, after.Delegates);
        }
        else
        {
            Assert.Equal(when, after.Elected);
            Assert.Equal(when.AddMonths(6), after.Vote);
        }
        Assert.Equal(c.GovernmentTerm, next.GovernmentTerm);
        var independent = new ConstitutionalRules(ExecutiveModel.Parliamentary, HeadSelection.Parliament, 7);
        var ended = ReviewOrder(WithOrder(c, g with { Charter = independent, Cooldown = 3 }), new(Army: false));
        Assert.Null(ended.Institutions!.Government!.College);
    }

    [Fact]
    public void SharingProtectsGroupInterestsOnlyWhereThereIsARealBlockingMandate()
    {
        var c = RegimeCountry("BIH");
        var rules = c.Institutions!.Government!.Charter!.Sharing!;
        var group = rules.Groups!.Value[0];
        var chamber = c.Assembly!;
        var votes = chamber.Seats.ToDictionary();
        foreach (var list in group.Lists) votes[list] = 0;
        var bill = new Bill("Regional powers", Scenario.Start, null, 0, 0, "Proposed", 0);
        Assert.True(votes.Values.Sum() * 2 > PoliticalBallots.Occupied(chamber));
        Assert.Equal(group.Id, PowerSharing.ObjectingGroup(rules, chamber, bill, votes));
        Assert.Null(PowerSharing.ObjectingGroup(rules, chamber, bill with { Title = "Tax reform" }, votes));
        Assert.Null(PowerSharing.ObjectingGroup(rules, chamber with { Seats = votes }, bill, votes));
        Assert.Null(PowerSharing.ObjectingGroup(rules with { VitalInterest = false }, chamber, bill, votes));
        Assert.Null(PowerSharing.ObjectingGroup(rules, chamber, bill, chamber.Seats));
    }

    [Fact]
    public void SharingReservesPortfoliosAndInvitesPartiesAcrossTheConfidenceDivide()
    {
        var c = RegimeCountry("LBN");
        var cabinet = c.Politics!.Ministers;
        Assert.Equal(6, cabinet.Length);
        Assert.Equal(3, cabinet.Count(m => m.Community == "Christian"));
        Assert.Equal(3, cabinet.Count(m => m.Community == "Muslim"));
        var law = c.Institutions!.Government!.Charter!.Sharing!;
        Assert.Equal(cabinet, PowerSharing.Distribute(law, cabinet, c.Assembly, c.Politics.Parties));
        var fiji = RegimeCountry("FJI");
        var life = fiji.Politics!;
        var guaranteed = life.Parties.Where(p => fiji.Assembly!.Seats.GetValueOrDefault(p.Id) * 10 >=
            PoliticalBallots.Occupied(fiji.Assembly)).ToArray();
        Assert.True(guaranteed.Length >= 3);
        Assert.All(guaranteed, p => Assert.Contains(life.Ministers, m => m.Party == p.Name));
        var authority = RegimeCountry("BWA").Institutions!.Government!.Charter!.Sharing!;
        Assert.Equal(ChiefsRole.Referral, authority.Chiefs);
        Assert.True(PowerSharing.ConsultChiefs(authority, "Regional powers"));
        Assert.False(PowerSharing.ConsultChiefs(authority, "Payroll relief"));
        Assert.False(PowerSharing.ConsultChiefs(authority with { Chiefs = ChiefsRole.None }, "Regional powers"));
    }

    [Fact]
    public void SharingDisqualificationsExpireAndDoNotConfiscateLegislativeSeats()
    {
        var c = RegimeCountry("IRN");
        var life = c.Politics!;
        var order = c.Institutions!.Government!;
        var election = c.NextElection;
        var start = order.Reviewed;
        Assert.NotNull(order.Vetting);
        Assert.Equal("servants-of-irans-construction", PowerSharing.Alliance(order.Charter, "IR-REFORM"));
        Assert.Equal("IR-REFORM", PowerSharing.Alliance(null, "IR-REFORM"));
        var challengers = life.Parties.Select((p, index) => p with
        {
            Admitted = true,
            Loyalty = 20,
            Program = p.Program with { Secularism = index == 0 ? 10 : 98, Liberties = index == 0 ? 5 : 94 }
        }).ToImmutableArray();
        var axes = c.Institutions.Practice.Axes with { Secularity = 8, ExecutiveChecks = 14, CivilLiberties = 15 };
        var closed = PowerSharing.Screen(challengers, start, election, axes, life.Power, _ => 0);
        Assert.Equal(challengers.Length - 1, closed.Excluded.Length);
        var excluded = closed.Excluded[0];
        Assert.True(closed.Bars(excluded, start));
        Assert.True(closed.Bars(excluded, election));
        Assert.False(closed.Bars(excluded, closed.Expires));
        var known = JsonSerializer.Deserialize<CandidateReview>(JsonSerializer.Serialize(closed));
        Assert.True(known!.Bars(excluded, start));
        var law = order.Charter! with { Articles = new(GuardianReview: false) };
        var after = ReviewOrder(WithOrder(c, order with { Charter = law, Vetting = closed }), new(Army: false));
        Assert.Null(after.Institutions!.Government!.Vetting);
        Assert.Equal(c.Assembly!.Seats, after.Assembly!.Seats);
    }

    [Fact]
    public void CivicPetitionsCannotCountTheSameVoterTwiceOrOverflowLargeElectorates()
    {
        var vote = CivicCalendar.Rules(null, true, 250000);
        Assert.Equal(2500, vote!.Petition);
        Assert.Equal(5000, vote.Initiative);
        Assert.Null(CivicCalendar.Rules(null, false, 250000));
        Assert.Equal(100, CivicCalendar.Collect(98, 100, 100, 50, true));
        Assert.Equal(3_000_000_000L, CivicCalendar.Collect(2_900_000_000L, 3_000_000_000L, 100, 50, false));
        var petition = CivicCalendar.Call(vote, NeutralityRule.None, "Housing", Scenario.Start)!;
        Assert.Equal(2500, petition.Required);
        Assert.Equal(Scenario.Start.AddDays(vote.PetitionDays), petition.Deadline);
        var repeal = RegimeCountry("ITA").Institutions!.Government!.Charter!.Civic!;
        Assert.Equal(500000, repeal.Petition);
        Assert.Null(CivicCalendar.Call(repeal, NeutralityRule.None, "Tax reform", Scenario.Start));
        Assert.False(CivicCalendar.MayRepeal("Tax reform"));
        Assert.False(CivicCalendar.MayRepeal("Collective defence mandate"));
        Assert.True(CivicCalendar.MayRepeal("Regional powers"));
        Assert.False(CivicCalendar.Accepted(88, 0, 0, false, .5, repeal.Quorum));
        Assert.True(CivicCalendar.Accepted(52, 0, 0, false, .51, repeal.Quorum));
    }

    [Fact]
    public void CivicTerritoriesVoteNationallyAndOnlyStatesFormTheSecondMajority()
    {
        var c = RegimeCountry("AUS");
        var rules = c.Institutions!.Government!.Charter!.Civic!;
        Assert.Equal(6, c.Politics!.Regions.Sum(r => CivicCalendar.Weight(rules, r.Id)));
        Assert.Equal(0, CivicCalendar.Weight(rules, "AU-NT"));
        Assert.Equal(1, CivicCalendar.Weight(rules, "AU-TAS"));
        Assert.False(CivicCalendar.Accepted(75, 3, 6, true));
        Assert.True(CivicCalendar.Accepted(51, 4, 6, true));
        Assert.Null(CivicCalendar.Call(rules, NeutralityRule.None, "Education", Scenario.Start));
        Assert.True(CivicCalendar.Call(rules, NeutralityRule.None, "Executive powers", Scenario.Start)!.DoubleMajority);
    }

    [Theory]
    [InlineData("CZE")]
    [InlineData("IRL")]
    public void CivicNeutralityFollowsTheCurrentCharterAndItsDefenceMandate(string id)
    {
        var c = RegimeCountry(id);
        var order = c.Institutions!.Government!;
        var joined = WithOrder(c, order with { Charter = order.Charter! with { Neutrality = NeutralityRule.None } });
        var neutral = WithOrder(c, order with { Charter = order.Charter! with { Neutrality = NeutralityRule.Qualified } });
        Assert.True(CollectiveDefense.CanCommit(joined));
        Assert.False(CollectiveDefense.CanCommit(neutral));
        Assert.True(CollectiveDefense.CanCommit(neutral with { Politics = c.Politics! with { DefenseMandate = true } }));
        Assert.Null(CivicCalendar.Call(null, NeutralityRule.Qualified, "Collective defence mandate", Scenario.Start));
        Assert.NotNull(CivicCalendar.Call(null, NeutralityRule.Referendum, "Collective defence mandate", Scenario.Start));
    }
}
