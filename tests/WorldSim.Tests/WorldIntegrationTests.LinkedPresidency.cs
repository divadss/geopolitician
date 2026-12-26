using System.Collections.Immutable;
using System.Text.Json;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Theory]
    [InlineData("GUY", LinkedSelection.PresidentialList, 1)]
    [InlineData("KIR", LinkedSelection.HouseNomination, 2)]
    public void LinkedPresidencyFollowsTheConfirmedParliamentaryVoteOnly(string id, LinkedSelection selection, int terms)
    {
        var def = Scenario.Countries.Single(d => d.Id == id);
        var c = RegimeCountry(id);
        var g = c.Institutions!.Government!;
        var law = g.Charter!.Representation!.Presidency!;
        Assert.Equal(selection, law.Mode);
        Assert.NotNull(c.NationalOffice);
        Assert.Null(c.NationalOffice.Name);
        Assert.Null(def.ExecutiveElectionLaw);
        Assert.Null(c.ExecutiveCycle);
        Assert.False(def.ElectionLaw!.FormsGovernment);
        Assert.Equal(law.OpeningParty, g.Indirect!.Party);
        Assert.Equal(terms, g.Indirect.Terms);
        var poll = c.NextElection;
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var after = ElectionCalendar.Advance(c, def, poll, events, seed: Scenario.EventSeed);
        Assert.Null(after.Assembly!.Pending);
        Assert.Equal(poll, after.Assembly.Election);
        Assert.Single(events, e => e.Type == "general_election");
        if (selection == LinkedSelection.HouseNomination)
        {
            Assert.Equal(c.GovernmentTerm, after.GovernmentTerm);
            Assert.Equal(c.NationalOffice, after.NationalOffice);
            var ballot = Assert.IsType<NominationBallot>(after.Assembly.Nomination);
            Assert.InRange(ballot.Candidates.Length, law.Minimum, law.Maximum);
            Assert.Equal(ballot.Candidates.Length, ballot.Candidates.Distinct().Count());
            Assert.DoesNotContain(ballot.Candidates, n => n.Party == "ex-officio-and-appointed-members");
            var saved = JsonSerializer.Deserialize<NominationBallot>(JsonSerializer.Serialize(ballot))!;
            Assert.Equal(ballot.Candidates.ToArray(), saved.Candidates.ToArray());
            Assert.Equal(poll.AddDays(law.DelayDays), saved.Due);
            Assert.True(ElectionCalendar.IsDue(after, def, saved.Due));
            Assert.DoesNotContain(events, e => e.Type == "executive_election");
            var engine = new WorldEngine(Scenario);
            var snapshot = February.Value;
            var atPoll = snapshot with
            {
                Date = saved.Due.AddDays(-1),
                Countries = snapshot.Countries.Replace(c, after)
            };
            var settled = engine.Advance(atPoll, true);
            after = settled.Countries.Single(a => a.Id == id);
            Assert.Single(settled.Events, e => e.CountryId == id && e.Type == "executive_election");
            poll = saved.Due;
        }
        else Assert.Single(events, e => e.Type == "executive_election");
        Assert.Equal(c.GovernmentTerm + 1, after.GovernmentTerm);
        Assert.Null(after.Assembly!.Nomination);
        Assert.Null(after.Assembly.Pending);
        Assert.Null(after.NationalOffice!.Name);
        var result = Assert.IsType<LinkedResult>(after.Assembly.PresidentialResult);
        Assert.Equal(poll, result.Date);
        Assert.InRange(result.Votes, 1, result.Total);
        Assert.Equal(poll, after.Institutions!.Government!.Indirect!.LastPoll);
        Assert.Equal(after.Institutions.Government.Indirect.Party, PoliticalMonth.IncumbentId(after));
        var again = ElectionCalendar.Advance(after, def, poll, events, seed: Scenario.EventSeed);
        Assert.Equal(after.GovernmentTerm, again.GovernmentTerm);
        Assert.Equal(after.NationalOffice, again.NationalOffice);
    }

    [Theory]
    [InlineData("GUY")]
    [InlineData("KIR")]
    public void LinkedPresidencyRepairsOlderCabinetRulesOnceWithoutReplacingACharter(string id)
    {
        var c = RegimeCountry(id);
        var def = Scenario.Countries.Single(d => d.Id == id);
        var now = c.Institutions!.Government!;
        var old = now.Charter! with { Representation = null, Head = HeadSelection.Electors, HeadPower = 61 };
        var legacy = c with
        {
            Institutions = c.Institutions with { Government = now with { Charter = old, Indirect = null } },
            NationalOffice = null
        };
        var repaired = ElectionCalendar.Restore(legacy, def, now.Reviewed, null);
        var rules = repaired.Institutions!.Government!.Charter!;
        Assert.Equal(61, rules.HeadPower);
        Assert.Equal(now.Charter.Head, rules.Head);
        Assert.Equal(now.Charter.Representation!.Presidency, rules.Representation!.Presidency);
        Assert.Equal(now.Indirect, repaired.Institutions.Government.Indirect);
        Assert.Equal(c.NationalOffice, repaired.NationalOffice);
        Assert.Same(repaired, ElectionCalendar.Restore(repaired, def, now.Reviewed, null));
        var reformed = legacy with
        {
            Institutions = legacy.Institutions with { Government = legacy.Institutions.Government! with { NewConstitution = true } }
        };
        Assert.Same(reformed, ElectionCalendar.Restore(reformed, def, now.Reviewed, null));
    }

    [Fact]
    public void LinkedPresidencyUsesOneFourPlaceRankingPerMember()
    {
        var votes = new int[6];
        Span<int> shortlist = stackalloc int[4];
        LinkedElectionCalendar.Rank([12, 4, 7, 11, 5, 0], shortlist, votes);
        Assert.Equal([4, 0, 2, 3, 1, 0], votes);
        LinkedElectionCalendar.Rank([0, 10, 3, 5, 7, 14], shortlist, votes);
        Assert.Equal([4, 3, 2, 4, 3, 4], votes);
        Assert.Equal(20, votes.Sum());
    }

    [Fact]
    public void LinkedPresidencyCountsListVotesEvenWhenSomeoneElseWonMoreSeats()
    {
        var c = RegimeCountry("GUY");
        var def = Scenario.Countries.Single(d => d.Id == c.Id);
        var holder = c.Institutions!.Government!.Indirect!.Party!;
        var challenger = c.Politics!.Parties.First(p => p.Admitted && p.Id != holder).Id;
        var date = c.NextElection;
        var ballots = new RegionalBallot[]
        {
            new("one", 200, 125, new Dictionary<string, long> { [holder] = 106, [challenger] = 19 })
            {
                ListVotes = new Dictionary<string, long> { [holder] = 45, [challenger] = 80 }
            },
            new("two", 100, 80, new Dictionary<string, long> { [holder] = 45, [challenger] = 35 })
        };
        var house = new AssemblyState(date, new Dictionary<string, int> { [holder] = 34, [challenger] = 31 }, Ballots: ballots);
        var count = c with { Assembly = house, NextElection = date.AddYears(5) };
        var provisional = count with { Assembly = house with { Provisional = true } };
        Assert.Same(provisional, LinkedElectionCalendar.Advance(c, provisional, def, date, 1, null));
        var confirmed = LinkedElectionCalendar.Advance(provisional, count, def, date.AddDays(10), 1, null);
        Assert.Equal(challenger, confirmed.Institutions!.Government!.Indirect!.Party);
        Assert.Equal(115, confirmed.Assembly!.PresidentialResult!.Votes);
        Assert.Equal(205, confirmed.Assembly.PresidentialResult.Total);
        Assert.Equal(challenger, Assert.Single(confirmed.Assembly.Cabinet!));
        var cancelled = count with { ElectionCycle = count.ElectionCycle! with { RerunOrderedOn = date } };
        Assert.Same(cancelled, LinkedElectionCalendar.Advance(c, cancelled, def, date, 1, null));
    }

    [Fact]
    public void LinkedPresidencyLimitsTheHolderButNotAnEntirePartyAndExcludesAppointees()
    {
        var c = RegimeCountry("KIR");
        var def = Scenario.Countries.Single(d => d.Id == c.Id);
        var g = c.Institutions!.Government!;
        var law = g.Charter!.Representation!.Presidency!;
        var id = g.Indirect!.Party!;
        var date = c.NextElection;
        var seats = new Dictionary<string, int> { [id] = 4, ["ex-officio-and-appointed-members"] = 20, ["vacant"] = 8 };
        var elected = c with { Assembly = new(date, seats), NextElection = date.AddYears(4) };
        var members = LinkedElectionCalendar.Nominate(elected, def, g, law, date, 2000);
        Assert.Equal(4, members.Length);
        Assert.Single(members, m => m.Incumbent);
        Assert.All(members, m => Assert.Equal(id, m.Party));
        var retired = g with { Indirect = g.Indirect with { Terms = law.TermLimit } };
        var renewed = LinkedElectionCalendar.Nominate(elected, def, retired, law, date, 2000);
        Assert.Equal(4, renewed.Length);
        Assert.DoesNotContain(renewed, m => m.Incumbent);
        var few = elected with { Assembly = new(date, new Dictionary<string, int> { [id] = 2, ["vacant"] = 20 }) };
        var delayed = LinkedElectionCalendar.Advance(c, few, def, date, 2000, null);
        Assert.Null(delayed.Assembly!.Nomination);
        Assert.Equal(date, delayed.ElectionCycle!.EarlyElectionCalledOn);
        Assert.Equal(c.NationalOffice, delayed.NationalOffice);
        Assert.Equal(c.GovernmentTerm, delayed.GovernmentTerm);
        var successor = WithOrder(elected, g with { NewConstitution = true });
        Assert.Same(successor, LinkedElectionCalendar.Advance(c, successor, def, date, 2000, null));
    }

    [Fact]
    public void LinkedPresidencyRequiresAnAbsoluteMajorityBeforeDissolution()
    {
        var c = RegimeCountry("KIR");
        var g = c.Institutions!.Government!;
        var date = g.Reviewed.AddMonths(1);
        var id = g.Indirect!.Party!;
        var challenger = c.Politics!.Parties.First(p => p.Id != id && p.Admitted).Id;
        var crisis = c with
        {
            Politics = c.Politics with { Power = c.Politics.Power with { CrisisMonths = 9 }, PresidentialPact = null },
            GovernmentSupport = 3,
            Assembly = new(c.Assembly!.Election, new Dictionary<string, int> { [id] = 8, [challenger] = 32 })
        };
        Assert.True(LinkedElectionCalendar.ConfidenceLost(crisis, g, date, 0));
        Assert.False(LinkedElectionCalendar.ConfidenceLost(crisis with
        {
            Assembly = new(c.Assembly.Election, new Dictionary<string, int> { [id] = 20, [challenger] = 20 })
        }, g, date, 0));
        Assert.False(LinkedElectionCalendar.ConfidenceLost(crisis, g with { Authority = RegimeState.Junta }, date, 0));
        Assert.False(LinkedElectionCalendar.ConfidenceLost(crisis, g with { Charter = RegimeCountry("GUY").Institutions!.Government!.Charter }, date, 0));
    }
}
