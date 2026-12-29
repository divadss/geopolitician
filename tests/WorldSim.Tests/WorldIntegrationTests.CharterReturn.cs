using System.Text.Json;
using WorldSim.Core;
using WorldSim.Simulation;
using static WorldSim.Core.RegimeState;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Theory]
    [InlineData("CZE")]
    [InlineData("LSO")]
    public void CharterReturnRequiresAnUnexpiredCertifiedSettlementAndAWorkingElectorate(string id)
    {
        var c = CertifiedChamber(id);
        var definition = Scenario.Countries.Single(d => d.Id == id);
        var order = c.Institutions!.Government! with { Level = Electoral };
        var on = c.Assembly!.Election.AddMonths(1);
        Assert.Null(CharterReturn.Suspend(definition, c with { ElectionCycle = null }, order, on));
        Assert.Null(CharterReturn.Suspend(definition, c, order with { Level = Closed }, on));
        Assert.Null(CharterReturn.Suspend(definition, c, order with { Authority = Junta }, on));
        var interrupted = Assert.IsType<InterruptedCharter>(CharterReturn.Suspend(definition, c, order, on));
        Assert.Equal(c.ElectionCycle!.TermYears, interrupted.Elections.TermYears);
        Assert.Equal(c.Assembly.OrdinarySize(null), interrupted.Elections.Ballot.Seats);
        Assert.Equal(c.Politics!.System.Method, interrupted.Elections.Ballot.Method);
        var g = order with
        {
            Interrupted = interrupted,
            LastCoup = on,
            Authority = Junta,
            FormerLevel = order.Level,
            Level = Closed,
            Since = on,
            Reviewed = on.AddMonths(7),
            EmergencyMonths = 7,
            CalmMonths = 6,
            StrikeMonths = 0,
            RivalControl = 0
        };
        var loaded = JsonSerializer.Deserialize<RegimeState>(JsonSerializer.Serialize(g))!;
        Assert.Equal(interrupted, loaded.Interrupted);
        Assert.True(CharterReturn.Ready(c, loaded, loaded.Reviewed, true));
        Assert.False(CharterReturn.Ready(c, loaded, loaded.Reviewed, false));
        Assert.False(CharterReturn.Ready(c, g with { LastCoup = g.Reviewed }, g.Reviewed, true));
        Assert.False(CharterReturn.Ready(c, g with { StrikeMonths = 2 }, g.Reviewed, true));
        Assert.False(CharterReturn.Ready(c with { Society = c.Society! with { Administration = 24 } }, g, g.Reviewed, true));
        Assert.False(CharterReturn.Ready(c with { Politics = c.Politics with { Regions = [] } }, g, g.Reviewed, true));
        Assert.False(CharterReturn.Valid(g, interrupted.Expires));
    }

    [Theory]
    [InlineData("CZE")]
    [InlineData("LSO")]
    public void CharterReturnCountsTheCivilianVoteAndSchedulesFreshElections(string id)
    {
        var c = CertifiedChamber(id);
        var definition = Scenario.Countries.Single(d => d.Id == id);
        var old = c.Institutions!.Government! with { Level = Electoral, ElectoralBias = 2 };
        var start = c.Assembly!.Election.AddMonths(1);
        var interrupted = Assert.IsType<InterruptedCharter>(CharterReturn.Suspend(definition, c, old, start));
        var on = start.AddYears(1);
        var junta = old with
        {
            Interrupted = interrupted,
            FormerLevel = old.Level,
            Authority = Junta,
            Level = Closed,
            LastCoup = start,
            Since = start,
            Reviewed = on.AddMonths(-1),
            EmergencyMonths = 11,
            Cooldown = 0,
            CalmMonths = 7,
            RivalControl = 0,
            StrikeMonths = 0,
            Organization = 80,
            Resilience = 75,
            NewConstitution = true,
            Elections = null,
            Protest = 10,
            PartyTerms = 0,
            ElectoralBias = 24
        };
        var held = WithOrder(c, junta) with
        {
            Assembly = null,
            NextElection = DateOnly.MaxValue,
            ElectionCycle = null,
            ExecutiveCycle = null,
            GovernmentSupport = 75,
            Politics = c.Politics! with
            {
                Power = c.Politics.Power with { ReformPressure = 95 },
                Regions = [.. c.Politics.Regions.Select(r => r with { Turnout = 85 })]
            }
        };
        var seed = Enumerable.Range(1, 20000).First(s =>
            RandomEventCalendar.Sample(s, on, "constitution/barracks", id) < .005);
        var civil = ReviewOrder(held, new(Army: false), seed);
        var after = civil.Institutions!.Government!;
        Assert.False(after.Suspended);
        Assert.Equal(Restricted, after.Level);
        Assert.Equal(0, after.PartyTerms);
        Assert.True(after.LastRatification!.Passed);
        Assert.Equal(interrupted.Elections.Ballot, after.Elections!.Ballot);
        Assert.Equal(old.ElectoralBias, after.ElectoralBias);
        Assert.Null(after.Interrupted);
        Assert.Null(civil.Assembly);
        Assert.InRange(civil.NextElection, on.AddDays(1), on.AddMonths(6));
        Assert.False(RegimeCalendar.ContestedMandate(civil, after, on));

        var rejected = ReviewOrder(held with
        {
            Politics = held.Politics with
            {
                Regions = [.. held.Politics.Regions.Select(r => r with { Turnout = 0 })]
            }
        }, new(Army: false), seed);
        var interim = rejected.Institutions!.Government!;
        Assert.False(interim.LastRatification!.Passed);
        Assert.Null(interim.Interrupted);
        Assert.Equal(Interim, interim.Authority);
        Assert.Equal(Closed, interim.Level);
        Assert.Equal(DateOnly.MaxValue, rejected.NextElection);
    }
}
