using System.Collections.Immutable;
using System.Text.Json;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Theory]
    [InlineData("CZE")]
    [InlineData("USA")]
    [InlineData("CHE")]
    [InlineData("CHN")]
    public void EmergencyIsBoundToAThreatAndLimitedByTheActualConstitution(string id)
    {
        var c = RegimeCountry(id) with { GovernmentSupport = 90 };
        var g = c.Institutions!.Government!;
        var rule = g.Charter! with { Articles = new(EmergencyTerm: 2, Renewals: 1) };
        g = g with { Charter = rule, Emergency = null, Cooldown = 24 };
        var threat = new PoliticalSignals(Fighting: true, Invader: "XYZ", Occupied: .10);
        var on = g.Reviewed.AddMonths(1);
        Assert.Null(EmergencyProtocol.Review(c, g, new(), on, 0));
        Assert.Null(EmergencyProtocol.Review(c, g, new(Fighting: true), on, 0));
        var order = EmergencyProtocol.Review(c, g, threat, on, 1)!;
        Assert.Equal(EmergencyCause.Invasion, order.Cause);
        Assert.Equal(on.AddMonths(2), order.Expires);
        Assert.False(order.Applies(on.AddDays(-1)));
        Assert.True(order.Applies(on));
        Assert.False(order.Applies(order.Expires));
        g = g with { Emergency = order };
        Assert.Same(order, EmergencyProtocol.Review(c, g, threat, on.AddMonths(1), 1));
        var renewal = EmergencyProtocol.Review(c, g, threat, order.Expires, 1)!;
        Assert.Equal(EmergencyOutcome.Renewed, renewal.Outcome);
        Assert.True(renewal.Votes > renewal.Seats / 2);
        Assert.Equal(on.AddMonths(4), renewal.Expires);
        Assert.Equal(1, renewal.Renewals);
        Assert.Equal(renewal, JsonSerializer.Deserialize<EmergencyDeclaration>(JsonSerializer.Serialize(renewal)));
        g = g with { Emergency = renewal };
        var end = EmergencyProtocol.Review(c, g, threat, renewal.Expires, 1)!;
        Assert.Equal(EmergencyOutcome.TermLimit, end.Outcome);
        Assert.Equal(renewal.Expires, end.Ended);
        Assert.Same(end, EmergencyProtocol.Review(c, g with { Emergency = end }, threat, end.Expires.AddMonths(1), 1));
        Assert.Null(EmergencyProtocol.Review(c, g with { Emergency = end }, new(), end.Expires.AddMonths(3), 1));
        var calm = EmergencyProtocol.Review(c, g, new(), renewal.Expires.AddMonths(-1), 0)!;
        Assert.Equal(EmergencyOutcome.Lifted, calm.Outcome);
        Assert.False(calm.Applies(calm.Ended!.Value));
        var suspended = EmergencyProtocol.Review(c, g with { Authority = RegimeState.Junta }, threat, on.AddMonths(3), 0)!;
        Assert.Equal(EmergencyOutcome.Superseded, suspended.Outcome);
    }

    [Fact]
    public void EmergencyOverrideIsBoundedAndCourtsCanEndItEarly()
    {
        var c = RegimeCountry("CZE");
        var g = c.Institutions!.Government!;
        var on = g.Reviewed.AddMonths(1);
        var law = g.Charter! with { Articles = new(EmergencyTerm: 3, Renewals: 0) };
        var old = new EmergencyDeclaration(EmergencyCause.CivilConflict, on.AddMonths(-3), on);
        var threat = new PoliticalSignals(Rebellion: true, RebelProgress: 40);
        g = g with { Charter = law, Emergency = old, SecurityLoyalty = 84 };
        c = c with { Politics = c.Politics! with { Power = c.Politics.Power with { MediaControl = 99 } } };
        Assert.Equal(EmergencyOutcome.TermLimit, EmergencyProtocol.Review(c, g, threat, on, 0)!.Outcome);
        var rules = c.Institutions.Practice;
        c = c with { Institutions = c.Institutions with { Practice = rules with { Axes = rules.Axes with { ExecutiveChecks = 18 } } } };
        var decree = EmergencyProtocol.Review(c, g, threat, on, 0)!;
        Assert.Equal(EmergencyOutcome.Overridden, decree.Outcome);
        Assert.Equal(0, decree.Renewals);
        var influence = g.Influence!;
        var restored = influence with { Actual = influence.Actual with { Courts = 9 }, Trust = influence.Trust with { Courts = 72 } };
        g = g with { Emergency = decree, Influence = restored };
        Assert.Equal(EmergencyOutcome.Annulled, EmergencyProtocol.Review(c, g, threat, on.AddMonths(1), .9)!.Outcome);
        Assert.Equal(EmergencyOutcome.TermLimit, EmergencyProtocol.Review(c, g, threat, decree.Expires, 0)!.Outcome);
        Assert.Equal(EmergencyOutcome.TermLimit, EmergencyProtocol.Review(c with { Assembly = c.Assembly! with { Caretaker = true } },
            g with { Emergency = old }, threat, on, 0)!.Outcome);
    }

    [Fact]
    public void EmergencyReliefUsesTheBudgetAndEndsWithTheOrder()
    {
        var c = RegimeCountry("FRA");
        var g = c.Institutions!.Government!;
        g = g with { Emergency = null, Cooldown = 12 };
        var on = g.Reviewed.AddMonths(1);
        var def = Scenario.Countries.Single(d => d.Id == c.Id);
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var crisis = RegimeCalendar.Review(def, WithOrder(c, g), new(FoodEmergency: .23), on, 2000, events);
        var order = crisis.Institutions!.Government!;
        Assert.Single(events, e => e.Title == "State of emergency declared");
        Assert.Equal(EmergencyCause.FoodShortage, order.Emergency!.Cause);
        Assert.Equal(100, order.Influence!.Actual.Total, 8);
        var plan = new FiscalPolicy(.2, 1, 1);
        var aid = EmergencyProtocol.Relief(plan, order, on);
        Assert.InRange(aid.CivilFunding, 1.006, 1.012);
        Assert.InRange(aid.FlexibleTransfers, 1.0225, 1.045);
        Assert.Equal(plan.PayrollRate, aid.PayrollRate);
        Assert.Equal(plan, EmergencyProtocol.Relief(plan, order, order.Emergency.Expires));
        Assert.Equal(plan, EmergencyProtocol.Relief(plan, order with { Authority = RegimeState.Collapse }, on));
        var recovered = RegimeCalendar.Review(def, crisis, new(), on.AddMonths(1), 2000, events);
        Assert.Single(events, e => e.Title == "Emergency measures lifted");
        Assert.Equal(plan, EmergencyProtocol.Relief(plan, recovered.Institutions!.Government, on.AddMonths(1)));
        Assert.Equal(g.Charter, recovered.Institutions.Government!.Charter);
    }

    [Fact]
    public void EmergencySignalsRequireAReportOrASevereShortageAndCannotStallLegislationForever()
    {
        var c = RegimeCountry("FRA");
        var g = c.Institutions!.Government!;
        var on = g.Reviewed.AddMonths(1);
        var blind = g with { Influence = g.Influence! with { Capacity = .35, Distortion = .85 } };
        Assert.Null(EmergencyProtocol.Review(c, blind, new(FoodEmergency: .04), on, .5));
        var publicReport = EmergencyProtocol.Review(c, blind, new(FoodEmergency: .04, FoodReported: true), on, .5);
        Assert.NotNull(publicReport);
        var health = new Bill("Healthcare", on.AddMonths(-1), null, 0, 0, "Proposed", 0);
        Assert.True(EmergencyProtocol.AwaitBriefing(blind, health, on));
        Assert.False(EmergencyProtocol.AwaitBriefing(blind with { Emergency = publicReport }, health, on));
        Assert.True(EmergencyProtocol.AwaitBriefing(blind with { Emergency = publicReport }, health with { Title = "Executive powers" }, on));
        Assert.False(EmergencyProtocol.AwaitBriefing(blind, health, on.AddMonths(1)));
    }
}
