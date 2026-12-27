using System.Collections.Immutable;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void ToleranceDoesNotTurnTheOppositionIntoCabinetVotes()
    {
        var c = RegimeCountry("CZE");
        var def = Scenario.Countries.Single(d => d.Id == c.Id);
        var house = c.Assembly!;
        var tolerance = Assert.IsType<ConfidenceAgreement>(house.Confidence);
        Assert.True(tolerance.AbstainOnly);
        Assert.Equal("CZ5", Assert.Single(tolerance.Parties));
        Assert.Equal("CZ2", Assert.Single(house.Cabinet!));
        Assert.Equal(74, house.Seats["CZ2"]);
        Assert.Equal(63, house.Seats["CZ5"]);
        var day = c.Politics!.AsOf.AddDays(10);
        Assert.True(tolerance.Active(day));
        Assert.False(tolerance.Backs("CZ5", day));
        Assert.Null(tolerance.Without("CZ5"));
        Assert.Same(tolerance, tolerance.Without("CZ2"));
        var nomination = new CabinetAppointment(day, ["CZ2"], new(null, "CZ2", "Party"), tolerance)
        {
            Negotiated = true,
            Division = new(day, InvestitureRule.Present, new(200, 137), false)
        };
        Assert.False(CabinetSurvival.CanAppoint(c, def, house, nomination));
        // The opposition can leave the chamber to let a minority pass
        // a majority of those present. No supporter is counted twice.
        var honest = nomination with { Division = nomination.Division with { Votes = new(200, 74, 0, 63) } };
        Assert.True(CabinetSurvival.CanAppoint(c, def, house, honest));
        var duplicate = tolerance with { Parties = ["CZ2"], AbstainOnly = false };
        Assert.False(CabinetSurvival.CanAppoint(c, def, house, nomination with { Confidence = duplicate }));
        var rejected = c with
        {
            Institutions = c.Institutions! with
            {
                Government = c.Institutions!.Government! with { SuppressedParty = "CZ5" }
            }
        };
        Assert.False(CivicContinuity.Tolerated(house, rejected, tolerance));
        var seats = house.Seats.ToDictionary();
        seats["CZ5"] = 0;
        Assert.False(CivicContinuity.Tolerated(house with { Seats = seats }, c, tolerance));
        var missing = c with { Politics = c.Politics with { Parties = [.. c.Politics.Parties.Where(p => p.Id != "CZ5")] } };
        Assert.False(CivicContinuity.Tolerated(house, missing, tolerance));
        var broken = CivicContinuity.Review(rejected, def, new(2000, 3, 1), null);
        Assert.Null(broken.Assembly!.Confidence);
        Assert.Equal(new DateOnly(2000, 3, 1), broken.Assembly.LastConfidenceWithdrawal);
        Assert.Null(AssemblyCalendar.Restore(broken, def, new(2000, 3, 2))!.Confidence);
    }

    [Theory]
    [InlineData("CZE")]
    [InlineData("NZL")]
    public void ToleranceDoesNotPassAnAppropriationOrAuthorizeTechnocrats(string country)
    {
        var c = RegimeCountry(country);
        var life = c.Politics!;
        var day = life.AsOf.AddMonths(1);
        var order = c.Assembly!;
        var a = order.Cabinet![0];
        var b = order.Confidence!.Parties[0];
        var chamber = order with
        {
            Cabinet = [a],
            Seats = new Dictionary<string, int> { [a] = 45, [b] = 55 }
        };
        var opposition = life.Parties.Single(p => p.Id == b);
        var parties = ImmutableArray.Create(life.Parties.Single(p => p.Id == a) with
        {
            Program = opposition.Program with { Defence = 100, Welfare = 50 }
        }, opposition with { Program = opposition.Program with { Defence = 50, Welfare = 50 } });
        var review = new DefenseReview(50, 50, 0, 0, 0, 0, 0, 0, 0, null);
        var agreement = new ConfidenceAgreement([b], "Parliament", day);
        var minority = agreement with { AbstainOnly = true };
        DefenseVote Appropriation(ConfidenceAgreement pact, DateOnly on) => DefensePolitics.Decide(c with
        {
            Assembly = chamber with { Confidence = pact },
            Politics = life with { Parties = parties, Senate = null }
        }, review, 25, 0, "Test", on);
        Assert.Equal(45, Appropriation(minority, day).Yes);
        Assert.Equal(45, Appropriation(agreement, day.AddDays(-1)).Yes);
        Assert.Equal(100, Appropriation(agreement, day).Yes);
        var interim = chamber with { Cabinet = [], Caretaker = true, Confidence = minority };
        Assert.False(CaretakerMandate.Supported(interim, day));
        Assert.True(CaretakerMandate.Supported(interim with { Confidence = agreement }, day));
    }

    [Fact]
    public void ToleranceCanBeNegotiatedOnAnEstablishedRelationship()
    {
        var c = RegimeCountry("DNK");
        var life = c.Politics!;
        var parties = life.Parties.Take(3).Select((p, i) => p with
        {
            Program = life.Parties[0].Program with { Liberties = i == 2 ? 0 : 85 },
            Admitted = true
        }).ToImmutableArray();
        var ids = parties.Select(p => p.Id).ToArray();
        var house = c.Assembly! with
        {
            Cabinet = null,
            Confidence = null,
            Seats = new Dictionary<string, int> { [ids[0]] = 84, [ids[1]] = 16, [ids[2]] = 100 }
        };
        CabinetOffer Propose(double trust) => PoliticalBallots.Negotiate(life with
        {
            Parties = parties,
            PartiesDetail = life.PartiesDetail! with { Relations = [new(ids[0], ids[1], trust)] }
        }, house, ids, 101, InvestitureRule.NoMajorityAgainst, requiredLeader: ids[0]);
        Assert.Null(Propose(48).Confidence);
        var proposal = Propose(65);
        Assert.True(proposal.Confidence!.AbstainOnly);
        Assert.Equal(ids[1], Assert.Single(proposal.Confidence.Parties));
        Assert.Equal(84, proposal.Division.Yes);
        Assert.Equal(16, proposal.Division.Abstain);
        Assert.Equal(100, proposal.Division.No);
    }
}
