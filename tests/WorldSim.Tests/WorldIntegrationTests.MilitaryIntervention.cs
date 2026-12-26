using System.Text.Json;
using WorldSim.Core;
using WorldSim.Simulation;
using static WorldSim.Core.RegimeState;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void MilitaryInterventionSeparatesRegularOfficeSuccessionFromAnActualSeizure()
    {
        var contest = new SuccessionContest("Council", "Senior officers", 70, Scenario.Start, "Senior officers");
        Assert.False(MilitaryIntervention.CoerciveSuccession(contest));
        var forced = contest with { Forced = true };
        Assert.True(MilitaryIntervention.CoerciveSuccession(forced));
        Assert.False(MilitaryIntervention.CoerciveSuccession(forced with { Winner = "Council" }));
        Assert.False(MilitaryIntervention.CoerciveSuccession(forced with { Establishment = forced.Challenger }));
        Assert.False(MilitaryIntervention.CoerciveSuccession(forced with { Winner = null }));
        var restored = JsonSerializer.Deserialize<SuccessionContest>(JsonSerializer.Serialize(forced));
        Assert.Equal(forced, restored);
        Assert.True(MilitaryIntervention.CoerciveSuccession(restored));
    }

    [Fact]
    public void MilitaryInterventionDoesNotDoubleCountAJuntaOrADefectingForce()
    {
        var order = RegimeCountry("BRA").Institutions!.Government! with
        {
            OfficerAmbition = 58,
            ArmyLoyalty = 42,
            SecurityLoyalty = 53,
            Resilience = 52,
            Cooldown = 0,
            LastCoup = null
        };
        var day = Scenario.Start.AddYears(12);
        var signals = new PoliticalSignals();
        double Risk(RegimeState g, PoliticalSignals input) => MilitaryIntervention.Attempt(g, input, day, 42, 0, 0, 1);
        var ordinary = Risk(order, signals);
        Assert.True(ordinary > 0);
        Assert.Equal(0, Risk(order, signals with { Army = false }));
        Assert.Equal(0, Risk(order with { Cooldown = 2 }, signals));
        Assert.Equal(0, Risk(order with { Authority = Occupation }, signals));
        Assert.True(Risk(order, signals with { Defection = .8 }) < ordinary);
        Assert.True(Risk(order, signals with { CoupWave = 1 }) > ordinary);
        var recent = order with { LastCoup = day.AddYears(-1) };
        var military = order with { Authority = Junta };
        var both = military with { LastCoup = recent.LastCoup };
        Assert.True(Risk(both, signals) > Risk(military, signals));
        Assert.True(Risk(both, signals) - Risk(military, signals) < Risk(recent, signals) - ordinary);
        Assert.Equal(ordinary, Risk(recent with { LastCoup = day.AddYears(-7) }, signals));
        double Success(RegimeState g, PoliticalSignals input, double unity = 50) =>
            MilitaryIntervention.Success(g, input, 42, .4, unity, 0);
        var baseline = Success(order, signals);
        Assert.True(Success(order, signals, 80) > baseline);
        Assert.True(Success(order, signals with { Intelligence = 90 }) < baseline);
        Assert.True(Success(order, signals with { Defection = .4 }) < baseline);
        Assert.True(Success(order with { SecurityLoyalty = 70 }, signals) < baseline);
        Assert.Equal(0, Success(order, signals with { Army = false }));
        Assert.InRange(MilitaryIntervention.Success(order with
        {
            OfficerAmbition = 100,
            SecurityLoyalty = 0,
            Resilience = 0
        }, signals, 100, .55, 100, .7), .5, .94);
    }

    [Fact]
    public void MilitaryInterventionOnlyCountsAvailableLocalLandForces()
    {
        var def = Scenario.Countries.Single(d => d.Id == "BRA");
        var city = def.Regions[0].Id;
        var away = def.Regions[1].Id;
        var day = Scenario.Start;
        var army = new DefenseState(def.Id, 1000, 0, 10, 70);
        var input = new PoliticalSignals(Capitals: new HashSet<string> { city });
        var garrison = new ArmyFormation("capital", city, MilitaryBranch.Land, 100);
        double Access(ArmyFormation a) =>
            MilitaryIntervention.Access(def, input with
            {
                Force = army with
                {
                    Composition = new([], [new(city, MilitaryBranch.Land, 1000)], 0, "test", default,
                        Formations: [a, new("away", away, MilitaryBranch.Land, 900)])
                }
            }, day);
        var remote = Access(garrison with { RegionId = away });
        Assert.True(Access(garrison) > remote);
        Assert.True(Access(garrison with { Fatigue = 70 }) < Access(garrison));
        Assert.Equal(remote, Access(garrison with { RestUntil = day.AddDays(1) }));
        Assert.Equal(remote, Access(garrison with { DispersedUntil = day.AddDays(1) }));
        Assert.Equal(remote, Access(garrison with { Branch = MilitaryBranch.Air }));
        Assert.Equal(remote, Access(garrison with { Mission = new("battle", away, false) }));
        Assert.Equal(0, MilitaryIntervention.Access(def, new(Force: army), day));
        var cities = input with
        {
            Capitals = new HashSet<string> { city, away, "foreign" },
            Force = army with
            {
                Composition = new([], [new(away, MilitaryBranch.Land, 50), new("foreign", MilitaryBranch.Land, 950)],
                    0, "test", default)
            }
        };
        Assert.Equal(.2, MilitaryIntervention.Access(def, cities, day), 10);
        Assert.Equal(0, MilitaryIntervention.Access(def, cities with
        {
            Capitals = new HashSet<string> { "foreign" }
        }, day));
    }
}
