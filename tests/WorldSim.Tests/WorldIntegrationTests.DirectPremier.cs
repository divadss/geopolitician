using System.Collections.Immutable;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    private static CountryState PremierHouse(int seats, bool vacant = true)
    {
        var c = February.Value.Countries.Single(c => c.Id == "ISR");
        var life = c.Politics!;
        var sponsor = life.Parties.First(p => p.Id == c.Assembly!.Cabinet![0]);
        var opponent = life.Parties.First(p => p.Admitted && !c.Assembly!.Cabinet!.Contains(p.Id));
        var power = life.Power;
        return c with
        {
            Politics = life with
            {
                Parties = [sponsor with { Poll = 50, Support = 50, Credibility = 60, Admitted = true },
                    opponent with { Poll = 50, Support = 50, Credibility = 60, Program = sponsor.Program }],
                Power = power with { Leader = power.Leader with { Health = vacant ? 4 : 90 } }
            },
            Assembly = c.Assembly! with
            {
                Cabinet = [sponsor.Id],
                Seats = new Dictionary<string, int> { [sponsor.Id] = seats, [opponent.Id] = 120 - seats }
            }
        };
    }

    [Fact]
    public void DirectPremierBallotKeepsTheAssemblyAndDoesNotPresetTheWinner()
    {
        var c = PremierHouse(60);
        var definition = Scenario.Countries.Single(d => d.Id == c.Id);
        var when = new DateOnly(2000, 12, 10);
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var called = PremierCalendar.Review(c, definition, when, 1, events);
        var day = called.Assembly!.Premier!.Due;
        Assert.Equal(new DateOnly(2001, 2, 6), day);
        Assert.Equal(c.NextElection, called.NextElection);
        Assert.Single(events);
        Assert.True(ElectionCalendar.IsDue(called, definition, day));
        Assert.Same(c, PremierCalendar.Advance(c, definition, day, events));
        Assert.Same(called, PremierCalendar.Advance(called, definition, day.AddDays(-1), events));
        var challenger = ElectionCalendar.Advance(called with { GovernmentSupport = 0 }, definition, day, events);
        var incumbent = ElectionCalendar.Advance(called with { GovernmentSupport = 100 }, definition, day);
        var poll = Assert.Single(events, e => e.Type == "premier_election");
        Assert.Equal(events[0].Id, poll.CauseId);
        Assert.Equal(c.Assembly!.Seats, challenger.Assembly!.Seats);
        Assert.Equal(c.NextElection, challenger.NextElection);
        Assert.Equal(c.NationalOffice, challenger.NationalOffice);
        Assert.Equal(c.GovernmentTerm, challenger.GovernmentTerm);
        Assert.Equal(c.Assembly.Cabinet![0], incumbent.Assembly!.Pending!.Nominee.PartyId);
        Assert.NotEqual(incumbent.Assembly.Pending.Nominee.PartyId, challenger.Assembly.Pending!.Nominee.PartyId);
        Assert.Equal(poll.ElectionWinner!.PartyId, challenger.Assembly.Pending.Nominee.PartyId);
        var confirmed = ElectionCalendar.Advance(challenger, definition, challenger.Assembly.Pending.Date, events);
        Assert.Equal(challenger.GovernmentTerm + 1, confirmed.GovernmentTerm);
        Assert.Equal(poll.ElectionWinner.PartyId, confirmed.Assembly!.Cabinet![0]);
        Assert.Equal(poll.Id, events.Single(e => e.Type == "cabinet_formed").CauseId);
    }

    [Fact]
    public void DirectPremierLawFollowsTheCharterAndCombinesAnImminentAssemblyElection()
    {
        var c = PremierHouse(58) with { Id = "TMP" };
        var definition = Scenario.Countries.Single(d => d.Id == "ISR") with { Id = c.Id };
        var date = new DateOnly(2102, 4, 22);
        var scheduled = c with { NextElection = date.AddMonths(11) };
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var combined = PremierCalendar.Review(scheduled, definition, date, 1, events);
        Assert.Equal("early_election_called", Assert.Single(events).Type);
        Assert.Equal(date, combined.ElectionCycle!.EarlyElectionCalledOn);
        Assert.Equal(combined.NextElection, combined.Assembly!.Premier!.Due);
        Assert.Equal(DayOfWeek.Tuesday, combined.NextElection.DayOfWeek);
        Assert.InRange(combined.NextElection.DayNumber - date.DayNumber, 53, 59);
        var g = c.Institutions!.Government!;
        var old = g.Charter!;
        var changed = WithOrder(scheduled, g with { Charter = old with { Representation = new() } });
        Assert.Same(changed, PremierCalendar.Review(changed, definition, date, 0, events));
        Assert.Null(PremierCalendar.Law(changed, definition));
        Assert.Null(PremierCalendar.Law(WithOrder(c, g with { Authority = RegimeState.Junta }), definition));
        var active = PremierHouse(62, false) with { GovernmentSupport = 80 };
        Assert.Same(active, PremierCalendar.Review(active, definition, new(2000, 12, 10), 0, events));
    }

    [Fact]
    public void DirectPremierRunoffWaitsForAnotherPollAndAFailedMandateDoesNotTakeOffice()
    {
        var c = PremierHouse(90, false);
        var definition = Scenario.Countries.Single(d => d.Id == c.Id);
        var date = new DateOnly(2000, 10, 4);
        var house = PremierCalendar.Concurrent(c, c.Assembly!, date, "general_election");
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var life = c.Politics!;
        var third = life.Parties[1] with { Id = "alternative" };
        var first = PremierCalendar.Advance(c with
        {
            GovernmentSupport = 50,
            Politics = life with { Parties = life.Parties.Add(third) },
            Assembly = house with
            {
                Seats = new Dictionary<string, int> { [life.Parties[0].Id] = 50, [life.Parties[1].Id] = 40, [third.Id] = 30 }
            }
        }, definition, date, events);
        Assert.Equal("premier_runoff", Assert.Single(events).Type);
        var runoff = first.Assembly!.Premier!;
        Assert.Equal(PremierStage.Runoff, runoff.Stage);
        Assert.InRange(runoff.Due.DayNumber - date.DayNumber, 15, 21);
        Assert.Equal(DayOfWeek.Tuesday, runoff.Due.DayOfWeek);
        PremierCalendar.Advance(first, definition, runoff.Due, events);
        Assert.Contains(events, e => e.Type == "premier_election" &&
            (e.ElectionWinner!.PartyId == runoff.First || e.ElectionWinner.PartyId == runoff.Second));

        var defeated = PremierCalendar.Advance(c with { Assembly = house, GovernmentSupport = 0 }, definition, date, null);
        Assert.Null(defeated.Assembly!.Pending);
        var deadline = defeated.Assembly.Premier!;
        Assert.Equal(PremierStage.Formation, deadline.Stage);
        Assert.Equal(date.AddDays(45), deadline.Due);
        var rerun = PremierCalendar.Advance(defeated, definition, deadline.Due, events);
        Assert.Equal(PremierStage.Poll, rerun.Assembly!.Premier!.Stage);
        Assert.Equal(1, rerun.Assembly.Premier.Failures);
        Assert.Equal(c.GovernmentTerm, rerun.GovernmentTerm);
        Assert.True(rerun.Assembly.Caretaker);
        Assert.Equal(c.NextElection, rerun.NextElection);
    }
}
