using System.Collections.Immutable;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void InvestitureDistinguishesAbsenceAbstentionAndANegativeMajority()
    {
        var votes = new ConfidenceDivision(200, 99, 3);
        Assert.Equal(98, votes.No);
        Assert.Equal(200, votes.Present);
        Assert.True(votes.Approves(InvestitureRule.Cast));
        Assert.False(votes.Approves(InvestitureRule.Present));
        Assert.False(votes.Approves(InvestitureRule.Absolute));
        var absent = votes with { Abstain = 0, Absent = 3 };
        Assert.Equal(98, absent.No);
        Assert.Equal(197, absent.Present);
        Assert.True(absent.Approves(InvestitureRule.Present));
        Assert.False(absent.Approves(InvestitureRule.Absolute));
        Assert.False(votes.Approves(InvestitureRule.SecondBallot));
        Assert.True(votes.Approves(InvestitureRule.SecondBallot, second: true));
        Assert.False(new ConfidenceDivision(200, 99, 2).Approves(InvestitureRule.Cast));
        Assert.True(new ConfidenceDivision(200, 80, 20).Approves(InvestitureRule.NoMajorityAgainst));
        Assert.False(new ConfidenceDivision(200, 80, 19).Approves(InvestitureRule.NoMajorityAgainst));
        Assert.False(new ConfidenceDivision(200, 31, 0, 140).Approves(InvestitureRule.Present));
        Assert.False(new ConfidenceDivision(300, 119, 0, 70).Approves(InvestitureRule.TwoFifths));
        Assert.True(new ConfidenceDivision(300, 120, 0, 70).Approves(InvestitureRule.TwoFifths));
        foreach (var rule in Enum.GetValues<InvestitureRule>())
        {
            Assert.False(default(ConfidenceDivision).Approves(rule));
            Assert.False(new ConfidenceDivision(200, 110, 30, 65).Approves(rule));
            Assert.False(new ConfidenceDivision(200, 120, -1).Approves(rule));
            Assert.True(new ConfidenceDivision(200, 101).Approves(rule));
        }
    }

    [Fact]
    public void InvestitureOnASecondBallotCannotOverrideConstructiveNoConfidence()
    {
        var c = RegimeCountry("CZE");
        var life = c.Politics!;
        var platform = life.Parties[0].Program with { Liberties = 85 };
        var parties = life.Parties.Take(3).Select((p, i) => p with
        {
            Program = platform with { Liberties = i == 2 ? 0 : 85 },
            Admitted = true
        }).ToImmutableArray();
        var ids = parties.Select(p => p.Id).ToArray();
        var model = life with { Parties = parties, PartiesDetail = null, Trust = 55 };
        var seats = c.Assembly! with
        {
            Seats = new Dictionary<string, int> { [ids[0]] = 96, [ids[1]] = 10, [ids[2]] = 94 },
            Cabinet = null
        };
        var rules = RegimeCountry("ESP").Institutions!.Government!.Charter!;
        var simple = PoliticalBallots.Negotiate(model, seats, ids, 101, InvestitureRule.Cast, requiredLeader: ids[0]);
        // Partners may also offer a positive coalition. Keep the second party
        // open to abstention but unable to deliver an investiture majority.
        var divided = seats with
        {
            Seats = new Dictionary<string, int>
            {
                [ids[0]] = 96,
                [ids[1]] = 4,
                [ids[2]] = 95,
                ["vacant"] = 5,
                ["independent"] = 5
            }
        };
        Assert.True(simple.Supported(101, rules));
        var second = new CabinetOffer([ids[0]], null, 25, 99, 3, true)
        {
            Division = new(200, 99, 3),
            Rule = InvestitureRule.SecondBallot
        };
        Assert.True(second.Supported(101, rules));
        Assert.False(second.Supported(101, rules, replacing: true));
        Assert.True(second.SecondBallot);
        Assert.False(second.Supported(101, c.Institutions!.Government!.Charter));
        Assert.Equal(200, PoliticalBallots.Occupied(divided));
        var negative = PoliticalBallots.Negotiate(model, divided, ids, 101, InvestitureRule.NoInitialVote, requiredLeader: ids[0]);
        Assert.True(negative.Supported(101, RegimeCountry("FRA").Institutions!.Government!.Charter));
        Assert.Null(negative.Ballot(life.AsOf));
    }

    [Fact]
    public void InvestitureRejectsStaleAgreementsAndPreservesTheOutgoingMandate()
    {
        var c = RegimeCountry("CZE");
        var def = Scenario.Countries.Single(d => d.Id == c.Id);
        var date = c.Politics!.AsOf.AddDays(10);
        var member = c.Politics.Parties.First(p => p.Admitted);
        var gov = c.Institutions!.Government!;
        var report = new InvestitureResult(date, InvestitureRule.Present, new(200, 101), false);
        var proposal = new CabinetAppointment(date, [member.Id], new(null, member.Id, member.Name))
        {
            Division = report,
            Negotiated = true
        };
        var house = c.Assembly! with
        {
            Seats = new Dictionary<string, int> { [member.Id] = 101, ["other"] = 99 },
            Cabinet = [member.Id],
            Confidence = null,
            Pending = proposal
        };
        var ready = c with { Assembly = house };
        Assert.True(CabinetSurvival.CanAppoint(ready, def, house, proposal));
        var afterCrossing = house with
        {
            Seats = new Dictionary<string, int> { [member.Id] = 94, ["other"] = 106 }
        };
        Assert.False(CabinetSurvival.CanAppoint(ready, def, afterCrossing, proposal));
        Assert.False(CabinetSurvival.CanAppoint(ready, def, house,
            proposal with { Division = report with { Votes = new(200, 100) } }));
        var barred = ready with
        {
            Institutions = c.Institutions with { Government = gov with { SuppressedParty = member.Id } }
        };
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var cancelled = AssemblyCalendar.Appoint(barred, def, date, events);
        Assert.Equal(c.GovernmentTerm, cancelled.GovernmentTerm);
        Assert.Equal(c.NationalOffice, cancelled.NationalOffice);
        Assert.True(cancelled.Assembly!.Caretaker);
        Assert.Null(cancelled.Assembly.Pending);
        Assert.Null(cancelled.Assembly.Investiture);
        Assert.Equal("cabinet_formation_failed", Assert.Single(events).Type);
        var challenge = barred with { Assembly = house with { Pending = proposal with { LeadershipChange = true } } };
        Assert.False(AssemblyCalendar.Appoint(challenge, def, date, null).Assembly!.Caretaker);
    }

    [Fact]
    public void InvestitureDoesNotInventAVoteWhenConfidenceIsTestedOnSubsequentBusiness()
    {
        var country = RegimeCountry("GBR");
        var rule = country.Institutions!.Government!.Charter!.Procedure.Investiture;
        Assert.Equal(InvestitureRule.Convention, rule);
        Assert.False(rule.RequiresVote());
        Assert.False(new ConfidenceDivision(100, 40, 20).Approves(rule));
        Assert.True(new ConfidenceDivision(100, 41, 20).Approves(rule));
        var offer = new CabinetOffer(["governing"], null, 2, 55, 0, false)
        {
            Rule = rule,
            Division = new(100, 55)
        };
        Assert.Null(offer.Ballot(country.Politics!.AsOf));
    }

    [Fact]
    public void InvestiturePublishesCompletedVoteOnTheAppointmentDateOnly()
    {
        var c = RegimeCountry("CZE");
        var house = c.Assembly!;
        var date = c.Politics!.AsOf.AddDays(10);
        var leader = c.Politics.Parties.First(p => p.Id == house.Cabinet![0]);
        var profile = Scenario.Countries.Single(d => d.Id == c.Id);
        var report = new InvestitureResult(date, InvestitureRule.Present, new(200, 99, 0, 3), false);
        var transfer = new CabinetAppointment(date, [leader.Id], new(null, leader.Id, leader.Name)) { Division = report };
        var before = c with { Assembly = house with { Pending = transfer } };
        Assert.Null(before.Assembly.Investiture);
        Assert.Same(before, AssemblyCalendar.Appoint(before, profile, date.AddDays(-1), null));
        var next = AssemblyCalendar.Appoint(before, profile, date, null);
        Assert.Equal(report, next.Assembly!.Investiture);
        Assert.Null(next.Assembly.Pending);
        var caretaker = next with
        {
            Assembly = next.Assembly with { Pending = CaretakerMandate.Appointment(date.AddDays(7)) }
        };
        Assert.Null(AssemblyCalendar.Appoint(caretaker, profile, date.AddDays(7), null).Assembly!.Investiture);
    }
}
