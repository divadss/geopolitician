using WorldSim.Core;
using WorldSim.Simulation;
using static WorldSim.Core.RegimeState;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Theory]
    [InlineData("LSO")]
    [InlineData("SLE")]
    [InlineData("CZE")]
    public void ElectoralCompetitionNeedsAConfirmedBallotAndAPathToExecutiveOffice(string id)
    {
        var c = RegimeCountry(id);
        var def = PoliticalOpening.Prepare(Scenario.Countries.Single(d => d.Id == id), Scenario.Start);
        var g = c.Institutions!.Government! with
        {
            Level = Closed,
            Since = Scenario.Start,
            Candidate = null,
            CandidateMonths = 0,
            Offset = -100
        };
        var vote = ElectionCalendar.Advance(c, def, c.NextElection, seed: Scenario.EventSeed);
        if (vote.ExecutiveCycle?.Runoff is { } runoff)
            vote = ElectionCalendar.Advance(vote, def, runoff.Poll, seed: Scenario.EventSeed);
        var on = vote.Assembly!.Election.AddMonths(1);
        if (vote.ExecutiveCycle?.PendingTransition is { } transfer)
        {
            vote = ElectionCalendar.Advance(vote, def, transfer.Inauguration, seed: Scenario.EventSeed);
            if (on < transfer.Inauguration) on = transfer.Inauguration;
        }
        Assert.False(RegimeCalendar.ContestedMandate(c, g, on));
        Assert.True(RegimeCalendar.ContestedMandate(vote, g, on));
        Assert.False(RegimeCalendar.ContestedMandate(vote, g with { Authority = Junta }, on));
        Assert.False(RegimeCalendar.ContestedMandate(vote, g with { Since = on }, on));
        Assert.False(RegimeCalendar.ContestedMandate(vote with { ElectionCycle = null }, g, on));
        Assert.False(RegimeCalendar.ContestedMandate(vote with { NextElection = on.AddDays(-1) }, g, on));
        Assert.False(RegimeCalendar.ContestedMandate(vote with { Assembly = vote.Assembly! with { Provisional = true } }, g, on));
        var unelected = g with { Charter = new(ExecutiveModel.Royal, HeadSelection.Hereditary, 82) };
        Assert.False(RegimeCalendar.ContestedMandate(vote, unelected, on));
        var appointed = g with { Charter = new(ExecutiveModel.Presidential, HeadSelection.Appointment, 69) };
        Assert.False(RegimeCalendar.ContestedMandate(vote, appointed, on));
        var axes = c.Institutions.Practice.Axes;
        for (var month = 0; month < 3; month++)
            g = RegimeCalendar.Classify(g, axes, on.AddMonths(month), vote);
        Assert.Equal(Closed, g.Level);
        g = RegimeCalendar.Classify(g, axes, on.AddMonths(3), vote);
        Assert.Equal(Restricted, g.Level);
        for (var month = 4; month < 12; month++)
            g = RegimeCalendar.Classify(g, axes, on.AddMonths(month), vote);
        Assert.Equal(Restricted, g.Level);
    }

    [Theory]
    [InlineData("CZE")]
    [InlineData("LSO")]
    public void ElectoralCompetitionDoesNotAutomaticallyBanOpponentsWhenTheIndexFalls(string id)
    {
        var c = RegimeCountry(id);
        var def = Scenario.Countries.Single(d => d.Id == id);
        var on = February.Value.Date.AddMonths(1);
        var institutions = c.Institutions!;
        var g = institutions.Government! with { Level = Restricted };
        var practice = institutions.Practice;
        var life = c.Politics!;
        var leader = PoliticalMonth.IncumbentId(c)!;
        var rival = life.Parties.First(p => p.Admitted && p.Id != leader && p.Id != "civic-forum").Id;
        var ballot = new RegionalBallot("one", 1120, 1000, new Dictionary<string, long> { [leader] = 900 })
        {
            ListVotes = new Dictionary<string, long> { [rival] = 100 }
        };
        var last = on.AddMonths(-6);
        var chamber = new AssemblyState(last, new Dictionary<string, int> { [leader] = 60 }, [leader], Ballots: [ballot]);
        var state = c with
        {
            Assembly = chamber,
            ElectionCycle = new(last, 4),
            NextElection = last.AddYears(4),
            Institutions = institutions with
            {
                Government = g,
                Practice = practice with { Axes = practice.Axes with { Competition = 12 } }
            },
            Politics = life with { Power = life.Power with { Competition = 12 } }
        };
        var regions = February.Value.Regions.ToDictionary(r => r.Id);
        var electorate = def.Regions.Select(r => (r, regions[r.Id], r.Population)).ToArray();
        bool Allowed(CountryState current) => new PoliticalMonth(def, current, on, 77,
            System.Collections.Immutable.ImmutableArray.CreateBuilder<WorldEvent>()).Close(electorate)
            .Politics!.Parties.Single(p => p.Id == rival).Admitted;
        Assert.True(Allowed(state));
        Assert.False(Allowed(WithOrder(state, g with { SuppressedParty = rival })));
        Assert.False(ElectionField.RetainsRegistration(state, g with { Authority = Junta }, rival, on));
        Assert.False(ElectionField.RetainsRegistration(state with { NextElection = on.AddDays(-1) }, g, rival, on));
        Assert.False(ElectionField.RetainsRegistration(state with { Assembly = chamber with { Provisional = true } }, g, rival, on));
        var noVotes = chamber with { Ballots = [ballot with { ListVotes = null }] };
        Assert.False(ElectionField.RetainsRegistration(state with { Assembly = noVotes }, g, rival, on));
        var law = g.Charter!;
        var barred = g with
        {
            Charter = law with { Articles = new(GuardianReview: true) },
            Vetting = new(on, on.AddMonths(2), [rival])
        };
        Assert.False(ElectionField.RetainsRegistration(state, barred, rival, on));
        Assert.True(ElectionField.RetainsRegistration(state, barred, rival, on.AddMonths(3)));
    }

    [Fact]
    public void ElectoralCompetitionCountsLosingVotesAndChecksSubsequentDisqualifications()
    {
        var c = RegimeCountry("CZE");
        var g = c.Institutions!.Government! with { Level = Restricted, Offset = -100 };
        var on = g.Since.AddYears(2);
        var candidates = c.Politics!.Parties.Where(p => p.Admitted).Take(2).ToArray();
        var leading = candidates[0].Id;
        var runnerUp = candidates[1].Id;
        var votes = new Dictionary<string, long> { [leading] = 900, [runnerUp] = 100 };
        var ballot = new RegionalBallot("one", 1120, 1000, votes, null);
        var assembly = new AssemblyState(on, new Dictionary<string, int> { [leading] = 60 }, [leading], Ballots: [ballot]);
        var contested = c with { Assembly = assembly, ElectionCycle = new(on, 4), NextElection = on.AddYears(4) };
        Assert.True(RegimeCalendar.ContestedMandate(contested, g, on));
        var alliance = new PowerSharingRules(Alliances: [new("same", [leading, runnerUp])]);
        var joint = g with { Charter = g.Charter! with { Sharing = alliance } };
        Assert.False(RegimeCalendar.ContestedMandate(contested, joint, on));
        var reserved = c.Politics.System with { Act = new(ReservedParty: runnerUp, Reserved: 1) };
        var withoutOpponent = contested with { Politics = c.Politics with { System = reserved } };
        Assert.False(RegimeCalendar.ContestedMandate(withoutOpponent, g, on));
        var reviewed = contested with { ElectionCycle = contested.ElectionCycle! with { ReviewOn = on.AddDays(2) } };
        Assert.False(RegimeCalendar.ContestedMandate(reviewed, g, on));
        var suspended = contested with { ElectionCycle = contested.ElectionCycle! with { SuspendedOn = on } };
        Assert.False(RegimeCalendar.ContestedMandate(suspended, g, on));
        var indirect = g with
        {
            Charter = new(ExecutiveModel.Presidential, HeadSelection.Parliament, 60),
            Indirect = new(leading, on, on.AddYears(4), 35, 2)
        };
        Assert.True(RegimeCalendar.ContestedMandate(contested, indirect, on));
        Assert.False(RegimeCalendar.ContestedMandate(contested, indirect with
        {
            Indirect = indirect.Indirect! with { Next = on.AddDays(-1) }
        }, on));
        var banned = g with { SuppressedParty = runnerUp };
        Assert.False(RegimeCalendar.ContestedMandate(contested, banned, on));
        for (var month = 1; month <= 4; month++)
            banned = RegimeCalendar.Classify(banned, c.Institutions.Practice.Axes, on.AddMonths(month), contested);
        Assert.Equal(Closed, banned.Level);
        Assert.False(RegimeCalendar.ContestedMandate(contested, banned with { SuppressedParty = null }, on.AddMonths(6)));
        var empty = ballot with { Votes = new Dictionary<string, long> { [leading] = 1000 } };
        Assert.False(RegimeCalendar.ContestedMandate(contested with { Assembly = assembly with { Ballots = [empty] } }, g, on));
    }
}
