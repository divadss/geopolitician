using System.Collections.Immutable;
using System.Text.Json;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Theory]
    [InlineData("ARG", 4, 2, 1, 2003)]
    [InlineData("PHL", 6, 1, 1, 2004)]
    [InlineData("TUN", 5, 3, 3, 2004)]
    [InlineData("BEN", 5, 2, 1, 2001)]
    [InlineData("KAZ", 7, 2, 1, 2005)]
    [InlineData("BLR", 5, 2, 1, 2001)]
    [InlineData("HND", 4, 1, 1, 2001)]
    [InlineData("TZA", 5, 2, 1, 2000)]
    [InlineData("NGA", 4, 2, 1, 2003)]
    [InlineData("TJK", 7, 1, 1, 2006)]
    [InlineData("HRV", 5, 2, 0, 2000)]
    [InlineData("IRL", 7, 2, 1, 2004)]
    [InlineData("ISL", 4, int.MaxValue, 1, 2000)]
    public void PresidentialTermsFollowTheLatestMandate(string id, int years, int limit, int served, int next)
    {
        var definition = Scenario.Countries.Single(d => d.Id == id);
        var law = Assert.IsType<ExecutiveElectionLaw>(definition.ExecutiveElectionLaw);
        Assert.Equal(years, law.TermYears);
        Assert.Equal(limit, law.MaximumConsecutiveTerms);
        Assert.Equal(served, law.OpeningOfficeholder.ConsecutiveTerms);
        Assert.Equal(next, law.FirstElection.Year);
        Assert.True(law.PreviousElection < law.OpeningOfficeholder.TermStarted);
        Assert.Equal(law.TermYears, ExecutiveCalendar.Initialize(definition)!.CurrentTermYears);
        Assert.Equal(limit > served, law.RulesFor(Scenario.Start, law.FirstElection)
            .CanStand(ExecutiveCalendar.Initialize(definition)!, law.OpeningOfficeholder.Name));
    }

    [Theory]
    [InlineData("ARG", 450, 430, false)]
    [InlineData("ARG", 451, 430, true)]
    [InlineData("ARG", 400, 300, false)]
    [InlineData("ARG", 400, 299, true)]
    [InlineData("ECU", 400, 299, false)]
    [InlineData("ECU", 401, 300, true)]
    [InlineData("NIC", 450, 430, true)]
    [InlineData("NIC", 449, 412, false)]
    [InlineData("CRI", 400, 379, false)]
    [InlineData("CRI", 401, 379, true)]
    [InlineData("SLE", 550, 429, true)]
    [InlineData("SLE", 549, 429, false)]
    public void PresidentialTermsCompareBothUnroundedMargins(string id, int votes, int runner, bool valid)
    {
        var voting = Scenario.Countries.Single(d => d.Id == id).ExecutiveElectionLaw!.Voting!;
        Assert.Equal(valid, voting.Sufficient(votes, runner, 1000));
        Assert.False(voting.Sufficient(0, 0, 0));
        Assert.False(voting.Sufficient(500, 500, 1000));
    }

    [Theory]
    [InlineData("GTM", "2000-01-14", "GT13", 1)]
    [InlineData("URY", "2000-03-01", "UY1", 1)]
    [InlineData("NAM", "2000-03-21", "south-west-african-peoples-organization", 3)]
    [InlineData("MOZ", "2000-01-15", "mozambican-liberation-front", 2)]
    public void PresidentialTermsDoNotRerunDecidedPolls(string id, string on, string party, int terms)
    {
        var def = Scenario.Countries.Single(d => d.Id == id);
        var cycle = ExecutiveCalendar.Initialize(def)!;
        var transfer = DateOnly.ParseExact(on, "yyyy-MM-dd");
        Assert.True(cycle.LastElection < Scenario.Start);
        Assert.True(cycle.LastElection > cycle.Officeholder.TermStarted);
        Assert.Equal(transfer, cycle.PendingTransition!.Inauguration);
        Assert.Equal(party, cycle.PendingTransition.Winner!.PartyId);
        var state = RegimeCountry(id) with { ExecutiveCycle = cycle, GovernmentSupport = 0 };
        Assert.Same(state, ExecutiveCalendar.Advance(state, def, transfer.AddDays(-1)));
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var next = ExecutiveCalendar.Advance(state, def, transfer, events);
        Assert.Equal("executive_inauguration", Assert.Single(events).Type);
        Assert.Null(events[0].CauseId);
        Assert.Equal(party, next.ExecutiveCycle!.Officeholder.PartyId);
        Assert.Equal(terms, next.ExecutiveCycle.Officeholder.ConsecutiveTerms);
        Assert.Equal(terms > 1, cycle.Officeholder.Name == next.ExecutiveCycle.Officeholder.Name);
        Assert.Null(next.ExecutiveCycle.PendingTransition);
        Assert.Equal(cycle.NextElection, next.ExecutiveCycle.NextElection);
        Assert.Equal(next.ExecutiveCycle.Officeholder,
            ExecutiveCalendar.Restore(state with { ExecutiveCycle = null }, def, transfer)!.Officeholder);
        Assert.Same(next.ExecutiveCycle, ExecutiveCalendar.Restore(next, def, transfer));
        if (terms >= def.ExecutiveElectionLaw!.MaximumConsecutiveTerms)
            Assert.False(def.ExecutiveElectionLaw.RulesFor(transfer, cycle.NextElection)
                .CanStand(next.ExecutiveCycle, next.ExecutiveCycle.Officeholder.Name));
    }

    [Theory]
    [InlineData("CHL", 47.95, 47.51, "2000-03-11")]
    [InlineData("GNB", 38.81, 23.37, "2000-02-17")]
    public void PresidentialTermsKeepUnfinishedRoundsOpen(string id, double first, double second, string on)
    {
        var def = Scenario.Countries.Single(d => d.Id == id);
        var cycle = ExecutiveCalendar.Initialize(def)!;
        var runoff = Assert.IsType<ExecutiveRunoff>(cycle.Runoff);
        Assert.Equal(new DateOnly(2000, 1, 16), cycle.NextElection);
        Assert.Equal(first, runoff.FirstShare);
        Assert.Equal(second, runoff.SecondShare);
        Assert.Null(cycle.PendingTransition);
        Assert.True(runoff.FirstRound < Scenario.Start);
        var nation = RegimeCountry(id) with { ExecutiveCycle = cycle };
        var polled = ExecutiveCalendar.Advance(nation, def, cycle.NextElection).ExecutiveCycle!;
        Assert.Null(polled.Runoff);
        Assert.Equal(DateOnly.ParseExact(on, "yyyy-MM-dd"), polled.PendingTransition!.Inauguration);
        Assert.False(polled.PendingTransition.IncumbentReelected);
        Assert.Equal(def.ExecutiveElectionLaw!.FirstElection, polled.NextElection);
        if (id == "CHL")
        {
            var high = ExecutiveCalendar.Advance(nation with { GovernmentSupport = 100 }, def, cycle.NextElection);
            var low = ExecutiveCalendar.Advance(nation with { GovernmentSupport = 0 }, def, cycle.NextElection);
            Assert.Equal(runoff.First, high.ExecutiveCycle!.PendingTransition!.Winner);
            Assert.Equal(runoff.Second, low.ExecutiveCycle!.PendingTransition!.Winner);
        }
        var invalidated = nation with { ExecutiveCycle = cycle with { DeceasedOfficeholders = [runoff.First.Name!] } };
        var retry = ExecutiveCalendar.Advance(invalidated, def, cycle.NextElection).ExecutiveCycle!;
        Assert.Null(retry.PendingTransition);
        Assert.Null(retry.Runoff);
        Assert.True(retry.NextElection > cycle.NextElection);
    }

    [Fact]
    public void PresidentialTermsDoNotRenewAnActingHolderOrResurrectTheDeparted()
    {
        var def = Scenario.Countries.Single(d => d.Id == "NAM");
        var cycle = ExecutiveCalendar.Initialize(def)!;
        var nation = RegimeCountry(def.Id) with { ExecutiveCycle = cycle };
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var acting = ExecutiveCalendar.Succeed(nation, def, Scenario.Start.AddDays(2), "vacancy", events);
        var next = ExecutiveCalendar.Advance(acting, def, cycle.PendingTransition!.Inauguration, events).ExecutiveCycle!;
        Assert.NotEqual(acting.ExecutiveCycle!.Officeholder.Name, next.Officeholder.Name);
        Assert.NotEqual(cycle.Officeholder.Name, next.Officeholder.Name);
        Assert.False(next.Officeholder.Acting);
        Assert.Equal(1, next.Officeholder.ConsecutiveTerms);
        Assert.NotNull(next.DeceasedOfficeholders);
    }

    [Fact]
    public void PresidentialTermsEnforceTheIntervalAfterTheOutgoingTermOnlyOnce()
    {
        var def = Scenario.Countries.Single(d => d.Id == "PAN");
        var law = def.ExecutiveElectionLaw!;
        var opening = ExecutiveCalendar.Initialize(def)!;
        var rules = law.RulesFor(Scenario.Start, opening.NextElection);
        var name = opening.Officeholder.Name!;
        Assert.False(rules.CanStand(opening, name));
        var state = RegimeCountry(def.Id);
        ExecutiveCycle Replace(ExecutiveCycle current, string incoming, DateOnly on)
        {
            var cycle = current with { PendingTransition = new(on, false, new(incoming, "list", "Group")) };
            return ExecutiveCalendar.Advance(state with { ExecutiveCycle = cycle }, def, on).ExecutiveCycle!;
        }
        var second = Replace(opening, "other-1", law.FirstInauguration);
        var restored = JsonSerializer.Deserialize<ExecutiveCycle>(JsonSerializer.Serialize(second))!;
        Assert.False(rules.CanStand(restored, name));
        var third = Replace(restored, "other-2", law.FirstInauguration.AddYears(law.TermYears));
        Assert.True(rules.CanStand(third, name));
        Assert.False(rules.CanStand(third, "other-1"));
    }
}
