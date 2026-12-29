using System.Text.Json;
using WorldSim.Cli;
using WorldSim.Core;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void CivilMandateAuditFirstCloseReconcilesGovernmentAndInterventionMonths()
    {
        var world = February.Value;
        var ledger = new InstitutionAudit();
        ledger.Day(world with { Date = world.Date.AddDays(-1) }, world with { Events = [] });
        var report = JsonSerializer.SerializeToElement(ledger.Report(world));
        var active = world.Countries.Count(country => country.Institutions is { HasState: true, Government: not null });
        var months = report.GetProperty("interventionYear").GetProperty("months");
        Assert.Equal(active, report.GetProperty("exposures").GetProperty("total").GetInt32());
        Assert.Equal(active, months.EnumerateObject().Count());
        Assert.All(months.EnumerateObject(), entry => Assert.Equal(2, entry.Value.GetInt32()));
    }

    [Fact]
    public void CivilMandateAuditMatchesOnlyTheObservedMonthsOfEachYear()
    {
        var panel = new InterventionPanel();
        panel.Observe("X", new(2000, 2, 1), true, false);
        panel.Observe("X", new(2000, 12, 1), true, true);
        Assert.Throws<InvalidDataException>(() => panel.Observe("X", new(2000, 12, 1), false, false));
        Assert.Throws<InvalidDataException>(() => panel.Observe("Y", new(2000, 12, 1), false, true));
        var first = panel.Report();
        panel.Observe("Y", new(2001, 1, 1), false, false);
        Assert.Throws<InvalidDataException>(() => panel.Observe("Y", new(2000, 3, 1), false, false));
        var start = JsonSerializer.SerializeToElement(first);
        Assert.Equal(2050, start.GetProperty("months").GetProperty("X").GetInt32());
        Assert.Equal(2, start.GetProperty("attempts").GetProperty("X").GetInt32());
        Assert.Equal(1, start.GetProperty("transfers").GetProperty("X").GetInt32());
        var next = JsonSerializer.SerializeToElement(panel.Report());
        Assert.Equal(2001, next.GetProperty("year").GetInt32());
        Assert.Equal(1, next.GetProperty("months").GetProperty("Y").GetInt32());
        Assert.False(next.GetProperty("months").TryGetProperty("X", out _));
        Assert.Empty(next.GetProperty("attempts").EnumerateObject());
        Assert.Empty(next.GetProperty("transfers").EnumerateObject());
    }

    [Fact]
    public void CivilMandateAuditSeparatesExclusionsFromGainsAndTiedLeaders()
    {
        var c = RegimeCountry("CZE");
        var office = c.Institutions!.Government!;
        var p = c.Politics!;
        var a = p.Parties[0] with { Support = 20, Official = 40, Admitted = true };
        var b = p.Parties[1] with { Support = 30, Official = 60, Admitted = true };
        var banned = p.Parties[2] with { Support = 50, Official = 0, Admitted = false };
        CountryState Contest(double first) => c with
        {
            Politics = p with { Parties = [a with { Official = first }, b with { Official = 100 - first }, banned] }
        };
        var audit = new CivilMandateAudit();
        var poll = p.AsOf.AddDays(1);
        audit.BeforeBallot(Contest(60), poll);
        audit.BeforeBallot(WithOrder(Contest(60), office with { SuppressedParty = a.Id }), poll);
        audit.BeforeBallot(null, poll);
        audit.Observe(Contest(40), office);
        audit.Observe(Contest(50), office);
        audit.Observe(Contest(60), office);
        audit.Observe(c with { Politics = p with { Parties = [a, banned] } }, office);
        var report = JsonSerializer.SerializeToElement(audit.Report());
        var elections = report.GetProperty("atElection");
        Assert.Equal(2, elections.GetProperty("outsideContest").GetInt32());
        var votes = elections.GetProperty("competitive");
        Assert.Equal(1, votes.GetProperty("contests").GetInt32());
        Assert.Equal(1, votes.GetProperty("changed").GetInt32());
        Assert.Equal(20, votes.GetProperty("mean").GetDouble(), 7);
        Assert.Equal(1, report.GetProperty("outsideContest").GetInt32());
        var count = report.GetProperty("competitive");
        Assert.Equal(3, count.GetProperty("months").GetInt32());
        Assert.Equal(1, count.GetProperty("changed").GetInt32());
        Assert.Equal(2, count.GetProperty("aboveFive").GetInt32());
        Assert.Equal(10, count.GetProperty("mean").GetDouble(), 7);
        Assert.Equal(20, count.GetProperty("max").GetDouble(), 7);
        Assert.Equal(JsonValueKind.Null, report.GetProperty("restricted").GetProperty("mean").ValueKind);
    }

    [Theory]
    [InlineData("CZE")]
    [InlineData("POL")]
    public void CivilMandateAuditDistinguishesCapacityBarriersWithoutDoubleCounting(string id)
    {
        var c = RegimeCountry(id);
        var interim = c.Institutions!.Government! with
        {
            Authority = RegimeState.Interim,
            Cooldown = 0,
            EmergencyMonths = 12,
            CalmMonths = 5,
            StrikeMonths = 0,
            RivalControl = 0,
            TransitionTerm = null
        };
        var weak = c with { Society = c.Society! with { Administration = CivilSettlement.Capacity - 1 } };
        var clear = c with { Society = c.Society! with { Administration = CivilSettlement.Capacity } };
        var audit = new CivilMandateAudit();
        audit.Observe(weak, interim with { RivalControl = 65 });
        audit.Observe(weak, interim);
        audit.Observe(clear with { Politics = null }, interim);
        audit.Observe(weak, interim with { Authority = RegimeState.Junta });
        audit.Observe(clear, interim);
        Assert.Null(CivilSettlement.Barrier(clear, interim));
        var report = JsonSerializer.SerializeToElement(audit.Report());
        var phases = report.GetProperty("suspended");
        Assert.Equal(3, phases.GetProperty("capacity").GetInt32());
        Assert.Equal(1, phases.GetProperty("junta").GetInt32());
        Assert.Equal(1, phases.GetProperty("publicVote").GetInt32());
        var details = report.GetProperty("capacityBarriers");
        Assert.Equal(1, details.GetProperty("territory").GetInt32());
        Assert.Equal(1, details.GetProperty("administration").GetInt32());
        Assert.Equal(1, details.GetProperty("electorate").GetInt32());
    }

    [Fact]
    public void CivilMandateAuditCountsEverySuspendedMonthAndEachMatureRevolutionOnce()
    {
        var c = RegimeCountry("CZE");
        var office = c.Institutions!.Government! with
        {
            Authority = RegimeState.Interim,
            Cooldown = 0,
            EmergencyMonths = 12,
            CalmMonths = 5,
            Protest = 10
        };
        var audit = new CivilMandateAudit();
        audit.Observe(c, office);
        audit.Observe(c, office with { CalmMonths = 0, Protest = 65 });
        audit.Observe(c, office with { Authority = RegimeState.Junta });
        audit.Observe(c with { Assembly = null }, office);
        audit.ThreeYears(office);
        audit.ThreeYears(c.Institutions.Government!);
        var report = JsonSerializer.SerializeToElement(audit.Report());
        var buckets = report.GetProperty("suspended");
        Assert.Equal(4, buckets.EnumerateObject().Sum(n => n.Value.GetInt32()));
        Assert.Equal(1, buckets.GetProperty("junta").GetInt32());
        Assert.Equal(1, buckets.GetProperty("protests").GetInt32());
        Assert.Equal(1, buckets.GetProperty("publicVote").GetInt32());
        Assert.Equal(1, buckets.GetProperty("noDelegates").GetInt32());
        var pending = Assert.Single(report.GetProperty("afterRevolution").EnumerateObject());
        Assert.Equal(RegimeState.Interim, pending.Name);
        Assert.Equal(1, pending.Value.GetInt32());
    }

    [Fact]
    public void AuthorityPeriodsAverageTheMiddlePairAndKeepUnfinishedMandatesOutOfTheMedian()
    {
        var terms = new AuthorityPeriods();
        for (var month = 1; month <= 12; month++)
        {
            terms.Observe("A", month < 10 ? RegimeState.Junta : RegimeState.Interim);
            terms.Observe("B", RegimeState.Junta);
            terms.Observe("C", RegimeState.Interim);
            terms.CloseMonth(new HashSet<string> { "A", "B", "C" });
        }
        Assert.Equal(3, terms.Unfinished);
        terms.Observe("B", null);
        terms.CloseMonth(new HashSet<string> { "A", "B" });
        Assert.Equal(1, terms.Lost);
        Assert.Equal(1, terms.Unfinished);
        var report = JsonSerializer.SerializeToElement(terms.Report());
        var completed = report.GetProperty(RegimeState.Junta);
        Assert.Equal(2, completed.GetProperty("n").GetInt32());
        Assert.Equal(10.5, completed.GetProperty("medianMonths").GetDouble());
        Assert.False(report.TryGetProperty(RegimeState.Interim, out _));

        terms.Observe("C", RegimeState.Interim);
        terms.Observe("C", null);
        var update = JsonSerializer.SerializeToElement(terms.Report());
        Assert.Equal(1, update.GetProperty(RegimeState.Interim).GetProperty("medianMonths").GetDouble());
        Assert.Equal(1, terms.Lost);
    }

    [Fact]
    public void DomainAuditClosesDatedPoliticalEventsInTheirCalendarYearAcrossACheckpoint()
    {
        var world = February.Value;
        var january = new DateOnly(2002, 1, 1);
        var c = RegimeCountry("CZE");
        var d = RegimeCountry("BRA");
        var order = d.Institutions!.Government!;
        WorldState Day(DateOnly on) => world with
        {
            Date = on,
            Countries =
            [
                WithOrder(c, c.Institutions!.Government! with { LastCoup = january }),
                WithOrder(d, order with
                {
                    History =
                    [
                        new(january.AddMonths(-1), "Coup attempt defeated", order.Level, order.Form, order.Authority),
                        new(january, "Coup attempt defeated", order.Level, order.Form, order.Authority)
                    ]
                })
            ],
            Events = [new("id", "general_election", on, c.Id, null, "", "", null)]
        };
        var first = Day(january);
        var audit = new DomainAudit(world.Security!, Scenario.Start);
        audit.Day(Day(january.AddDays(-1)));
        audit.Day(first);
        var prior = audit.CloseYear(first);
        Assert.Equal(1, prior[c.Id]["elections"]);
        Assert.False(prior[c.Id].ContainsKey("coups"));
        var resumed = new DomainAudit(first.Security!, Scenario.Start);
        resumed.OpenYear(first);
        foreach (var panel in new[] { audit, resumed })
        {
            panel.Day(Day(january.AddDays(1)));
            var current = panel.CloseYear(Day(january.AddYears(1)));
            Assert.Equal(1, current[c.Id]["coups"]);
            Assert.Equal(1, current[d.Id]["failedCoups"]);
            Assert.Equal(2, current[c.Id]["elections"]);
            var following = panel.CloseYear(Day(january.AddYears(2)));
            Assert.False(following[c.Id].ContainsKey("coups"));
            Assert.False(following.ContainsKey(d.Id));
        }
    }

    [Theory]
    [InlineData("CZE")]
    [InlineData("LSO")]
    public void CabinetLedgerPairsRegularLeadershipWithoutDisclosureOrCaretakerTurnover(string id)
    {
        var world = February.Value;
        var ledger = new CabinetLedger();
        var c = world.Countries.Single(x => x.Id == id);
        var poll = new DateOnly(2054, 10, 12);
        var house = new AssemblyState(poll, new Dictionary<string, int>
        {
            ["major"] = 43,
            ["other"] = 44,
            ["ally"] = 13
        }, ["major", "ally"]);
        JsonElement Close(int year, AssemblyState chamber, bool suspended = false, int month = 12)
        {
            var order = c.Institutions!.Government!;
            ledger.Observe(world with
            {
                Date = new(year, month, month == 12 ? 31 : 1),
                Countries = [c with
                {
                    Assembly = chamber,
                    Institutions = c.Institutions with
                    {
                        Government = suspended ? order with { Authority = RegimeState.Junta } : order
                    }
                }],
                Events = []
            });
            return JsonSerializer.SerializeToElement(ledger.Report()).GetProperty("leaderChanges");
        }

        Assert.Empty(Close(2054, house).EnumerateObject());
        Assert.False(Close(2055, house with { Cabinet = ["major"] }).GetProperty(id).GetBoolean());
        var transfer = house with { Cabinet = ["other", "ally"] };
        Assert.False(Close(2056, transfer with { Caretaker = true }).GetProperty(id).GetBoolean());
        Close(2057, transfer, month: 8);
        var changed = Close(2057, house with { Caretaker = true });
        Assert.True(changed.GetProperty(id).GetBoolean());
        Assert.DoesNotContain("other", changed.GetRawText());
        Assert.False(Close(2058, house with { Provisional = true }).GetProperty(id).GetBoolean());
        Assert.Empty(Close(2059, house, suspended: true).EnumerateObject());
        Assert.Empty(Close(2060, house).EnumerateObject());
        Assert.True(Close(2061, transfer).GetProperty(id).GetBoolean());
    }

    [Fact]
    public void CabinetLedgerCountsPartnersButNotExternalSupportAndWaitsForFinalResults()
    {
        var world = February.Value;
        var ledger = new CabinetLedger();
        var c = world.Countries.Single(x => x.Id == "CZE");
        var date = new DateOnly(2054, 12, 12);
        var house = new AssemblyState(date, new Dictionary<string, int>
        {
            ["A"] = 20,
            ["B"] = 29,
            ["C"] = 12,
            ["D"] = 39
        }, ["A", "B"], Confidence: new(["C"], "Confidence and supply"));
        void Close(AssemblyState chamber, DateOnly on, params (string Type, string Title)[] events) =>
            ledger.Observe(world with
            {
                Date = on,
                Countries = [c with { Assembly = chamber }],
                Events = [.. events.Select(e => new WorldEvent(e.Type, e.Type, on, c.Id, null, e.Title, "", null))]
            });
        int CountPolls() => JsonSerializer.SerializeToElement(ledger.Report()).GetProperty("polls").GetArrayLength();
        Close(house with { Provisional = true }, date.AddDays(-12), ("general_election", ""));
        Assert.Equal(0, CountPolls());
        Close(house, date, ("general_election", ""));
        Assert.Equal(1, CountPolls());
        Assert.Empty(ledger.Appointments);
        Close(house, date.AddDays(20));
        Assert.Equal(0, CountPolls());
        Close(house, date.AddDays(30), ("cabinet_formed", ""), ("political_change", "National unity"));
        var entry = Assert.Single(ledger.Appointments);
        Assert.Equal(new CabinetLedger.Term(c.Id, date, date.AddDays(30), 2, 49, 100, false), entry);
        Close(house with { Cabinet = ["A"] }, date.AddDays(60), ("political_change", "Coalition exit"));
        Assert.Equal(20, ledger.Appointments[1].Seats);
        Close(house with { Cabinet = [], Caretaker = true, Confidence = null }, date.AddDays(90), ("cabinet_formed", ""));
        Assert.True(ledger.Appointments[2].Caretaker);
        Close(house, date.AddYears(1).AddDays(20));
        Assert.Empty(ledger.Appointments);
    }
}
