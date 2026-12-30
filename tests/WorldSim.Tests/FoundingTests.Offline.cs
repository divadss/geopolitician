using WorldSim.Application;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class FoundingTests
{
    private static WorldState Direct(WorldEngine engine, WorldState world, CabinetCommand command) =>
        engine.Govern(world, Submit(world, "standing", confirm: true) with { Cabinet = command }).World;

    [Fact]
    public void OfflineQuarterKeepsPhaseAndGivesAtLeastThirtySixHours()
    {
        Assert.True(SimulationClock.IsValidSpeed(SimulationClock.Quarter));
        long phase = 0, elapsed = 0;
        var step = TimeSpan.TicksPerMinute;
        for (var i = 0; i < 1440; i++)
        {
            phase = SimulationClock.Accumulate(phase % SimulationClock.Day, step, SimulationClock.Quarter, elapsed)
                + phase / SimulationClock.Day * SimulationClock.Day;
            elapsed += step;
        }
        Assert.Equal(365 * SimulationClock.Day / 4, phase);
        Assert.True(WorldEngine.PersonalReview * SimulationClock.Day > phase * 3 / 2);
    }

    [Fact]
    public void OfflineDailySimulationKeepsPetitionForAFullRealDayAndReportsActualOutcomes()
    {
        var engine = new WorldEngine(Scenario);
        var world = Direct(engine, Presidential.Value, new("preset", "weekend"));
        var start = world.Date;
        var id = world.Countries[^1].Id;
        var petition = Office(world).Agenda.Single(m => m.Action == "supplies");
        while (world.Date < start.AddDays(92)) world = engine.Advance(world, true);
        Assert.True(petition.Review > world.Date);
        var executive = world.PlayerStates!.Find(id)!;
        Assert.True(executive.InOffice);
        Assert.Contains(petition, executive.Office!.Agenda);
        Assert.DoesNotContain(executive.Office.Minutes, m => m.Action is "war" or "nuclear" or "reform");
        Assert.NotEmpty(executive.Office.Continuity!.Log);
        Assert.Equal(276, executive.Office.Continuity.Scheme.Responses);
    }

    [Fact]
    public void OfflineAskKeepsItsOwnDeadlineWhenLimitsChange()
    {
        var engine = new WorldEngine(Scenario);
        var world = Direct(engine, Presidential.Value, new("ministry", Area: "finance", Mode: "ask"));
        world = Direct(engine, world, new("limits", Amount: 0, Days: 276));
        world = Direct(engine, world, new("add", "relief", Metric: "always", Comparison: "eq", Threshold: 1));
        var request = Calendar(engine, world);
        var changed = Direct(engine, request, new("limits", Amount: 0, Days: 138));
        var waiting = Calendar(engine, changed, 180);
        var rule = Office(waiting).Continuity!.Scheme.Rules[0];
        Assert.Equal(request.Date.AddDays(276), rule.ReplyBy);
        Assert.DoesNotContain(Office(waiting).Agenda, m => m.Action == "prioritize");
        var sent = Direct(engine, waiting, new("authorize", Item: rule.Id));
        Assert.Contains(Office(sent).Agenda, m => m.Action == "prioritize" && m.Target == "Emergency");
        Assert.Throws<InvalidOperationException>(() => Direct(engine, sent, new("authorize", Item: rule.Id)));
    }

    [Fact]
    public void OfflinePresetsPreserveBansAndDoNotRaiseSpending()
    {
        var engine = new WorldEngine(Scenario);
        var world = Direct(engine, Presidential.Value, new("limits", Amount: 0, Days: 184));
        world = Direct(engine, world, new("forbid", "mobilize"));
        var war = Direct(engine, world, new("preset", "war"));
        Assert.Equal(0, Office(war).Continuity!.Scheme.Budget);
        Assert.Contains("mobilize", Office(war).Continuity!.Scheme.Forbidden);
    }

    [Fact]
    public void OfflinePeaceCeilingRejectsOverpricedOrUnmonitoredSettlement()
    {
        var start = Presidential.Value;
        var c = start.Countries[^1];
        var entry = new EntryConditions(100, 1000, 100, 1000, null, 0, 0);
        var objective = new WarObjective("Restore borders", null, 100, 0);
        var member = new WarMandate(c.Id, c.Id, start.Date, entry, c.GovernmentTerm, null, objective, objective, 100);
        var country = c with { DeploymentMandate = "guard", Directives = new DomesticOrders(c.GovernmentTerm) { Settlement = new(1, true) } };
        var governments = new Dictionary<string, CountryState> { [c.Id] = country };
        var offer = new SettlementBid(start.Date, "PS-B", 50, true, 10, c.Id, "Proposal");
        bool Allowed(SettlementBid bid) => WarStrategyCalendar.PermittedSettlement(new(start.Date, [member], [bid]), governments);
        Assert.True(Allowed(offer));
        Assert.False(Allowed(offer with { Observers = false }));
        Assert.False(Allowed(offer with { ReparationsUsd = 11 }));
        governments[c.Id] = country with { GovernmentTerm = c.GovernmentTerm + 1 };
        Assert.True(Allowed(offer with { ReparationsUsd = 11 }));
    }

    [Fact]
    public void OfflineCannotDelegateWarOrChangeAConstitution()
    {
        var engine = new WorldEngine(Scenario);
        var world = Presidential.Value;
        foreach (var action in new[] { "nuclear", "war", "reform", "cede", "resign", "withdraw", "union" })
            Assert.Throws<InvalidOperationException>(() => Direct(engine, world, new("add", action,
                Metric: "always", Comparison: "eq", Threshold: 1)));
        Assert.Throws<InvalidOperationException>(() => Direct(engine, world, new("limits", Amount: -1, Days: 138)));
        Assert.Throws<InvalidOperationException>(() => Direct(engine, world, new("add", "mobilize",
            Metric: "war", Comparison: "ge", Amount: 101)));
    }

    [Fact]
    public void OfflineRuleFilesThroughNormalAuthorityAndDoesNotAdvanceTimeOrRevision()
    {
        var engine = new WorldEngine(Scenario);
        var world = Direct(engine, Presidential.Value, new("ministry", Area: "finance", Mode: "rules"));
        world = Direct(engine, world, new("add", "relief", Metric: "always", Comparison: "eq", Threshold: 1, Priority: 9));
        world = Direct(engine, world, new("add", "maintenance", Metric: "always", Comparison: "eq", Threshold: 1));
        var tomorrow = Calendar(engine, world);
        Assert.Equal(world.Revision, tomorrow.Revision);
        var motion = Assert.Single(Office(tomorrow).Agenda, m => m.Action == "prioritize");
        Assert.Equal("Emergency", motion.Target);
        Assert.Equal("filed", motion.Stage);
        Assert.Equal(motion.Id, Office(tomorrow).Continuity!.Log[^1].Motion);
        var effective = Calendar(engine, tomorrow);
        Assert.Equal("Emergency", Office(effective).Policy.Priority);
        Assert.Equal(Office(effective), Office(engine.ReviewPlayerStates(effective)));
    }

    [Fact]
    public void OfflineSpendingExceptionExpiresWithoutSpendingAndOrdersEndWithMandate()
    {
        var engine = new WorldEngine(Scenario);
        var world = Direct(engine, Presidential.Value, new("ministry", Area: "economy", Mode: "rules"));
        world = Direct(engine, world, new("limits", Amount: 0, Days: 184));
        world = Direct(engine, world, new("add", "food", Amount: 2, Metric: "always", Comparison: "eq", Threshold: 1));
        var waiting = Calendar(engine, world);
        Assert.Equal("limit", Office(waiting).Continuity!.Log[^1].Reason);
        Assert.Equal(waiting.Date, Office(waiting).Continuity!.Scheme.Rules[0].Asked);
        var expired = Calendar(engine, waiting, 184);
        Assert.DoesNotContain(Office(expired).Agenda, m => m.Action == "emergency");
        Assert.True(Office(expired).Continuity!.Scheme.Rules[0].Declined);
        var replaced = ChangeOffice(waiting, Office(waiting) with
            { Leader = Office(waiting).Leader with { Mandate = Office(waiting).Leader.Mandate + 1 } });
        Assert.Null(Office(Calendar(engine, replaced)).Continuity);
    }

    [Fact]
    public void OfflineSuspensionAndExpiryCannotTriggerTheOldCatchAllPolicy()
    {
        var engine = new WorldEngine(Scenario);
        var world = Direct(engine, Presidential.Value, new("preset", "weekend"));
        Assert.Equal(world.Date.AddDays(276), Office(world).Agenda[0].Review);
        world = Direct(engine, world, new("save", "A"));
        world = Direct(engine, world, new("preset", "manual"));
        var expired = Calendar(engine, world, 276);
        Assert.DoesNotContain(Office(expired).Minutes, n => n.Result == "delegated");
        var restored = Direct(engine, expired, new("load", "A"));
        Assert.NotEmpty(Office(restored).Continuity!.Scheme.Rules);
    }
}
