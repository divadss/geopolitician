using System.Text.Json;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed class CampaignDirectiveTests
{
    private static readonly DateOnly Day = new(2000, 1, 1);
    private static readonly DisputeState War = new("w", "War", "A", "B", "X", "Y", 0, 0,
        Day, null, null, "Open", [], Initiator: "A");
    private static WarMandate With(CampaignDirective d) => new("A", "A", Day, new(1000, 100, 100, 100, null, 0, 0),
        1, null, new("Territorial control", "X", 70, 0), new("Reduce threat", null, 40, 0), 60)
        { Limits = new("general", 100, 0, 0, "defend") { Directive = d } };

    private static WarMandate Close(WarMandate m, int day, DisputeState? dispute = null)
    {
        var war = dispute ?? War;
        var report = StaffReports.CloseMember(war, m, Day.AddDays(day));
        return m with { Briefing = report, Review = CampaignObservations.Close(war, m, report, null) };
    }

    [Theory]
    [InlineData(91)]
    [InlineData(183)]
    [InlineData(274)]
    public void ExpiryIsMeasuredFromIssueAndNeverSignsPeace(int days)
    {
        var m = With(new() { DelegatedDays = days, First = new("progress", 85, "talks") }) with
        { Issued = Day.AddDays(10) };
        m = Close(m, days + 9);
        Assert.Equal("normal", m.Review!.Current.Action);
        m = Close(m, days + 10);
        Assert.Equal("expired", m.Review!.Current.Reason);
        Assert.Equal("defend", m.Review.Current.Action);
        Assert.False(m.OpenToPeace);
        Assert.Equal(m.Limits, JsonSerializer.Deserialize<CampaignLimits>(JsonSerializer.Serialize(m.Limits)));
    }

    [Fact]
    public void OrderedRulesHoldThroughBriefRecoveryButYieldToTheReportedLossCeiling()
    {
        var m = With(new()
        {
            First = new("support", 50, "recover", "duration", 2, ResumeDays: 2),
            Second = new("progress", 95, "contain", "exhaustion", 65, Either: true)
        }) with { Support = 40, Exhaustion = 70 };
        m = Close(m, 1);
        Assert.Equal("second", m.Review!.Current.Reason);
        m = Close(m, 2);
        Assert.Equal("first", m.Review!.Current.Reason);
        m = Close(m with { Support = 60 }, 3);
        Assert.Equal("recover", m.Review!.Current.Action);
        m = Close(m, 4);
        Assert.Equal("recover", m.Review!.Current.Action);
        m = Close(m with { Killed = 160 }, 5);
        Assert.Equal("contain", m.Review!.Current.Action);
        Assert.Equal(0, m.Review.Current.Losses);
        m = Close(m, 6);
        Assert.Equal("ceiling", m.Review!.Current.Reason);
        Assert.Equal("defend", m.Review.Current.Action);
    }

    [Fact]
    public void AuditBoundariesAndMissingMeasurementsDoNotCreateOrders()
    {
        var d = new CampaignDirective { First = new("supply", 5, "defend"), Boundary = "targets" };
        Assert.True(d.Valid());
        Assert.False((d with { Second = new("losses", -1, "defend") }).Valid());
        Assert.False((d with { Home = 101 }).Valid());
        Assert.False((d with { First = new("cost", 1, "sign") }).Valid());
        Assert.False((d with { First = new("duration", 3, "talks", "unknown", 2) }).Valid());
        var m = Close(With(d), 2);
        Assert.Equal("normal", m.Review!.Current.Action);
        Assert.True(CampaignPolicy.Outside(m, "Y"));
        Assert.False(CampaignPolicy.Outside(m, "X"));
    }

    [Fact]
    public void AlreadyDispatchedAndTransportedUnitsShareOneNationalCeiling()
    {
        var member = With(new() { Home = 65, Overseas = 40 });
        var h = new ConflictHistory(Day, Day, "Fighting", 1, 1, 1, 1, 40, 40, 20, [], [])
            { Strategy = new(Day, [member], []) };
        var war = War with { Chronicle = h };
        var state = new SecurityState([], [war]);
        var groups = new ArmyFormation[] {
            new("land", "X", MilitaryBranch.Land, 90, Mission: new("w", "Y", false)),
            new("sea", "Y", MilitaryBranch.Land, 130, Mission: new("w", "Y", false)),
            new("air", "X", MilitaryBranch.Land, 80, Mission: new("w", "X", false, new("airport", "H", 0, 0, 3)))
        };
        var owners = new Dictionary<string, string> { ["X"] = "A", ["Y"] = "B" };
        int Room(SecurityState s) => CampaignPolicy.AbroadRoom(s, new("A", 1000, 100, 10, 70), groups, owners);
        Assert.Equal(50, Room(state));
        Assert.Equal(int.MaxValue, Room(state with { Disputes = [war with { PeaceOn = Day.AddDays(10) }] }));
    }

    [Fact]
    public void HistoryIsBoundedAndReportsNeverExposePendingCasualties()
    {
        var m = With(new() { First = new("support", 45, "recover", ResumeDays: 1) });
        for (var i = 0; i < 1400; i++)
            m = Close(m with { Support = i % 4 == 0 ? 30 : 60, Killed = i }, i);
        Assert.Equal(36, m.Review!.History.Length);
        Assert.Equal(32, m.Review.Decisions.Length);
        Assert.True(m.Review.Current.Losses < m.Killed);
        var settled = Close(m, 1400, War with { PeaceOn = Day.AddDays(1400) });
        Assert.Equal(m.Killed, settled.Review!.Current.Losses);
    }
}
