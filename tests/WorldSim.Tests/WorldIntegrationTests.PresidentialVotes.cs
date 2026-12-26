using System.Collections.Immutable;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Theory]
    [InlineData("KEN", 8, 5)]
    [InlineData("NGA", 37, 25)]
    public void PresidentialVotesNeedRegionalBreadthAsWellAsAPopularLead(string id, int total, int required)
    {
        var def = Scenario.Countries.Single(d => d.Id == id);
        var law = def.ExecutiveElectionLaw!;
        var ballot = law.Voting!;
        var state = RegimeCountry(id);
        var politics = state.Politics!;
        var eligible = politics.Parties.Where(x => x.Admitted).Take(2).ToImmutableArray();
        Assert.Equal(2, eligible.Length);
        Assert.Equal(total, politics.Regions.Length);
        PoliticalLife Support(int qualified, bool abstain = false) => politics with
        {
            Parties = eligible,
            Regions = [.. politics.Regions.Select((district, index) => district with
            {
                Eligible = 1000,
                Turnout = abstain && index >= qualified - 1 ? 0 : 80,
                Support = index < qualified ? [25, 75] : [24.99, 75.01]
            })]
        };
        var first = eligible[0].Id;
        Assert.False(PresidentialBallots.HasSpread(ballot, Support(required - 1), first));
        Assert.False(PresidentialBallots.HasSpread(ballot, Support(required, true), first));
        Assert.True(PresidentialBallots.HasSpread(ballot, Support(required), first));
        Assert.False(PresidentialBallots.HasSpread(ballot, Support(required), "unknown"));
        Assert.False(PresidentialBallots.HasSpread(ballot, null, first));
        Assert.True(PresidentialBallots.HasSpread(ballot, Support(required), first, eligible[1].Id));
    }

    [Fact]
    public void PresidentialVotesCanQualifyAChallengerByTheNumberOfStatesWon()
    {
        var rule = Scenario.Countries.Single(d => d.Id == "NGA").ExecutiveElectionLaw!.Voting!;
        var life = RegimeCountry("NGA").Politics!;
        var party = life.Parties[0] with { Admitted = true };
        var first = party with { Id = "A" };
        var second = party with { Id = "B" };
        var third = party with { Id = "C" };
        var state = life.Regions[0] with { Eligible = 100, Turnout = 100 };
        var big = state with { Eligible = 1000, Support = [55, 42, 3] };
        var narrow = state with { Support = [10, 15, 75] };
        var tie = state with { Support = [0, 50, 50] };
        life = life with { Parties = [first, second, third], Regions = [big, narrow, tie] };
        PresidentialScore[] ranked =
        [
            new(new("one", "A", "A"), 560),
            new(new("two", "B", "B"), 485),
            new(new("three", "C", "C"), 155)
        ];
        Assert.Equal("C", PresidentialBallots.RunnerUp(rule, life, ranked).Candidate.PartyId);
        Assert.Equal("B", PresidentialBallots.RunnerUp(rule with { RegionalFinalist = false }, life, ranked).Candidate.PartyId);
        Assert.Equal("B", PresidentialBallots.RunnerUp(rule, life with { Regions = [big, tie] }, ranked).Candidate.PartyId);
        Assert.Equal("B", PresidentialBallots.RunnerUp(rule, life with { Regions = [big, narrow with { Turnout = 0 }] },
            ranked).Candidate.PartyId);
    }

    [Fact]
    public void PresidentialVotesTransferPreferencesWithoutInventingASecondDate()
    {
        var state = RegimeCountry("LKA");
        var life = state.Politics!;
        var first = life.Parties[0] with { Id = "first", Admitted = true };
        var second = first with { Id = "second", Credibility = 100, Leader = first.Leader with { Appeal = 100 } };
        first = first with { Credibility = 0, Leader = first.Leader with { Appeal = 0 } };
        var third = first with { Id = "third" };
        life = life with { Parties = [first, second, third], PartiesDetail = null };
        PresidentialScore[] votes =
        [
            new(new("A", first.Id, first.Name), 42),
            new(new("B", second.Id, second.Name), 40),
            new(new("C", third.Id, third.Name), 18)
        ];
        Assert.Equal(second.Id, PresidentialBallots.Preferences(life, votes, 3)!.PartyId);
        Assert.Equal(second.Id, PresidentialBallots.Preferences(life, votes, 0)!.PartyId);
        Assert.Equal(first.Id, PresidentialBallots.Preferences(life, votes, 1)!.PartyId);
        votes[0] = votes[0] with { Votes = 75 };
        Assert.Equal(first.Id, PresidentialBallots.Preferences(life, votes, 3)!.PartyId);
        var def = Scenario.Countries.Single(d => d.Id == state.Id);
        Assert.Equal(PresidentialVote.Preference, def.ExecutiveElectionLaw!.Voting!.Method);
        var polled = ExecutiveCalendar.Advance(state, def, state.ExecutiveCycle!.NextElection);
        Assert.Null(polled.ExecutiveCycle!.Runoff);
        Assert.NotNull(polled.ExecutiveCycle.PendingTransition);
    }

    [Fact]
    public void PresidentialVotesWithNoTurnoutCannotAssignTheMandate()
    {
        var def = Scenario.Countries.Single(d => d.Id == "ARG");
        var state = RegimeCountry(def.Id);
        var life = state.Politics!;
        var poll = state.ExecutiveCycle!.NextElection;
        var empty = life with { Regions = [.. life.Regions.Select(r => r with { Turnout = 0 })] };
        var vote = ExecutiveCalendar.Advance(state with { Politics = empty }, def, poll);
        var cycle = Assert.IsType<ExecutiveCycle>(vote.ExecutiveCycle);
        Assert.True(cycle.NextElection > poll);
        Assert.Equal(state.ExecutiveCycle.Officeholder, cycle.Officeholder);
        Assert.Equal(state.ExecutiveCycle.LastElection, cycle.LastElection);
        Assert.Null(cycle.Runoff);
        Assert.Null(cycle.PendingTransition);
    }

    [Fact]
    public void AFinalistAppointedCaretakerStillHasToWinAFirstTerm()
    {
        var def = Scenario.Countries.Single(d => d.Id == "CHL");
        var opening = ExecutiveCalendar.Initialize(def)!;
        var ballot = opening.Runoff! with { FirstShare = 70, SecondShare = 30 };
        var finalist = ballot.First;
        Assert.NotNull(finalist.Name);
        var cycle = opening with
        {
            Officeholder = new(finalist.Name, Scenario.Start, 0, finalist.PartyId, finalist.Party, Acting: true),
            Runoff = ballot
        };
        var state = RegimeCountry(def.Id) with { ExecutiveCycle = cycle };
        var poll = ExecutiveCalendar.Advance(state, def, ballot.Poll);
        var transition = Assert.IsType<ExecutiveTransition>(poll.ExecutiveCycle!.PendingTransition);
        Assert.Equal(finalist.Name, transition.Winner!.Name);
        Assert.False(transition.IncumbentReelected);
        var elected = ExecutiveCalendar.Advance(poll, def, transition.Inauguration).ExecutiveCycle!.Officeholder;
        Assert.Equal(finalist.Name, elected.Name);
        Assert.False(elected.Acting);
        Assert.Equal(1, elected.ConsecutiveTerms);

        var barred = state with { ExecutiveCycle = cycle with { RejectedNominee = finalist.Name } };
        var repeated = ExecutiveCalendar.Advance(barred, def, ballot.Poll).ExecutiveCycle!;
        Assert.Null(repeated.PendingTransition);
        Assert.True(repeated.NextElection > ballot.Poll);
    }

    [Fact]
    public void PresidentialVotesReopenNominationsAfterTiesAndRespondToFreshSupport()
    {
        var def = Scenario.Countries.Single(d => d.Id == "CHL");
        var state = RegimeCountry(def.Id) with { GovernmentSupport = 50 };
        var cycle = ExecutiveCalendar.Initialize(def)!;
        var ballot = cycle.Runoff! with { FirstShare = 50, SecondShare = 50 };
        var first = state.Politics!.Parties[0] with { Id = ballot.First.PartyId, Official = 50 };
        var second = first with { Id = ballot.Second.PartyId };
        state = state with
        {
            ExecutiveCycle = cycle with { Runoff = ballot },
            Politics = state.Politics with { Parties = [first, second] }
        };
        var deadlock = ExecutiveCalendar.Advance(state, def, ballot.Poll);
        var again = deadlock.ExecutiveCycle!.NextElection;
        var shifted = deadlock with
        {
            Politics = deadlock.Politics! with { Parties = [first with { Official = 47 }, second with { Official = 53 }] }
        };
        Assert.Equal(ballot.Second, ExecutiveCalendar.Advance(shifted, def, again).ExecutiveCycle!.PendingTransition!.Winner);
        deadlock = ExecutiveCalendar.Advance(deadlock, def, again);
        var lastRunoff = deadlock.ExecutiveCycle!.NextElection;
        var fresh = ExecutiveCalendar.Advance(deadlock, def, lastRunoff).ExecutiveCycle!;
        Assert.Null(fresh.Runoff);
        Assert.Null(fresh.PendingTransition);
        Assert.Equal(cycle.Officeholder, fresh.Officeholder);
        Assert.True(fresh.NextElection > lastRunoff);
    }

    [Fact]
    public void PresidentialVotesAllowTheNewChamberToChooseEitherFinalist()
    {
        var def = Scenario.Countries.Single(d => d.Id == "BOL");
        var state = RegimeCountry(def.Id);
        var poll = def.ExecutiveElectionLaw!.FirstElection;
        var a = new ElectionCandidate("first", "A", "A");
        var b = new ElectionCandidate("second", "B", "B");
        var runoff = new ExecutiveRunoff(poll.AddDays(34), poll, a, b, 41, 38);
        CountryState Chamber(int left, int right) => state with
        {
            ExecutiveCycle = state.ExecutiveCycle! with { Runoff = runoff, NextElection = runoff.Poll },
            Assembly = new(poll, new Dictionary<string, int> { ["A"] = left, ["B"] = right }, null)
        };
        var minority = Chamber(43, 57);
        var outcome = ExecutiveCalendar.Advance(minority, def, runoff.Poll).ExecutiveCycle!;
        Assert.Equal(b, outcome.PendingTransition!.Winner);
        Assert.Equal(a, PresidentialBallots.Congress(Chamber(52, 48), runoff, 1));
        Assert.Null(PresidentialBallots.Congress(Chamber(0, 0), runoff, 3));
        var tied = Chamber(50, 50);
        for (var round = 1; round <= 2; round++)
        {
            tied = ExecutiveCalendar.Advance(tied, def, tied.ExecutiveCycle!.NextElection);
            Assert.Null(tied.ExecutiveCycle!.PendingTransition);
            Assert.Equal(round, tied.ExecutiveCycle.Runoff!.Repetitions);
        }
        var final = ExecutiveCalendar.Advance(tied, def, tied.ExecutiveCycle!.NextElection);
        Assert.Equal(a, final.ExecutiveCycle!.PendingTransition!.Winner);
    }

    [Theory]
    [InlineData("EGY")]
    [InlineData("SYR")]
    [InlineData("MDV")]
    public void PresidentialVotesRequireNominationAndPublicConfirmation(string id)
    {
        var def = Scenario.Countries.Single(d => d.Id == id);
        var state = RegimeCountry(id);
        var cycle = state.ExecutiveCycle!;
        var life = state.Politics!;
        var law = def.ExecutiveElectionLaw!;
        Assert.Equal(HeadSelection.Plebiscite, def.Charter!.Head);
        Assert.Equal(PresidentialVote.Confirmation, law.Voting!.Method);
        var election = state with
        {
            Politics = life with { Power = life.Power with { Loyalty = 95, Legitimacy = 82, MediaControl = 0 } },
            GovernmentSupport = 18
        };
        var noNomination = ExecutiveCalendar.Advance(election with { Assembly = null }, def, cycle.NextElection);
        Assert.Null(noNomination.ExecutiveCycle!.PendingTransition);
        Assert.Null(noNomination.ExecutiveCycle.RejectedNominee);
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var lost = ExecutiveCalendar.Advance(election, def, cycle.NextElection, events);
        Assert.Equal("executive_repeat", Assert.Single(events).Type);
        Assert.Null(lost.ExecutiveCycle!.PendingTransition);
        Assert.Equal(cycle.Officeholder.Name, lost.ExecutiveCycle.RejectedNominee);
        Assert.Equal(cycle.NextElection.AddDays(law.Voting.RenewalDays), lost.ExecutiveCycle.NextElection);
        var won = ExecutiveCalendar.Advance(lost with
        {
            GovernmentSupport = 92,
            Politics = election.Politics with { Trust = 90 }
        }, def, lost.ExecutiveCycle.NextElection);
        Assert.NotNull(won.ExecutiveCycle!.PendingTransition);
        Assert.NotEqual(cycle.Officeholder.Name, won.ExecutiveCycle.PendingTransition.Winner!.Name);
        Assert.False(won.ExecutiveCycle.PendingTransition.IncumbentReelected);
    }

    [Theory]
    [InlineData("CIV", RegimeState.Junta)]
    [InlineData("COG", RegimeState.Interim)]
    public void PresidentialVotesDoNotInventAnOrdinaryMandateAfterAConstitutionWasSuspended(string id, string authority)
    {
        var state = RegimeCountry(id);
        var def = Scenario.Countries.Single(d => d.Id == id);
        Assert.Null(def.ExecutiveElectionLaw);
        Assert.Null(state.ExecutiveCycle);
        Assert.Equal(DateOnly.MaxValue, state.NextElection);
        Assert.Equal(authority, state.Institutions!.Government!.Authority);
        if (authority == RegimeState.Junta) Assert.Null(state.Assembly);
        Assert.Same(state, ElectionCalendar.Restore(state, def, February.Value.Date, null));
    }
}
