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
        double Risk(RegimeState g, PoliticalSignals input) => MilitaryIntervention.Attempt(g, input, day, 42, 0, 0, 1).Total;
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
    public void MilitaryInterventionHistoryAgesEachAttemptIndependentlyAndSurvivesAChangeOfPower()
    {
        var date = new DateOnly(2134, 5, 1);
        Assert.Equal(0, MilitaryIntervention.Networks(null, date));
        var old = MilitaryIntervention.Include(null, date.AddYears(-18));
        Assert.Equal(0, MilitaryIntervention.Networks(old, date));
        var first = MilitaryIntervention.Include(old, date.AddYears(-15));
        var second = MilitaryIntervention.Include(first, date.AddYears(-10));
        var third = MilitaryIntervention.Include(second, date);
        Assert.Equal(first.Latest, third.Earlier);
        Assert.Equal(second.Latest, third.Previous);
        Assert.Equal(third, MilitaryIntervention.Include(third, date));
        Assert.Equal(0, MilitaryIntervention.Networks(third, date.AddYears(18)));
        Assert.True(MilitaryIntervention.Networks(second, date) > MilitaryIntervention.Networks(first, date));
        var prior = MilitaryIntervention.Networks(second, date);
        var current = MilitaryIntervention.Networks(third, date);
        var extra = MilitaryIntervention.Networks(new(date), date);
        Assert.InRange(current, .0068, .0069);
        Assert.True(current > extra && current < prior + extra);
        Assert.Equal(.25 * prior * prior + extra * extra, current * current, 12);
        var concentrated = new InterventionHistory(date, date.AddDays(-1), date.AddDays(-2));
        var clustered = MilitaryIntervention.Networks(concentrated, date);
        Assert.InRange(clustered / extra, 1.14, 1.15);
        Assert.True(clustered > current);
        Assert.Equal(MilitaryIntervention.Networks(new(date), date.AddYears(8)),
            MilitaryIntervention.Networks(third, date.AddYears(8)), 12);
    }

    [Theory]
    [InlineData("BRA")]
    [InlineData("GHA")]
    public void MilitaryInterventionRivalsCanTryAgainButFaceAnAlertGovernment(string id)
    {
        var date = new DateOnly(2115, 6, 1);
        var basic = RegimeCountry(id).Institutions!.Government! with
        {
            Reviewed = date,
            Since = date.AddYears(-10),
            LastCoup = null,
            InterventionAttempts = null,
            Authority = Civil,
            Cooldown = 0,
            Resilience = 31,
            OfficerAmbition = 70,
            SecurityLoyalty = 42,
            ArmyLoyalty = 40
        };
        var recent = basic with { InterventionAttempts = new(date.AddMonths(-12)) };
        var recovering = basic with { InterventionAttempts = new(date.AddYears(-3)) };
        var former = basic with { InterventionAttempts = new(date.AddYears(-6)) };
        double Chance(RegimeState g) => MilitaryIntervention.Attempt(g, new(), date, 28, 0, 0, 1).Total;
        double Success(RegimeState g) => MilitaryIntervention.Success(g, new(), 28, .4, 50, 0);
        Assert.True(Chance(recent) > Chance(recovering));
        Assert.True(Chance(recovering) > Chance(basic));
        Assert.True(Success(recent) < Success(recovering));
        Assert.True(Success(recovering) < Success(basic));
        Assert.Equal(Chance(basic), Chance(former));
        Assert.Equal(Success(basic), Success(former));
        Assert.Equal(0, Chance(recent with { Cooldown = 2 }));
        Assert.Equal(0, MilitaryIntervention.Divisions(new(date.AddDays(1)), date));
        var defeated = MilitaryIntervention.Divisions(new(date.AddMonths(-18)), date);
        Assert.Equal(1, defeated);
        Assert.Equal(.4, MilitaryIntervention.Divisions(recovering.InterventionAttempts, date), 9);
        Assert.Equal(0, MilitaryIntervention.Divisions(former.InterventionAttempts, date));
        Assert.True(Success(basic) > Success(basic with { ArmyLoyalty = 80 }));
    }

    [Theory]
    [InlineData("BRA")]
    [InlineData("GHA")]
    public void MilitaryInterventionRivalsCanMoveDuringConsolidationButNotTwiceInTheSameMonth(string id)
    {
        var date = new DateOnly(2115, 1, 1);
        var lately = date.AddMonths(-1);
        var failed = RegimeCountry(id).Institutions!.Government! with
        {
            Reviewed = date,
            Since = date.AddYears(-8),
            InterventionAttempts = new(lately),
            LastCoup = null,
            Authority = Civil,
            Cooldown = 5,
            Resilience = 31,
            OfficerAmbition = 70,
            ArmyLoyalty = 40
        };
        var junta = failed with { Since = lately, Authority = Junta, LastCoup = lately, Cooldown = 9 };
        double Chance(RegimeState g) => MilitaryIntervention.Attempt(g, new(), date, 28, 0, 0, 1).Total;
        Assert.True(Chance(failed) > 0);
        Assert.True(Chance(junta) > 0);
        Assert.True(Chance(failed with { InterventionAttempts = new(date.AddMonths(-3)), Cooldown = 3 }) > 0);
        Assert.Equal(0, Chance(junta with { Authority = Interim }));
        Assert.Equal(0, Chance(junta with { Authority = Occupation }));
        Assert.Equal(0, Chance(failed with { Since = date }));
        Assert.Equal(0, Chance(failed with { Cooldown = 12 }));
        Assert.Equal(0, Chance(failed with { Cooldown = 0, InterventionAttempts = new(date) }));
        Assert.True(MilitaryIntervention.Blocked(failed, lately.AddDays(12)));
        Assert.True(MilitaryIntervention.Blocked(failed, lately.AddDays(-1)));
    }

    [Theory]
    [InlineData("BRA")]
    [InlineData("GHA")]
    public void MilitaryInterventionSeparatesDissidentNetworksWithoutTwoAttemptsOrInflatingRisk(string id)
    {
        var date = new DateOnly(2115, 6, 1);
        var order = RegimeCountry(id).Institutions!.Government! with
        {
            Reviewed = date,
            Since = date.AddYears(-15),
            LastCoup = null,
            InterventionAttempts = null,
            Authority = Civil,
            Cooldown = 0,
            Resilience = 31,
            OfficerAmbition = 70,
            SecurityLoyalty = 42,
            ArmyLoyalty = 40
        };
        InterventionRisk Risk(RegimeState g, double risk = 1) => MilitaryIntervention.Attempt(g, new(), date, 28,
            MilitaryIntervention.Networks(g.InterventionAttempts, date), 0, risk);
        var ordinary = Risk(order);
        Assert.True(ordinary.Total > 0);
        Assert.Equal(ordinary.Command, ordinary.Total);
        Assert.Equal(InterventionOrigin.Command, ordinary.Select(0));
        Assert.Null(ordinary.Select(ordinary.Command));
        var recent = order with { InterventionAttempts = new(date.AddMonths(-1)) };
        var divided = Risk(recent);
        Assert.Equal(ordinary.Command, divided.Command, 12);
        Assert.True(divided.Total > divided.Command);
        Assert.Equal(InterventionOrigin.Command, divided.Select(double.BitDecrement(divided.Command)));
        Assert.Equal(InterventionOrigin.Dissidents, divided.Select(divided.Command));
        Assert.Equal(InterventionOrigin.Dissidents, divided.Select(double.BitDecrement(divided.Total)));
        Assert.Null(divided.Select(divided.Total));
        Assert.Equal(InterventionOrigin.Dissidents, (divided with { Command = 0 }).Select(0));
        Assert.Equal(divided.Total, ordinary.Total * (1 + MilitaryIntervention.AcuteRate /
            MilitaryIntervention.Background(28)), 12);
        var alert = Risk(recent with { Cooldown = 5 });
        Assert.Equal(0, alert.Command);
        Assert.Equal(divided.Total - ordinary.Total, alert.Total, 12);
        Assert.Equal(0, Risk(recent, 0).Total);
        Assert.Equal(1, Risk(recent, 100000).Command);
        Assert.Equal(InterventionOrigin.Command, Risk(recent, 100000).Select(double.BitDecrement(1)));
        Assert.Null(Risk(recent, 0).Select(0));
        Assert.True(MilitaryIntervention.Background(64) > MilitaryIntervention.Background(32));
        Assert.True(MilitaryIntervention.Background(64) - MilitaryIntervention.Background(32) <
            MilitaryIntervention.Background(32) - MilitaryIntervention.Background(0));
        Assert.Equal(ordinary, Risk(order with { InterventionAttempts = new(date.AddYears(-18)) }));
        double Chance(bool group, double cohesion) =>
            MilitaryIntervention.Success(recent, new(), 28, .4, cohesion, 0, group);
        Assert.True(Chance(true, 90) < Chance(false, 90));
        Assert.True(Chance(true, 90) < Chance(true, 30));
        Assert.True(Chance(false, 90) > Chance(false, 30));
        var stored = MilitaryIntervention.Include(null, date, InterventionOrigin.Dissidents);
        Assert.Equal(stored, MilitaryIntervention.Include(stored, date, InterventionOrigin.Command));
        Assert.Equal(InterventionOrigin.Dissidents, JsonSerializer.Deserialize<InterventionHistory>(
            JsonSerializer.Serialize(stored)).Origin);
    }

    [Fact]
    public void MilitaryInterventionNetworksWeakenAfterAnAcceptedCivilianHandover()
    {
        var day = new DateOnly(2114, 8, 1);
        var last = day.AddYears(-4);
        var c = RegimeCountry("BRA").Institutions!.Government! with
        {
            LastCoup = last,
            Since = last.AddYears(1),
            Authority = Civil,
            Cooldown = 0,
            SecurityLoyalty = 68,
            ArmyLoyalty = 72,
            OfficerAmbition = 67,
            Resilience = 52
        };
        var handover = c with { Since = day };
        var raw = MilitaryIntervention.Legacy(handover, day, 10);
        Assert.InRange(raw, .599, .601);
        Assert.Equal(raw, MilitaryIntervention.Legacy(c with { Authority = Interim }, day, 10));
        Assert.Equal(raw, MilitaryIntervention.Legacy(c with { Authority = Junta }, day, 10));
        Assert.Equal(raw, MilitaryIntervention.Legacy(c with { SecurityLoyalty = 20 }, day, 10));
        Assert.Equal(raw, MilitaryIntervention.Legacy(c with { ArmyLoyalty = 20 }, day, 10));
        var stable = MilitaryIntervention.Legacy(c, day, 10);
        Assert.InRange(stable, .01, raw - .1);
        Assert.InRange(MilitaryIntervention.Legacy(c with { Since = day.AddMonths(-6) }, day, 10), stable, raw);
        Assert.Equal(0, MilitaryIntervention.Legacy(c, day.AddYears(3), 6));
        Assert.True(MilitaryIntervention.Legacy(c, day.AddYears(3), 10) > 0);
        Assert.Equal(0, MilitaryIntervention.Legacy(c, day.AddYears(7), 10));
        Assert.Equal(0, MilitaryIntervention.Legacy(c with { LastCoup = null }, day, 10));
        double Risk(RegimeState g) => MilitaryIntervention.Attempt(g, new(), day, 15, 0, 0, 1).Total;
        Assert.True(Risk(handover) > Risk(c));
        Assert.True(Risk(c) > Risk(c with { LastCoup = null }));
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
        Assert.Equal(Access(garrison), Access(garrison with { RestUntil = day }));
        Assert.Equal(remote, Access(garrison with { SuppressedUntil = day }));
        Assert.Equal(remote, Access(garrison with { DispersedUntil = day }));
        Assert.Equal(Access(garrison), Access(garrison with
        {
            SuppressedUntil = day.AddDays(-1),
            DispersedUntil = day.AddDays(-1)
        }));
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
