using System.Collections.Immutable;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void DivisorAllocationPreservesTiesExcludedListsAndSeatsAlreadyAwarded(bool sainte)
    {
        var random = new Random(1918);
        for (int sample = 0; sample < 40; sample++)
        {
            var size = random.Next(1, 21);
            var votes = Enumerable.Range(0, size).Reverse().ToDictionary(i => "list-" + i, _ => (double)random.Next(10));
            var threshold = sample % 5 == 0 ? 80 : sample % 3 == 0 ? 5 : 0;
            var cutoff = votes.Values.Sum() * threshold / 100;
            var eligible = votes.Where(e => e.Value > 0 && e.Value >= cutoff).OrderBy(e => e.Key, StringComparer.Ordinal).ToArray();
            if (eligible.Length == 0) eligible = [votes.MaxBy(e => e.Value)];
            var seats = random.Next(0, 100);
            var before = new Dictionary<string, int> { ["list-0"] = 6, ["reserved"] = 4 };
            var expected = new Dictionary<string, int>(before);
            for (var seat = 0; seat < seats; seat++)
            {
                var winner = eligible.MaxBy(e => e.Value / (1 + (sainte ? 2 : 1) * expected.GetValueOrDefault(e.Key)));
                expected[winner.Key] = expected.GetValueOrDefault(winner.Key) + 1;
            }
            var result = PoliticalBallots.Divide(votes, seats, threshold, sainte, before);
            Assert.Same(before, result);
            Assert.Equal(expected.ToArray(), result.ToArray());
        }
    }

    [Fact]
    public void CabinetNegotiationsCannotInstallAnUnsupportedPluralityOrAnExcludedParty()
    {
        var c = RegimeCountry("CZE");
        var life = c.Politics!;
        var parties = life.Parties.Take(2).Select((p, i) => p with
        {
            Admitted = true,
            Program = p.Program with { Liberties = i == 0 ? 0 : 100 }
        }).ToImmutableArray();
        var ids = parties.Select(p => p.Id).ToArray();
        var chamber = c.Assembly! with { Seats = new Dictionary<string, int> { [ids[0]] = 100, [ids[1]] = 100 } };
        var first = PoliticalBallots.Negotiate(life with { Parties = parties }, chamber, ids, 101);
        Assert.Empty(first.Cabinet);
        Assert.False(first.Supported(101, c.Institutions!.Government!.Charter));
        Assert.False(first.Tolerated);
        var barred = life with { Parties = [.. parties.Select(p => p with { Admitted = false })] };
        Assert.Empty(PoliticalBallots.Negotiate(barred, chamber, ids, 101).Cabinet);
        var deal = PoliticalBallots.Negotiate(life with
        {
            Parties = [.. parties.Select(p => p with { Program = life.Parties[0].Program })]
        }, chamber, ids, 101);
        Assert.Equal(200, deal.Votes);
        Assert.True(deal.Supported(101, c.Institutions.Government.Charter));
        Assert.True(deal.Delay > 1);
    }

    [Fact]
    public void CabinetNegotiationsKeepAbstentionsDistinctFromAnAffirmativeMajority()
    {
        var c = RegimeCountry("DNK");
        var life = c.Politics!;
        var manifesto = life.Parties[0].Program with { Liberties = 85 };
        var parties = life.Parties.Take(3).Select((p, i) => p with
        {
            Admitted = true,
            Program = manifesto with { Liberties = i == 2 ? 0 : 85 }
        }).ToImmutableArray();
        var ids = parties.Select(p => p.Id).ToArray();
        var house = c.Assembly! with
        {
            Seats = new Dictionary<string, int> { [ids[0]] = 84, [ids[1]] = 16, [ids[2]] = 100 },
            Cabinet = null
        };
        var model = life with { Parties = parties, PartiesDetail = null, Trust = 55 };
        Assert.Empty(PoliticalBallots.Negotiate(model, house, ids, 101).Cabinet);
        // Either bloc can govern without 101 votes against it. Ask the
        // smaller party to lead so that it actually needs an abstention.
        var plurality = PoliticalBallots.Negotiate(model, house, ids, 101, InvestitureRule.NoMajorityAgainst);
        Assert.True(plurality.Tolerated);
        Assert.Equal(100, plurality.Votes);
        Assert.Equal(0, plurality.Abstentions);
        var minority = PoliticalBallots.Negotiate(model, house, ids, 101, InvestitureRule.NoMajorityAgainst, requiredLeader: ids[0]);
        Assert.True(minority.Tolerated);
        Assert.Equal(84, minority.Votes);
        Assert.Equal(16, minority.Abstentions);
        Assert.Null(minority.Confidence);
        Assert.True(minority.Supported(101, c.Institutions!.Government!.Charter));
        Assert.False(minority.Supported(101, RegimeCountry("DEU").Institutions!.Government!.Charter));
        var contested = house with
        {
            Seats = new Dictionary<string, int> { [ids[0]] = 84, [ids[1]] = 15, [ids[2]] = 101 }
        };
        Assert.Empty(PoliticalBallots.Negotiate(model, contested, ids, 101, InvestitureRule.NoMajorityAgainst, requiredLeader: ids[0]).Cabinet);
    }

    [Fact]
    public void CabinetNegotiationsSeparateIndividualInvestitureVotesFromCabinetSeats()
    {
        var c = RegimeCountry("NIU");
        var life = c.Politics!;
        var leader = life.Parties.First(p => p.Admitted);
        var seats = c.Assembly! with { Seats = new Dictionary<string, int> { [leader.Id] = 9, ["independent"] = 11 } };
        var independent = PoliticalBallots.IndependentSeats(Scenario.Countries.Single(d => d.Id == c.Id).Assembly, seats);
        var agreement = PoliticalBallots.Negotiate(life, seats, [leader.Id], 11, independents: independent);
        Assert.Equal(11, independent);
        Assert.True(agreement.Supported(11, c.Institutions!.Government!.Charter));
        Assert.Equal(leader.Id, Assert.Single(agreement.Cabinet));
        Assert.InRange(agreement.Votes, 11, 19);
        Assert.Null(agreement.Confidence);
        Assert.Equal(9, seats.Seats[leader.Id]);
    }

    [Fact]
    public void FailedInvestitureLeavesAnInterimCabinetAndANewMandateCanBeSought()
    {
        var c = RegimeCountry("CZE");
        var life = c.Politics!;
        var date = life.AsOf.AddMonths(1);
        var parties = life.Parties.Take(2).Select((p, i) => p with
        {
            Admitted = true,
            Support = 50,
            Official = 50,
            Program = p.Program with { Liberties = i == 0 ? 0 : 100 }
        }).ToImmutableArray();
        var model = life with { Parties = parties, Regions = [.. life.Regions.Select(r => r with { Support = [50d, 50d] })] };
        var g = c.Institutions!.Government! with
        {
            NewConstitution = true,
            Authority = RegimeState.Civil,
            PartyTerms = 1,
            System = RegimeState.Parliamentary,
            Elections = new(4, 5, 2, new("D’Hondt", 200))
        };
        var definition = Scenario.Countries.Single(d => d.Id == c.Id);
        var state = WithOrder(c, g) with { Politics = model, NextElection = date };
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var vote = ElectionCalendar.Advance(state, definition, date, events);
        Assert.Equal(date, vote.Assembly!.ConfidenceLostOn);
        var pending = Assert.IsType<CabinetAppointment>(vote.Assembly.Pending);
        Assert.True(pending.Caretaker);
        Assert.Empty(pending.Parties);
        Assert.Equal(Assert.Single(events).Id, pending.CauseId);
        var appointed = ElectionCalendar.Advance(vote, definition, pending.Date, events);
        Assert.True(appointed.Assembly!.Caretaker);
        Assert.Null(appointed.Institutions!.Government!.GoverningParty);
        Assert.True(LegislativeConsent.MayDissolve(appointed, pending.Date, true));
    }

    [Fact]
    public void RepeatedDissolutionAndEmergencyDissolutionCannotOverrideElectionSafeguards()
    {
        var c = RegimeCountry("FRA");
        var g = c.Institutions!.Government!;
        var on = g.Reviewed;
        var urgent = WithOrder(c, g with { Emergency = new(EmergencyCause.Invasion, on, on.AddMonths(3)) });
        Assert.False(LegislativeConsent.MayDissolve(urgent, on, true));
        Assert.True(LegislativeConsent.MayDissolve(urgent, on.AddMonths(3), true));
        Assert.False(LegislativeConsent.MayDissolve(c with
        {
            ElectionCycle = c.ElectionCycle! with { EarlyElectionCalledOn = on.AddDays(-1) }
        }, on, true));
        Assert.False(LegislativeConsent.MayDissolve(c with
        {
            ElectionCycle = c.ElectionCycle! with { ReviewOn = on.AddDays(4) }
        }, on, true));
    }
}
