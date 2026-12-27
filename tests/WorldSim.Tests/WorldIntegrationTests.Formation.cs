using System.Collections.Immutable;
using System.Text.Json;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    // Apply each procedure to the same chamber, including after a change of
    // constitution. No country code should affect who can claim a mandate.
    private static CountryState HungChamber(string lawId, DateOnly poll, bool replacement = false)
    {
        var c = RegimeCountry("CZE");
        var rules = Scenario.Countries.Single(d => d.Id == lawId).Charter!;
        var order = c.Institutions!.Government! with
        {
            Charter = rules,
            NewConstitution = replacement,
            Indirect = new(null, poll.AddYears(-1), poll.AddYears(3), 0, 0),
            Legislature = null
        };
        var first = c.Politics!.Parties[0];
        var parties = c.Politics.Parties.Take(3).Select((p, i) => p with
        {
            Admitted = true,
            Program = first.Program with { Liberties = i * 50 },
            Family = first.Family,
            Organization = null
        }).ToImmutableArray();
        var seats = new Dictionary<string, int>
        {
            [parties[0].Id] = 70,
            [parties[1].Id] = 66,
            [parties[2].Id] = 64
        };
        var chamber = new AssemblyState(poll, seats, [parties[0].Id]);
        return WithOrder(c, order) with
        {
            Politics = c.Politics with { AsOf = poll, Parties = parties, PartiesDetail = null, Trust = 35 },
            Assembly = CabinetFormation.Begin(chamber, rules.Procedure.Formation!, poll, "election", true),
            ElectionCycle = new(poll, 4),
            NextElection = poll.AddYears(4)
        };
    }

    private static CountryState NextHearing(CountryState c, ImmutableArray<WorldEvent>.Builder events)
    {
        var definition = Scenario.Countries.Single(d => d.Id == c.Id);
        var due = c.Assembly!.Formation!.Due;
        Assert.True(ElectionCalendar.IsDue(c, definition, due));
        return ElectionCalendar.Advance(c, definition, due, events, seed: 11);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FormationMandateReachesTheFloorInTheDailyWorld(bool replacement)
    {
        var world = February.Value;
        var engine = new WorldEngine(Scenario);
        var original = RegimeCountry("CZE");
        var at = world.Countries.IndexOf(original);
        var country = HungChamber("GRC", world.Date.AddDays(-2), replacement);
        var first = country.Assembly!.Formation!.Due;
        Assert.Equal(world.Date.AddDays(1), first);
        var start = world with { Countries = world.Countries.SetItem(at, country) };
        var hearing = engine.Advance(start, true);
        var next = hearing.Countries[at].Assembly!.Formation!;
        Assert.Equal(1, next.Rejections);
        Assert.Equal(first.AddDays(3), next.Due);
        Assert.Single(hearing.Events, e => e.CountryId == original.Id && e.Type == "cabinet_formation_failed" &&
            e.Date == first);
        // A scheduled appointment can be called off before the debate.
        // Revisiting this date on a different branch must not revive it.
        var cancelled = engine.Advance(world, true);
        Assert.DoesNotContain(cancelled.Events, e => e.CountryId == original.Id && e.Type == "cabinet_formation_failed" &&
            e.Date == first);
        while (hearing.Date < next.Due) hearing = engine.Advance(hearing, true);
        Assert.Equal(2, hearing.Countries[at].Assembly!.Formation!.Rejections);
    }

    [Theory]
    [InlineData("GRC", 3, false)]
    [InlineData("BGR", 7, false)]
    [InlineData("BGR", 7, true)]
    public void FormationRoundRotatesTheMandateBeforeAppointingAnInterimCabinet(string id, int days, bool replacement)
    {
        var on = new DateOnly(2001, 1, 6);
        var c = HungChamber(id, on, replacement);
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var definition = Scenario.Countries.Single(d => d.Id == c.Id);
        var cause = "election";
        var parties = c.Politics!.Parties;
        for (var n = 1; n <= 3; n++)
        {
            Assert.True(c.Assembly!.Caretaker);
            Assert.Null(c.Assembly.Pending);
            var due = on.AddDays(n * days);
            Assert.Equal(due, c.Assembly.Formation!.Due);
            var prior = CabinetFormation.Advance(c, definition, due.AddDays(-1), 11, events);
            Assert.Same(c, prior);
            c = NextHearing(c, events);
            var refusal = Assert.Single(events, e => e.Date == due && e.Type == "cabinet_formation_failed");
            Assert.Equal(cause, refusal.CauseId);
            cause = refusal.Id;
            if (n == 3) break;
            var saved = JsonSerializer.Deserialize<AssemblyState>(JsonSerializer.Serialize(c.Assembly));
            Assert.Equal(n, saved!.Formation!.Rejections);
            Assert.Equal(parties.Take(n).Select(p => p.Id), saved.Formation.Tries);
            Assert.Null(c.ElectionCycle!.EarlyElectionCalledOn);
            c = c with { Assembly = saved };
        }
        var election = Assert.Single(events, e => e.Type == "early_election_called");
        Assert.Equal(cause, election.CauseId);
        Assert.Equal(on.AddDays(3 * days), c.ElectionCycle!.EarlyElectionCalledOn);
        Assert.Null(c.Assembly!.Formation);
        Assert.True(c.Assembly.Pending!.Caretaker);
        var after = ElectionCalendar.Advance(c, definition, c.Assembly.Pending.Date, events);
        Assert.True(after.Assembly!.IndependentCaretaker);
        Assert.Equal(election.Id, Assert.Single(events, e => e.Type == "cabinet_formed").CauseId);
    }

    [Fact]
    public void FormationRoundAcceptsAnotherPartysMajorityWithoutARepeatPoll()
    {
        var on = new DateOnly(2001, 1, 6);
        var c = HungChamber("BGR", on);
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var rejected = NextHearing(c, events);
        var parties = rejected.Politics!.Parties;
        var life = rejected.Politics with
        {
            Parties = parties.SetItem(2, parties[2] with { Program = parties[1].Program })
        };
        var agreed = NextHearing(rejected with { Politics = life }, events);
        var pending = agreed.Assembly!.Pending!;
        Assert.Null(agreed.Assembly.Formation);
        Assert.Equal(parties[1].Id, pending.Nominee.PartyId);
        Assert.Equal(130, pending.Division!.Votes.Yes);
        Assert.Equal(Assert.Single(events).Id, pending.CauseId);
        var definition = Scenario.Countries.Single(d => d.Id == c.Id);
        var appointed = ElectionCalendar.Advance(agreed, definition, pending.Date, events);
        Assert.False(appointed.Assembly!.Caretaker);
        Assert.Equal(c.NextElection, appointed.NextElection);
        Assert.Null(appointed.ElectionCycle!.EarlyElectionCalledOn);
        Assert.Equal(parties[1].Id, appointed.Assembly.Cabinet![0]);

        var disqualified = WithOrder(agreed, agreed.Institutions!.Government! with { SuppressedParty = parties[1].Id });
        var refused = ElectionCalendar.Advance(disqualified, definition, pending.Date, events);
        Assert.True(refused.Assembly!.Caretaker);
        Assert.Null(refused.Assembly.Pending);
        var round = refused.Assembly.Formation!;
        Assert.Equal(2, round.Rejections);
        Assert.Equal(rejected.Assembly!.Formation!.FirstRejection, round.FirstRejection);
        Assert.Equal(parties.Take(2).Select(p => p.Id), round.Tries);
        Assert.Equal(pending.Date.AddDays(7), round.Due);
    }

    [Fact]
    public void FormationRoundAppointsAnInterimCabinetEvenWhenDissolutionIsBarred()
    {
        var on = new DateOnly(2001, 1, 6);
        var c = HungChamber("BGR", on);
        var order = c.Institutions!.Government!;
        c = WithOrder(c, order with { Indirect = order.Indirect! with { Next = on.AddMonths(3) } });
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var exhausted = NextHearing(NextHearing(NextHearing(c, events), events), events);
        Assert.Equal(3, exhausted.Assembly!.Formation!.Rejections);
        Assert.Null(exhausted.ElectionCycle!.EarlyElectionCalledOn);
        var acting = exhausted.Assembly.Pending!;
        Assert.True(acting.Caretaker);
        var def = Scenario.Countries.Single(d => d.Id == c.Id);
        var interim = ElectionCalendar.Advance(exhausted, def, acting.Date, events);
        Assert.True(interim.Assembly!.IndependentCaretaker);
        var protectedTerm = NextHearing(interim, events);
        Assert.Null(protectedTerm.Assembly!.Pending);
        Assert.Null(protectedTerm.ElectionCycle!.EarlyElectionCalledOn);
        var renewed = NextHearing(WithOrder(protectedTerm, order), events);
        Assert.Null(renewed.Assembly!.Formation);
        Assert.Null(renewed.Assembly.Pending);
        Assert.NotNull(renewed.ElectionCycle!.EarlyElectionCalledOn);
        Assert.Equal(3, events.Count(e => e.Type == "cabinet_formation_failed"));
        Assert.Single(events, e => e.Type == "cabinet_formed");
        Assert.Single(events, e => e.Type == "early_election_called");
    }

    [Fact]
    public void FormationRoundCountsFromTheFirstRejectedVoteAndObservesTheExplicitException()
    {
        var on = new DateOnly(2001, 1, 6);
        var c = HungChamber("ESP", on);
        var order = c.Institutions!.Government!;
        c = WithOrder(c, order with { Legislature = new(0, 0, "Funded", on.AddDays(-54)) });
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var first = NextHearing(c, events);
        var rejected = Assert.Single(events);
        Assert.Equal(on.AddDays(21), rejected.Date);
        Assert.Equal(rejected.Date.AddMonths(2), first.Assembly!.Formation!.Due);
        Assert.Null(first.ElectionCycle!.EarlyElectionCalledOn);
        var final = NextHearing(first, events);
        Assert.Equal(rejected.Date.AddMonths(2), final.ElectionCycle!.EarlyElectionCalledOn);
        Assert.Equal(rejected.Date.AddMonths(2).AddDays(54), final.NextElection);
        Assert.Equal(rejected.Id, Assert.Single(events, e => e.Type == "early_election_called").CauseId);
        Assert.Single(events, e => e.Type == "cabinet_formation_failed");
    }

    [Fact]
    public void FormationRoundObservesPresidentialLimitsAndDoesNotInventMoreRejectedVotes()
    {
        var on = new DateOnly(2001, 1, 6);
        var c = HungChamber("ROU", on);
        var order = c.Institutions!.Government!;
        Assert.False(LegislativeConsent.MayDissolve(c with
        {
            Assembly = c.Assembly! with { Formation = null }
        }, on, true));
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var second = NextHearing(NextHearing(c, events), events);
        var due = on.AddDays(70);
        Assert.Equal(due, second.Assembly!.Formation!.Due);
        var law = order.Charter!.Procedure.Formation!;
        Assert.True(LegislativeConsent.AfterRejections(second, due, law));
        Assert.False(LegislativeConsent.AfterRejections(second with
        {
            ElectionCycle = second.ElectionCycle! with { LastDissolution = on.AddDays(-2) }
        }, due, law));
        var protectedTerm = WithOrder(second, order with { Indirect = order.Indirect! with { Next = due.AddMonths(4) } });
        Assert.False(LegislativeConsent.AfterRejections(protectedTerm, due, law));
        var deferred = NextHearing(protectedTerm, events);
        Assert.Equal(2, events.Count);
        Assert.Equal(2, deferred.Assembly!.Formation!.Rejections);
        Assert.Null(deferred.ElectionCycle!.EarlyElectionCalledOn);
        var emergency = WithOrder(deferred, order with { Emergency = new(EmergencyCause.Invasion, due, due.AddMonths(3)) });
        Assert.Null(NextHearing(emergency, events).ElectionCycle!.EarlyElectionCalledOn);
        Assert.Equal(2, events.Count);
    }

    [Theory]
    [InlineData(2, false)]
    [InlineData(4, true)]
    public void FormationRoundKeepsTheOrdinaryCalendarAfterFourRejections(int monthsAway, bool extraordinary)
    {
        var on = new DateOnly(2001, 1, 6);
        var ordinary = on.AddDays(56).AddMonths(monthsAway);
        var c = HungChamber("SWE", on) with { NextElection = ordinary };
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        for (var i = 0; i < 4; i++) c = NextHearing(c, events);
        Assert.Equal(4, events.Count(e => e.Type == "cabinet_formation_failed"));
        Assert.Null(c.Assembly!.Formation);
        Assert.Equal(extraordinary, c.NextElection < ordinary);
        Assert.Equal(extraordinary ? ordinary : null, c.ElectionCycle!.OrdinaryPoll);
    }
}
