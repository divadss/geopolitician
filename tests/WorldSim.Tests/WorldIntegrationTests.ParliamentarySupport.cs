using System.Collections.Immutable;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Theory]
    [InlineData("AUT")]
    [InlineData("NLD")]
    [InlineData("LUX")]
    public void SupplyAndCensureAreSeparateWhenNoInitialVoteIsRequired(string country)
    {
        var rules = RegimeCountry(country).Institutions!.Government!.Charter!.Procedure;
        Assert.Equal(InvestitureRule.NoInitialVote, rules.Investiture);
        Assert.True(ParliamentarySupport.SupplyByVotesCast(rules, false));
        var vote = new ParliamentarySupport(100, 40, 20, 0, 20);
        Assert.True(vote.NeedsCensure(rules));
        Assert.False(vote.Funds(true));
        Assert.True(vote.Survives(rules));
        Assert.Equal(40, vote.CensureVotes);
        // Abstaining on supply alone cannot save a ministry from dismissal.
        var lost = vote with { Tolerate = 19, BudgetAbstain = 21 };
        Assert.True(lost.Funds(true));
        Assert.False(lost.Survives(rules));
        Assert.False(lost.Funds(false));
        // A one-off budget deal does not also pledge votes on confidence.
        var deal = lost with { BudgetSupport = 11, BudgetAbstain = 0 };
        Assert.True(deal.Funds(false));
        Assert.False(deal.Survives(rules));
        Assert.Equal(41, deal.CensureVotes);
    }

    [Theory]
    [InlineData("DNK")]
    [InlineData("FRA")]
    public void NegativeParliamentarismStillRequiresAnAbsoluteCensureMajority(string country)
    {
        var rules = RegimeCountry(country).Institutions!.Government!.Charter!.Procedure;
        Assert.True(rules.NegativeConfidence);
        var motion = new ParliamentarySupport(100, 40, 10, 0, 0);
        Assert.False(motion.Funds(true));
        Assert.True(motion.Survives(rules));
        Assert.False((motion with { Tolerate = 9 }).Survives(rules));
    }

    [Fact]
    public void FailedSupplyMakesAWorkingCoalitionPreferableToRepeatingAnUnfundedPact()
    {
        var c = RegimeCountry("AUT");
        var life = c.Politics!;
        var parties = life.Parties.Take(3).Select((p, i) => p with
        {
            Program = life.Parties[0].Program with { Liberties = i == 2 ? 0 : 85 },
            Admitted = true,
            Organization = null
        }).ToImmutableArray();
        var ids = parties.Select(p => p.Id).ToArray();
        var chamber = c.Assembly! with
        {
            Cabinet = [ids[0]],
            Caretaker = true,
            Confidence = null,
            Seats = new Dictionary<string, int> { [ids[0]] = 70, [ids[1]] = 50, [ids[2]] = 80 }
        };
        var history = life.PartiesDetail!;
        CabinetOffer Propose(string funding) => PoliticalBallots.Negotiate(life with
        {
            Parties = parties,
            PartiesDetail = history with
            {
                Relations = [new(ids[0], ids[1], 55, 33)],
                Pact = history.Pact with { Budget = funding, Disputes = 3 }
            }
        }, chamber, ids, 101, InvestitureRule.NoInitialVote, requiredLeader: ids[0]);
        var tolerated = Propose("In force");
        Assert.Equal(ids[0], Assert.Single(tolerated.Cabinet));
        Assert.True(tolerated.Confidence!.AbstainOnly);
        var coalition = Propose("Provisional");
        Assert.Equal(ids[..2], coalition.Cabinet);
        Assert.Null(coalition.Confidence);
        Assert.Equal(120, coalition.Votes);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ANewMinorityMinistryMustStillPassAnInheritedProvisionalBudget(bool tolerated)
    {
        var c = RegimeCountry("AUT");
        var def = Scenario.Countries.Single(d => d.Id == c.Id);
        var life = c.Politics!;
        var details = life.PartiesDetail!;
        var ids = life.Parties.Where(p => p.Admitted).Take(2).Select(p => p.Id).ToArray();
        var parties = life.Parties.Where(p => ids.Contains(p.Id))
            .Select(p => p with { Cohesion = 100 }).ToImmutableArray();
        var chamber = c.Assembly! with
        {
            Cabinet = [ids[0]],
            Caretaker = false,
            Pending = null,
            ConfidenceLostOn = null,
            Seats = new Dictionary<string, int> { [ids[0]] = 40, [ids[1]] = 60 },
            Confidence = tolerated ? new([ids[1]], "Tolerance") { AbstainOnly = true } : null
        };
        var day = life.AsOf.AddMonths(1);
        var review = ClosePoliticalMonth(c with
        {
            Assembly = chamber,
            GovernmentSupport = 72,
            GovernmentTerm = c.GovernmentTerm + 1,
            Politics = life with
            {
                Parties = parties,
                PartiesDetail = details with
                {
                    Pact = details.Pact with { Budget = "Provisional" },
                    Relations = [new(ids[0], ids[1], 10)]
                }
            }
        }, def, day);
        var history = review.Politics!.History;
        Assert.Equal("Provisional", review.Politics.PartiesDetail!.Pact.Budget);
        Assert.Equal(40, review.Politics.PartiesDetail.Pact.ConfidenceVotes);
        Assert.Contains(history, e => e.Kind == "Budget");
        if (tolerated)
        {
            Assert.Null(review.Assembly!.ConfidenceLostOn);
            Assert.Null(review.Assembly.Pending);
            Assert.Equal(c.NextElection, review.NextElection);
            Assert.Contains(history, e => e.Kind == "No-confidence motion rejected");
        }
        else
        {
            Assert.Equal(day, review.Assembly!.ConfidenceLostOn);
            Assert.Contains(history, e => e.Kind == "No-confidence motion carried");
            Assert.Equal(ids[1], Assert.Single(review.Assembly.Pending!.Parties));
        }
    }
}
