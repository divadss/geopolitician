using System.Collections.Immutable;
using System.Text.Json;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Theory]
    [InlineData("RUS", 441, 9)]
    [InlineData("UKR", 446, 4)]
    public void SupplementaryPollReturnsOnlyTheVacantSeatsAndPreservesTheGovernment(string code,
        int occupied, int vacancies)
    {
        var before = RegimeCountry(code);
        var definition = Scenario.Countries.Single(d => d.Id == code);
        var chamber = before.Assembly!;
        var poll = Assert.IsType<SupplementaryPoll>(chamber.Supplementary);
        Assert.Equal(occupied, chamber.Occupied());
        Assert.Equal(vacancies, poll.Seats);
        Assert.Equal(0, poll.ListSeats);
        Assert.True(poll.Due > February.Value.Date && poll.Due < before.NextElection);
        Assert.Equal(DayOfWeek.Sunday, poll.Due.DayOfWeek);
        var restored = JsonSerializer.Deserialize<AssemblyState>(JsonSerializer.Serialize(chamber))!;
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var loaded = before with { Assembly = restored };
        Assert.Same(loaded, ByElectionCalendar.Advance(loaded, definition, poll.Due.AddDays(-1), events));
        Assert.True(ElectionCalendar.IsDue(loaded, definition, poll.Due));
        var after = ByElectionCalendar.Advance(loaded, definition, poll.Due, events);
        Assert.Equal(before.NextElection, after.NextElection);
        Assert.Equal(before.ElectionCycle, after.ElectionCycle);
        Assert.Equal(before.GovernmentTerm, after.GovernmentTerm);
        var returned = after.Assembly!;
        Assert.Equal(chamber.Election, returned.Election);
        Assert.Equal(chamber.Cabinet, returned.Cabinet);
        Assert.Equal(450, returned.Seats.Values.Sum());
        Assert.Equal(226, returned.Majority());
        Assert.True(returned.Occupied() > occupied);
        foreach (var (id, count) in chamber.Seats)
            if (!AssemblyState.Vacant(id)) Assert.True(returned.Seats[id] >= count);
        Assert.Equal(returned.Occupied() - occupied, returned.LastSupplementary!.Gains.Values.Sum());
        Assert.Equal(450 - returned.Occupied(), returned.LastSupplementary.Unfilled);
        Assert.Same(after, ByElectionCalendar.Advance(after, definition, poll.Due, events));
        Assert.Equal("legislative_by_election", Assert.Single(events).Type);
        Assert.Null(AssemblyCalendar.Restore(after, definition, poll.Due)!.Supplementary);
    }

    [Fact]
    public void SupplementaryPollHonoursQuorumTerritorialControlAndAConcurrentGeneralElection()
    {
        var c = RegimeCountry("RUS");
        var def = Scenario.Countries.Single(d => d.Id == c.Id);
        var life = c.Politics!;
        var chamber = c.Assembly!;
        var poll = chamber.Supplementary!;
        var day = poll.Due;
        var absent = life with { Regions = [.. life.Regions.Select(r => r with { Turnout = 24 })] };
        var first = ByElectionCalendar.Advance(c with { Politics = absent }, def, day, null);
        Assert.Equal(441, first.Assembly!.Occupied());
        var repeat = first.Assembly.Supplementary!;
        Assert.Equal(9, repeat.Seats);
        Assert.True(repeat.Due > day);
        var resumed = ElectionCalendar.Resume(first, repeat.Due.AddDays(1));
        Assert.True(resumed.Assembly!.Supplementary!.Due > repeat.Due);
        var active = c.Institutions!.Government!;
        var disputed = WithOrder(c, active with
        {
            Districts = [new("RU-MOW", LocalRule.Rival, "Opposition", day, .9, .8, 0)]
        });
        var partial = ByElectionCalendar.Advance(disputed, def, day, null).Assembly!;
        Assert.Equal(448, partial.Occupied());
        Assert.Equal(2, partial.Supplementary!.Seats);
        Assert.Equal(2, partial.Supplementary.Districts["RU-MOW"]);
        var cancelled = ByElectionCalendar.Advance(c with { NextElection = day }, def, day, null);
        Assert.Null(cancelled.Assembly!.Supplementary);
        Assert.Equal(chamber.Seats, cancelled.Assembly.Seats);
        Assert.Null(cancelled.Assembly.LastSupplementary);
        Assert.Null(AssemblyCalendar.Restore(cancelled, def, day)!.Supplementary);
        var legacy = c with { Assembly = chamber with { Supplementary = null } };
        Assert.Equal(day, AssemblyCalendar.Restore(legacy, def, day.AddDays(-1))!.Supplementary!.Due);
        Assert.Null(AssemblyCalendar.Restore(legacy, def, day.AddMonths(1))!.Supplementary);
        Assert.Null(AssemblyCalendar.Restore(legacy with { NextElection = day.AddDays(1) }, def, day.AddDays(-3))!.Supplementary);
        var newLaw = life with { System = life.System with { Method = "D’Hondt" } };
        Assert.Null(ByElectionCalendar.Advance(c with { Politics = newLaw }, def, day, null).Assembly!.Supplementary);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void SupplementaryPollUpdatesOnlyFuturePledgesAndCanTipTheConfidenceVote(bool statutory)
    {
        var c = RegimeCountry("CZE");
        var def = Scenario.Countries.Single(d => d.Id == c.Id);
        var day = c.Politics!.AsOf.AddDays(2);
        var admitted = c.Politics.Parties.Where(p => p.Admitted).Take(3).ToArray();
        var a = admitted[0];
        var b = admitted[1];
        var x = admitted[2];
        var history = new InvestitureResult(day.AddDays(-12), InvestitureRule.Present, new(200, 104), false);
        var old = c.Assembly! with
        {
            Seats = new Dictionary<string, int> { [a.Id] = 99, [b.Id] = 1, [x.Id] = 97, ["vacant"] = 3 },
            StatutoryMajority = statutory,
            Investiture = history
        };
        var proposed = new CabinetAppointment(day, [a.Id], new(null, a.Id, a.Name),
            new([b.Id], "Tolerance") { AbstainOnly = true })
        {
            Negotiated = true,
            Division = new(day, InvestitureRule.Present, old.Division(99, 1), false)
        };
        old = old with { Pending = proposed };
        Assert.True(CabinetSurvival.CanAppoint(c, def, old, proposed));
        var filled = old with { Seats = new Dictionary<string, int> { [a.Id] = 101, [b.Id] = 2, [x.Id] = 97 } };
        var support = ByElectionCalendar.Pledges(old, filled, new Dictionary<string, int> { [a.Id] = 2, [b.Id] = 1 }, day)!;
        Assert.Equal(new ConfidenceDivision(200, 101, 2), support.Division!.Votes);
        Assert.True(CabinetSurvival.CanAppoint(c, def, filled, support));
        Assert.Same(history, filled.Investiture);
        var lost = filled with { Seats = new Dictionary<string, int> { [a.Id] = 99, [b.Id] = 1, [x.Id] = 100 } };
        var opposition = ByElectionCalendar.Pledges(old, lost, new Dictionary<string, int> { [x.Id] = 3 }, day)!;
        Assert.Equal(100, opposition.Division!.Votes.No);
        Assert.False(CabinetSurvival.CanAppoint(c, def, lost, opposition));
        Assert.Same(proposed, ByElectionCalendar.Pledges(old, lost, new Dictionary<string, int> { [x.Id] = 3 }, day.AddDays(1)));
    }

    [Fact]
    public void SupplementaryPollIsOnTheSameAgendaAsOtherElections()
    {
        var world = February.Value;
        var before = RegimeCountry("RUS");
        var at = world.Countries.IndexOf(before);
        var day = world.Date.AddDays(2);
        var house = before.Assembly!;
        var order = before with { Assembly = house with { Supplementary = house.Supplementary! with { Due = day } } };
        world = world with { Countries = world.Countries.SetItem(at, order) };
        var engine = new WorldEngine(Scenario);
        world = engine.Advance(world, true);
        Assert.Null(world.Countries[at].Assembly!.LastSupplementary);
        var poll = engine.Advance(world, true);
        Assert.Equal(day, poll.Countries[at].Assembly!.LastSupplementary!.On);
        Assert.Equal(before.NextElection, poll.Countries[at].NextElection);
        Assert.Single(poll.Events, e => e.CountryId == before.Id && e.Type == "legislative_by_election");
        Assert.DoesNotContain(poll.Events, e => e.CountryId == before.Id && e.Type == "general_election");
    }

    [Fact]
    public void SupplementaryPollRepeatsTheFailedTierAndDoesNotConvertVacanciesToAnUnrelatedParty()
    {
        var c = RegimeCountry("LTU");
        var def = Scenario.Countries.Single(d => d.Id == c.Id);
        var life = c.Politics!;
        var plan = def.Assembly!.Map!.National!;
        var rule = plan.Repeat!;
        Assert.False(rule.ValidList(250, 1000));
        Assert.True(rule.ValidList(251, 1000));
        var next = c.NextElection.AddYears(4);
        var silent = life with { Regions = [.. life.Regions.Select(r => r with { Turnout = 20 })] };
        var (seats, ballots) = PoliticalBallots.Count(def, c.Assembly!, silent, c.NextElection, false);
        Assert.Equal(141, seats["vacant"]);
        var house = ByElectionCalendar.AfterPoll(c with { NextElection = next }, def.Assembly,
            new(c.NextElection, seats, Ballots: ballots), ballots, c.NextElection);
        Assert.Equal(141, house.Supplementary!.Seats);
        Assert.Equal(70, house.Supplementary.ListSeats);
        var newPoll = ByElectionCalendar.Advance(c with { Assembly = house, NextElection = next }, def,
            house.Supplementary.Due, null);
        Assert.Equal(141, newPoll.Assembly!.Seats.Values.Sum());
        Assert.True(newPoll.Assembly.Occupied() >= 70);
        Assert.Same(ballots, newPoll.Assembly.Ballots);
        var votes = life with { Regions = [.. life.Regions.Select(r => r with { Turnout = 30 })] };
        var (direct, firstRound) = PoliticalBallots.Count(def, c.Assembly!, votes, c.NextElection, false);
        Assert.Equal(71, direct["vacant"]);
        Assert.Null(ByElectionCalendar.Schedule(c.NextElection, next.AddYears(-3), rule));
        Assert.Null(ByElectionCalendar.Schedule(DateOnly.MaxValue.AddDays(-2), DateOnly.MaxValue, rule));
        var protectedYear = new RepeatBallotLaw(4, ClosedThrough: 8);
        Assert.Equal(new DateOnly(2000, 12, 31), ByElectionCalendar.Schedule(new(2000, 10, 4), new(2001, 5, 1), protectedYear));
        Assert.Null(ByElectionCalendar.Schedule(new(2000, 12, 10), new(2001, 5, 1), protectedYear));
        var lastDay = new DateOnly(2001, 7, 1);
        var ends = lastDay.AddYears(1);
        Assert.Equal(lastDay, ByElectionCalendar.Schedule(new(2001, 1, 1), ends, rule));
        Assert.Equal(lastDay.AddDays(-7), ByElectionCalendar.Schedule(new(2001, 1, 1), ends, rule with { AllowAtBoundary = false }));
        Assert.Null(ByElectionCalendar.Schedule(new(2001, 5, 1), ends, rule with { NoticeMonths = 3 }));
        Assert.Equal(new DateOnly(2002, 1, 6), ByElectionCalendar.Schedule(new(2001, 1, 6), new(2005, 12, 1), rule, true));
        var shortTerm = ByElectionCalendar.AfterPoll(c with { NextElection = c.NextElection.AddMonths(11) },
            def.Assembly, new(c.NextElection, direct, Ballots: firstRound), firstRound, c.NextElection);
        Assert.Null(shortTerm.Supplementary);
    }

    [Fact]
    public void SupplementaryPollDoesNotWaiveTheCoverageRequirementForAnUnrepresentedMinority()
    {
        var plan = Scenario.Countries.Single(d => d.Id == "RUS").Assembly!.Map!.National!;
        var districts = new Dictionary<string, int>();
        var failed = NationalTickets.Allocate(new() { ["first"] = 480, ["next"] = 30 }, 1000, districts, plan, 5);
        Assert.Equal(225, failed["vacant"]);
        var runnerUp = NationalTickets.Allocate(new() { ["first"] = 510, ["next"] = 20 }, 1000, districts, plan, 5);
        Assert.True(runnerUp["next"] > 0);
        var floor = NationalTickets.Allocate(new() { ["a"] = 250, ["b"] = 250, ["c"] = 34, ["d"] = 33 },
            1000, districts, plan, 5);
        Assert.True(floor["c"] > 0);
        Assert.DoesNotContain("d", floor.Keys);
        Assert.Equal(225, floor.Values.Sum());
    }
}
