using System.Text.Json;
using WorldSim.Core;
using WorldSim.Simulation;
using static WorldSim.Core.RegimeState;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void SecurityInterventionRequiresAnOrganisedNetworkAndAnExistingService()
    {
        var order = RegimeCountry("ISL").Institutions!.Government! with
        {
            Resilience = 31,
            SecurityLoyalty = 42,
            Cooldown = 0
        };
        var signal = new PoliticalSignals(Army: false, Force: new("ISL", 0, 0, 0, 0));
        double Risk(PoliticalSignals input, double personnel = 200, double strain = 12, double history = 0) =>
            SecurityIntervention.Attempt(order, input, personnel, strain, history, 1);
        Assert.Equal(0, Risk(signal));
        Assert.Equal(0, Risk(signal, 0, 95));
        Assert.Equal(0, Risk(signal with { Force = null }, strain: 95));
        Assert.Equal(0, Risk(signal with { Army = true }, strain: 95));
        Assert.Equal(0, Risk(signal with { Force = signal.Force! with { ActivePersonnel = 60 } }, strain: 95));
        Assert.True(Risk(signal, history: .001) > 0);
        var peaceful = signal with { RebelProgress = 90 };
        Assert.Equal(0, Risk(peaceful));
        Assert.Equal(SecurityIntervention.Success(order, signal, 56, .35),
            SecurityIntervention.Success(order, peaceful, 56, .35));
        Assert.True(Risk(signal with { Rebellion = true, RebelProgress = 55 }) > 0);
        Assert.True(Risk(signal, strain: 85) > Risk(signal, strain: 55));
        Assert.Equal(0, SecurityIntervention.Attempt(order with { Authority = Occupation }, signal, 200, 80, 0, 1));
        Assert.Equal(0, SecurityIntervention.Attempt(order with { Cooldown = 1 }, signal, 200, 80, 0, 1));
        var recent = order with
        {
            Since = Scenario.Start,
            Reviewed = Scenario.Start.AddYears(12),
            InterventionAttempts = new(Scenario.Start.AddMonths(143)),
            Cooldown = 5
        };
        var exposure = MilitaryIntervention.Networks(recent.InterventionAttempts, recent.Reviewed);
        Assert.True(SecurityIntervention.Attempt(recent, signal, 200, 80, exposure, 1) > 0);
        Assert.Equal(0, SecurityIntervention.Attempt(recent with { Authority = Interim }, signal, 200, 80, exposure, 1));
        Assert.True(SecurityIntervention.Success(order, signal, 68, .4) >
            SecurityIntervention.Success(order with { SecurityLoyalty = 95 }, signal, 68, .4));
    }

    [Fact]
    public void SecurityInterventionCanFailOrCreateACaretakerWithoutInventingAnArmy()
    {
        var state = RegimeCountry("ISL");
        var order = state.Institutions!.Government! with
        {
            Resilience = 3,
            SecurityLoyalty = 10,
            Cooldown = 0
        };
        var nation = WithOrder(state, order);
        var date = order.Reviewed.AddMonths(1);
        var input = new PoliticalSignals(Army: false, Rebellion: true, RebelProgress: 45,
            Force: new(nation.Id, 0, 0, 0, 0));
        double Draw(int seed, string key) => RandomEventCalendar.Sample(seed, date, "constitution/" + key, nation.Id);
        var attempts = Enumerable.Range(1, 200000).Where(seed => Draw(seed, "putsch") < .0004);
        var defeat = attempts.First(seed => Draw(seed, "security headquarters") > .9);
        var victory = attempts.First(seed => Draw(seed, "security headquarters") < .08);
        var failed = ReviewOrder(nation, input, defeat);
        Assert.Contains(failed.Institutions!.Government!.History, h => h.Reason == SecurityIntervention.Defeat);
        Assert.False(RegimeState.TookPower(failed, date));
        Assert.Equal(nation.NextElection, failed.NextElection);
        var next = ReviewOrder(nation, input, victory);
        Assert.True(RegimeState.TookPower(next, date));
        Assert.Equal(Interim, next.Institutions!.Government!.Authority);
        Assert.False(next.Institutions.Government.Military);
        Assert.Contains(next.Institutions.Government.History, h => h.Reason == SecurityIntervention.Takeover);
        Assert.Equal(InterventionOrigin.Security, next.Institutions.Government.InterventionAttempts?.Origin);
        Assert.Equal(InterventionOrigin.Security, failed.Institutions!.Government!.InterventionAttempts?.Origin);
        Assert.Null(next.ExecutiveCycle);
        Assert.Equal(DateOnly.MaxValue, next.NextElection);
        var restored = JsonSerializer.Deserialize<RegimeState>(JsonSerializer.Serialize(next.Institutions.Government))!;
        Assert.Equal(date, restored.LastCoup);
        Assert.False(restored.Military);
        Assert.False(RegimeState.TookPower(ReviewOrder(nation with { Safety = null }, input, victory), date));
    }
}
