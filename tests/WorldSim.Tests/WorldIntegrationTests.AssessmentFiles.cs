using System.Collections.Immutable;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Theory]
    [InlineData("FRA", "CAN")]
    [InlineData("CHN", "USA")]
    public void AssessmentFilesComparePublicAppropriationsInTheSameCurrency(string first, string second)
    {
        var a = Scenario.Countries.Single(c => c.Id == first).CurrencyId;
        var b = Scenario.Countries.Single(c => c.Id == second).CurrencyId;
        var calendar = new IntelligenceCalendar(Scenario);
        var domestic = new DefenseState(first, null, null, 100, 50);
        var foreign = new DefenseState(second, null, null, 5000, 50);
        CurrencyState[] rates = [new(a, .01, 1), new(b, .01, 100)];
        Assert.Equal([first, second], calendar.MajorBudgets([foreign, domestic], [.. rates]));
        var within = rates[1] with { UnitsPerDollar = 10 };
        Assert.Equal([second, first], calendar.MajorBudgets([foreign, domestic], [rates[0], within]));
        Assert.Equal([first, second], calendar.MajorBudgets([domestic, foreign with { ApprovedMonthlyBudget = 500 }], [rates[0], within]));
        Assert.Equal([first], calendar.MajorBudgets([domestic, foreign], [rates[0]]));
    }

    [Fact]
    public void AssessmentFilesAreBoundedDatedAndSpecificToAnObserver()
    {
        var world = February.Value;
        var services = world.Security!.Intelligence!.Value;
        var all = services.SelectMany(s => s.Assessments ?? []).ToArray();
        Assert.Contains(all, r => r.SharedBy != null);
        Assert.Contains(all.GroupBy(r => r.Subject), g => g.Select(r => r.Personnel).Distinct().Count() >= 3);
        Assert.All(services, service =>
        {
            var files = service.Assessments ?? [];
            Assert.InRange(files.Length, 0, IntelligenceCalendar.FileLimit);
            Assert.Equal(files.Length, files.DistinctBy(r => r.Subject).Count());
            Assert.All(files, file =>
            {
                Assert.NotEqual(service.CountryId, file.Subject);
                Assert.NotEqual(service.CountryId, file.SharedBy);
                Assert.NotEqual(file.Subject, file.SharedBy);
                Assert.InRange(file.On, Scenario.Start, world.Date);
                Assert.InRange(file.ConfidenceAt(world.Date), 1, 100);
                Assert.InRange(file.Readiness ?? 0, 0, 100);
                Assert.InRange(file.Stability ?? 0, 0, 100);
                Assert.True(file.Personnel is null or >= 0);
                Assert.Null(service.Assessment(file.Subject, file.On.AddDays(-1)));
                Assert.Null(service.Assessment(file.Subject, file.On.AddDays(180)));
                Assert.True(file.ConfidenceAt(file.On.AddDays(60)) < file.Confidence);
            });
        });
        Assert.Empty(services.Where(s => s.Quality == 0).SelectMany(s => s.Assessments ?? []));
    }

    [Fact]
    public void AssessmentFilesCombineIndependentReportsWithoutInventingConflictsOrZeros()
    {
        var date = February.Value.Date;
        var home = new CountryAssessment("b", date, 74, 12000, 50, null, "Claim disputed");
        var ally = new CountryAssessment("b", date, 80, 26000, 51, 72, "Routine", "c", SharedOn: date);
        var disputed = IntelligenceCalendar.Combine(home, ally);
        Assert.Equal("Claim disputed", disputed.Signal);
        Assert.True(disputed.Conflicting);
        Assert.Equal(home.Personnel, disputed.AlternatePersonnel);
        Assert.Null(disputed.AlternateReadiness);
        Assert.Null(disputed.AlternateStability);
        Assert.Equal(ally.Stability, disputed.Stability);
        Assert.True(disputed.Confidence < home.Confidence);
        Assert.True(disputed.Margin(date.AddDays(50)) > disputed.Margin(date));
        var consistent = IntelligenceCalendar.Combine(home, ally with { Personnel = 13000 });
        Assert.False(consistent.Conflicting);
        Assert.True(consistent.Confidence > ally.Confidence);
        Assert.Equal(13000, consistent.Personnel);
        Assert.Equal(ally, IntelligenceCalendar.Combine(null, ally));
        Assert.Equal(home, IntelligenceCalendar.Combine(home, null));
        Assert.Equal(0, IntelligenceCalendar.Combine(home with { Personnel = null }, ally with { Personnel = 0 }).Personnel);
    }

    [Fact]
    public void AssessmentFilesAreSharedOnlyWithinLiveDirectPactsAndDoNotMultiplyOnReplay()
    {
        var world = February.Value;
        var countries = world.Countries.Where(c => c.Id is "USA" or "AGO" or "FJI" or "CHN").ToDictionary(c => c.Id);
        var calendar = new IntelligenceCalendar(Scenario);
        var date = world.Date.AddDays(1);
        DefensePact Pact(string name, params string[] members) => new(name, name, Scenario.Start, true, [.. members], 95, []);
        var pact = Pact("One", "USA", "AGO");
        var bridge = Pact("Two", "USA", "FJI");
        var force = world.Security!.Defense.Single(f => f.CountryId == "CHN");
        var security = new SecurityState([force], [], DefensePacts: [pact, bridge]);
        var assessed = calendar.Advance(security, countries, date, null);
        CountryAssessment Read(SecurityState s, string id) => IntelligenceCalendar.Service(s, id)!.Assessment("CHN", date)!;
        Assert.Equal("USA", Read(assessed, "AGO").SharedBy);
        Assert.Equal("USA", Read(assessed, "FJI").SharedBy);
        Assert.NotEqual("AGO", Read(assessed, "FJI").SharedBy);
        var again = calendar.Advance(assessed, countries, date, null);
        Assert.Equal(Read(assessed, "AGO"), Read(again, "AGO"));
        var reverse = calendar.Advance(security with { DefensePacts = [bridge, pact] }, countries, date, null);
        Assert.Equal(Read(assessed, "USA"), Read(reverse, "USA"));
        var ended = calendar.Advance(security with { DefensePacts = [pact with { DissolvedOn = date }, bridge] }, countries, date, null);
        Assert.Null(Read(ended, "AGO").SharedBy);
        var missing = countries["AGO"] with { EconomyReport = null };
        var service = IntelligenceCalendar.Service(assessed, "USA")!;
        Assert.Null(calendar.Observe(service, missing, null, date, false, false, null, null));
        Assert.Null(calendar.Observe(service with { Quality = 0 }, missing, force, date, false, false, null, null));
        Assert.Null(calendar.Observe(service, countries["USA"], force, date, false, false, null, null));
    }

    [Theory]
    [InlineData("FRA", "ITA")]
    [InlineData("CAN", "USA")]
    public void AssessmentFilesDistortedClaimsHaveObservableConsequencesButNeverAlterActualForces(string observer, string subject)
    {
        var world = February.Value;
        var other = world.Countries.Single(c => c.Id == subject);
        var date = world.Date;
        var calendar = new IntelligenceCalendar(Scenario);
        var force = new DefenseState(subject, 100000, null, 50, 55);
        var service = new IntelligenceService(observer, 25, date, []);
        var campaign = new RegionalRivalry(subject, observer, null, 0, 0, 0, 0, 0, 0, 50, 3, false, false);
        var clean = calendar.Observe(service, other, force, date, false, false, null, null)!;
        var spurious = calendar.Observe(service, other, force, date, false, false, campaign, null)!;
        var exposed = calendar.Observe(service, other, force, date, false, false, campaign with { Exposed = true }, null)!;
        Assert.True(spurious.Readiness > clean.Readiness);
        Assert.True(spurious.Personnel > clean.Personnel);
        Assert.Equal(clean.Personnel, exposed.Personnel);
        Assert.Equal(clean.Readiness, exposed.Readiness);
        Assert.Equal("Interference exposed", exposed.Signal);
        Assert.True(exposed.Confidence < clean.Confidence);
        var home = force with { CountryId = observer };
        var calm = WarStrategyCalendar.Feasibility(home, force, true, 0, 0, report: clean);
        var inflated = WarStrategyCalendar.Feasibility(home, force, true, 0, 0, report: spurious);
        Assert.True(calm > inflated);
        Assert.Equal(calm, WarStrategyCalendar.Feasibility(home, force with { Readiness = 8 }, true, 0, 0, report: clean));
        Assert.Equal(55, force.Readiness);
        Assert.Equal(100000, force.ActivePersonnel);
        Assert.Equal(clean, calendar.Observe(service, other, force, date, false, false, null, null));
    }

    [Fact]
    public void AssessmentFilesDetermineResponsesWithoutReadingTheIssuersPrivateOdds()
    {
        var world = February.Value;
        var date = world.Date;
        var a = Delegation("USA");
        var b = Delegation("CAN") with { GovernmentSupport = 40, Progress = null };
        var request = new DiplomaticDemand(a.Id, b.Id, "Stand down", date, "Pending", .6, .99) { Bluff = true };
        var force = new DefenseState(b.Id, 100000, null, 50, 50);
        var forces = new Dictionary<string, DefenseState> { [b.Id] = force, [a.Id] = force with { CountryId = a.Id } };
        DiplomaticDemand Answer(double odds, string signal, bool bluff = true, double draw = .6)
        {
            var demand = request with { PerceivedOdds = odds, Bluff = bluff };
            var dispute = new DisputeState("w", "conflict", a.Id, b.Id, "", "", 0, 0, null, null, null, "", [])
            {
                Politics = new ConflictPolitics("", 80, 4, "", "", [], []) { Demand = demand }
            };
            var service = new IntelligenceService(b.Id, 70, date, [])
            {
                Assessments = [new(a.Id, date, 90, 100000, 50, 70, signal)]
            };
            return StrategicDiplomacy.Negotiate(dispute, a, b, forces, new([], [], Intelligence: [service]), date, 80, draw)!;
        }
        Assert.Equal("Accepted", Answer(.05, "Official statement").Status);
        Assert.Equal("Accepted", Answer(.99, "Official statement").Status);
        Assert.Equal("Refused", Answer(.99, "Claim disputed").Status);
        Assert.True(Answer(.99, "Claim disputed").Challenged);
        Assert.Equal(Answer(.1, "Official statement", false, .49).Status, Answer(.9, "Official statement", true, .49).Status);
    }

    [Theory]
    [InlineData("FRA", "ITA")]
    [InlineData("CAN", "USA")]
    public void AssessmentFilesBlindSpotsCannotReadHiddenPersonnelOrCombatReadiness(string observer, string subject)
    {
        var date = February.Value.Date;
        var force = new DefenseState(observer, 100000, null, 50, 55);
        var service = new IntelligenceService(observer, 70, date, []);
        var forces = new Dictionary<string, DefenseState> { [observer] = force, [subject] = force with { CountryId = subject } };
        var strategy = new WarStrategyCalendar(Scenario);
        double View(IntelligenceService source) => strategy.Assessment(observer, subject, true,
            new([], [], Intelligence: [source]), forces, date);
        var initial = View(service);
        Assert.InRange(initial, .01, 99.99);
        forces[subject] = forces[subject] with { ActivePersonnel = 800000, Readiness = 99 };
        Assert.Equal(initial, View(service));
        var report = new CountryAssessment(subject, date, 80, 12000, 25, 50, "Routine");
        Assert.Equal(initial, View(service with { Assessments = [report with { On = date.AddDays(-185) }] }));
        Assert.Equal(initial, View(service with { Assessments = [report with { SharedOn = date.AddDays(1) }] }));
        Assert.NotEqual(initial, View(service with { Assessments = [report] }));
        Assert.Equal(initial, View(service with { Assessments = [report], ReviewedOn = date.AddDays(1) }));
    }

    [Fact]
    public void AssessmentFilesBluffMayBeExposedOrBelievedAndCannotBeRerolled()
    {
        var world = February.Value;
        var date = world.Date;
        var service = new IntelligenceService("CAN", 60, date, []);
        var country = Delegation("USA");
        var force = new DefenseState(country.Id, 100000, null, 50, 50);
        var demand = new DiplomaticDemand(country.Id, service.CountryId, "Stand down", date.AddMonths(2),
            "Pending", .6, .3)
        { Bluff = true };
        var seen = false;
        var fooled = false;
        for (var seed = 0; seed < 30 && !(seen && fooled); seed++)
        {
            var calendar = new IntelligenceCalendar(Scenario with { EventSeed = seed });
            CountryAssessment Read(bool bluff) => calendar.Observe(service, country, force, date, false, false,
                null, demand with { Bluff = bluff })!;
            var normal = Read(false);
            var claim = Read(true);
            Assert.Equal(claim, Read(true));
            if (claim.Signal == "Claim disputed")
            {
                Assert.Equal(normal.Personnel, claim.Personnel);
                seen = true;
            }
            else
            {
                Assert.Equal("Official statement", claim.Signal);
                Assert.True(claim.Personnel > normal.Personnel && claim.Readiness > normal.Readiness);
                fooled = true;
            }
        }
        Assert.True(seen && fooled);
    }
}
