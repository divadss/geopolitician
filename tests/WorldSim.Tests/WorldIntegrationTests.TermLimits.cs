using System.Collections.Immutable;
using System.Text.Json;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void EarlyVoteCanElectOnlyTheRemainderOfTheOriginalTerm()
    {
        var c = RegimeCountry("SWE");
        var def = Scenario.Countries.Single(d => d.Id == c.Id);
        var charter = c.Institutions!.Government!.Charter!;
        var on = new DateOnly(2000, 7, 1);
        var due = LegislativeConsent.ElectionDate(on, charter);
        var ordinary = c.NextElection;
        var called = c with { ElectionCycle = c.ElectionCycle!.Call(on, ordinary, charter), NextElection = due };
        Assert.Equal(ordinary, called.ElectionCycle.OrdinaryPoll);
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var next = ElectionCalendar.Advance(called, def, due, events);
        Assert.Equal(due, next.ElectionCycle!.LastEarlyPoll);
        Assert.Equal(ordinary, next.NextElection);
        Assert.Equal(ElectionCalendar.EventId(on, "early_election_called", c.Id),
            Assert.Single(events, e => e.Type == "general_election").CauseId);
        Assert.Equal(ordinary, ElectionCalendar.Restore(next, def, due, null).NextElection);

        var second = next.ElectionCycle.Call(due.AddDays(20), ordinary, charter);
        var repeat = JsonSerializer.Deserialize<ElectionCycle>(JsonSerializer.Serialize(second));
        var after = ElectionCycle.Renew(repeat, due.AddDays(80), 4, true);
        Assert.Equal(ordinary, after.OrdinaryPoll);
        Assert.Equal(due.AddDays(87), after.ReviewOn);
        var rerun = ElectionCycle.Renew(after with { RerunOrderedOn = after.ReviewOn }, due.AddDays(147), 4, false);
        Assert.Equal(due.AddDays(147), rerun.LastEarlyPoll);
        Assert.Equal(ordinary, rerun.OrdinaryPoll);
        Assert.Null(ElectionCycle.Renew(rerun, ordinary, 4, false).OrdinaryPoll);
        Assert.Null(c.ElectionCycle.Call(on, ordinary, RegimeCountry("GBR").Institutions!.Government!.Charter).OrdinaryPoll);
    }

    [Fact]
    public void EarlyVoteRespectsProtectedTermsAndTheOverlapException()
    {
        var c = RegimeCountry("CZE");
        var g = c.Institutions!.Government!;
        var on = new DateOnly(2001, 4, 1);
        CountryState Set(string definition, DateOnly poll, DateOnly handover, DateOnly next)
        {
            var rules = Scenario.Countries.Single(d => d.Id == definition).Charter!;
            return WithOrder(c, g with
            {
                Charter = rules,
                Indirect = new(null, on.AddYears(-4), handover, 0, 0),
                Legislature = null
            }) with
            { Assembly = c.Assembly! with { Election = poll }, NextElection = next };
        }
        var active = Set("PRT", on.AddMonths(-5), on.AddYears(2), on.AddYears(2));
        Assert.False(LegislativeConsent.MayDissolve(active, on, false));
        Assert.True(LegislativeConsent.MayDissolve(active, on.AddMonths(1), false));
        var ending = Set("ITA", on.AddYears(-2), on.AddMonths(3), on.AddYears(2));
        Assert.False(LegislativeConsent.MayDissolve(ending, on, false));
        var overlap = ending with { NextElection = on.AddMonths(8) };
        Assert.True(LegislativeConsent.MayDissolve(overlap, on, false));
        var chamber = Set("LTU", on.AddYears(-2), on.AddMonths(2), on.AddYears(2));
        Assert.False(LegislativeConsent.MayDissolve(chamber, on, true));
        Assert.True(LegislativeConsent.MayVoteOnTerm(chamber, on));
        var advice = Set("FIN", on.AddYears(-1), on.AddYears(2), on.AddYears(2));
        Assert.False(LegislativeConsent.MayDissolve(advice, on, false));
        Assert.True(LegislativeConsent.MayDissolve(advice, on, false, cabinet: true));
    }

    [Fact]
    public void EarlyVoteIntervalsDoNotRestartAfterEveryOrdinaryElection()
    {
        var c = RegimeCountry("FRA");
        var g = c.Institutions!.Government!;
        var on = new DateOnly(2012, 1, 1);
        var called = on.AddYears(-5);
        var poll = LegislativeConsent.ElectionDate(called, g.Charter);
        Assert.InRange(poll.DayNumber - called.DayNumber, 20, 40);
        var active = WithOrder(c, g with { Legislature = new(0, 0, "Funded", called) }) with
        {
            ElectionCycle = new(on.AddMonths(-1), 5) { LastEarlyPoll = poll },
            NextElection = on.AddYears(4),
            Assembly = c.Assembly! with { Election = on.AddMonths(-1), Pending = null }
        };
        Assert.True(LegislativeConsent.MayDissolve(active, on, false));
        Assert.False(LegislativeConsent.MayDissolve(active with
        {
            ElectionCycle = active.ElectionCycle! with { LastEarlyPoll = on.AddMonths(-11) }
        }, on, false));
    }

    [Fact]
    public void CabinetNegotiationsSeparateChoiceOfLeaderFromAnAlreadyElectedPremier()
    {
        var c = RegimeCountry("ISR");
        var life = c.Politics!;
        var first = life.Parties[0];
        var parties = life.Parties.Take(8).Select(p => p with
        {
            Admitted = true,
            Program = first.Program,
            Organization = null,
            Cohesion = 90
        }).ToImmutableArray();
        var ids = parties.Select(p => p.Id).ToArray();
        var model = life with { Parties = parties, PartiesDetail = null, Trust = 68 };
        var house = new AssemblyState(life.AsOf, ids.ToDictionary(id => id, _ => 15));
        var ordinary = PoliticalBallots.Negotiate(model, house, ids, 61);
        var focused = PoliticalBallots.Negotiate(model, house, ids, 61, requiredLeader: ids[0]);
        Assert.True(focused.Delay < ordinary.Delay);
        Assert.True(focused.Delay <= c.Institutions!.Government!.Charter!.Representation!.Premier!.FormationDays);
        Assert.Equal(ids[0], focused.Cabinet[0]);
        Assert.Equal(ordinary.Votes, focused.Votes);
        Assert.True(focused.Division.Approves(InvestitureRule.Absolute));
        var barred = model with { Parties = parties.SetItem(0, parties[0] with { Admitted = false }) };
        Assert.Empty(PoliticalBallots.Negotiate(barred, house, ids, 61, requiredLeader: ids[0]).Cabinet);
    }
}
