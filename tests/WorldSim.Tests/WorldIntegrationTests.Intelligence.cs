using System.Collections.Immutable;
using System.Text.Json;
using WorldSim.Core;
using WorldSim.Data;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void FieldIntelligenceUsesTheServiceAndReportsAvailableOnThisDay()
    {
        var date = new DateOnly(2000, 7, 1);
        IntelligenceReport report = new("B", "A", "Activity", date.AddDays(-16), date.AddDays(-14), 65, "A", null);
        var service = new IntelligenceService("A", 70, date,
        [
            report,
            report with { Confidence = 91, On = date.AddDays(-15) },
            report with { Confidence = 99, On = date.AddDays(1) },
            report with { Confidence = 80, Concerned = "C" },
            report with { Confidence = 78, Subject = "C" }
        ]);
        var small = new SecurityState([], [], Intelligence: [service]);
        var others = Enumerable.Range(0, 197).Select(i => service with { CountryId = $"ally-{i}", Reports = [] });
        var before = small with { Intelligence = [.. others, service] };
        var shared = service with { Reports = [.. service.Reports, report with { Concerned = "C", Confidence = 75, Treaty = "pact" }] };
        var after = before with { Intelligence = [shared, .. others] };

        Assert.Same(service, IntelligenceCalendar.Service(small, "A"));
        Assert.Equal(.65, FieldOperations.FieldIntelligence(IntelligenceCalendar.Service(before, "A"), "B", date));
        Assert.Equal(.75, FieldOperations.FieldIntelligence(IntelligenceCalendar.Service(after, "A"), "B", date));
        Assert.Same(service, IntelligenceCalendar.Service(before, "A"));
        Assert.Equal(.99, FieldOperations.FieldIntelligence(service, "B", date.AddDays(1)));
        Assert.Equal(0, FieldOperations.FieldIntelligence(IntelligenceCalendar.Service(after, "absent"), "B", date));
    }

    [Fact]
    public void IntelligenceIsDatedAndPersistsAcrossSnapshots()
    {
        var world = February.Value;
        var services = world.Security!.Intelligence!.Value;
        Assert.Equal(world.Countries.Length, services.Length);
        Assert.True(services.Select(s => s.Quality).Distinct().Count() > 10);
        Assert.Contains(services, s => s.Reports.Any(r => r.Source != s.CountryId));
        Assert.All(services, s =>
        {
            Assert.InRange(s.Quality, 0, 100);
            Assert.InRange(s.ReviewedOn, world.Date.AddDays(-7), world.Date);
            Assert.All(s.Reports, r =>
            {
                Assert.InRange(r.On, r.FirstOn, world.Date);
                Assert.InRange(r.Confidence, 0, 100);
                Assert.Equal(r.Source == s.CountryId, r.Treaty == null);
            });
        });
        var options = ScenarioLoader.JsonOptions;
        var json = JsonSerializer.Serialize(services, options);
        var copy = JsonSerializer.Deserialize<ImmutableArray<IntelligenceService>>(json, options);
        Assert.Equal(json, JsonSerializer.Serialize(copy, options));
        var legacy = new WorldEngine(Scenario).RestoreSecurity(world with { Security = world.Security with { Intelligence = null } });
        Assert.All(legacy.Security!.Intelligence!.Value, s => Assert.Empty(s.Reports));
    }

    [Fact]
    public void DirectAlliesShareOnceAndWarningsDoNotCreateWars()
    {
        var world = February.Value;
        var countries = world.Countries.Where(c => c.Id is "USA" or "AGO" or "FJI" or "CHN").ToDictionary(c => c.Id);
        var model = new IntelligenceCalendar(Scenario);
        var date = world.Date;
        DefensePact Pact(string name, params string[] members) => new(name, name, Scenario.Start, true, [.. members], 90, []);
        var pact = Pact("One", "USA", "AGO");
        var other = Pact("Two", "USA", "FJI");
        var security = new SecurityState([], [], DefensePacts: [pact, other, Pact("Duplicate", "USA", "AGO") with { Credibility = 60 }],
            DiplomaticRelations: ImmutableDictionary<string, BilateralScore>.Empty.Add("AGO+CHN", new(0, -89)));
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        IntelligenceService Service(SecurityState s, string id) => s.Intelligence!.Value.Single(i => i.CountryId == id);
        var result = model.Advance(security, countries, date, events);
        for (var n = 0; n < 30 && Service(result, "AGO").Reports.FirstOrDefault()?.PreparedOn == null; n++)
        {
            events.Clear();
            date = date.AddDays(1);
            result = model.Advance(security, countries, date, events);
        }
        var report = Assert.Single(Service(result, "AGO").Reports);
        Assert.Equal("USA", report.Source);
        Assert.Equal("One", report.Treaty);
        Assert.Equal(date, report.PreparedOn);
        Assert.Null(report.ConfirmedOn);
        Assert.Single(events);
        Assert.Empty(result.Disputes);
        Assert.Empty(Service(result, "FJI").Reports);
        Assert.Empty(Service(result, "CHN").Reports);
        Assert.Null(Assert.Single(Service(result, "USA").Reports).PreparedOn);
        var repeat = model.Advance(security with { DefensePacts = [.. security.DefensePacts!.Value.Reverse()] }, countries, date, null);
        Assert.Equal(report, Assert.Single(Service(repeat, "AGO").Reports));
        var dissolved = model.Advance(security with { DefensePacts = [pact with { DissolvedOn = date }, other] }, countries, date, null);
        Assert.DoesNotContain(Service(dissolved, "AGO").Reports, r => r.Source == "USA");
        var calm = model.Advance(result with { DiplomaticRelations = null }, countries, date.AddDays(21), null);
        Assert.Empty(Service(calm, "AGO").Reports);
    }

    [Fact]
    public void DiplomaticRuptureConfirmsOnlyPreviouslyDatedReportsImmediately()
    {
        var engine = new WorldEngine(Scenario);
        var world = February.Value;
        var date = world.Date;
        var prior = new IntelligenceReport("USA", "AGO", "warning", date.AddDays(-5), date.AddDays(-5), 71,
            "AGO", null, date.AddDays(-5));
        var refreshed = prior with { On = date };
        var sameDay = prior with { Source = "FJI", FirstOn = date, On = date, PreparedOn = null };
        var security = world.Security! with
        {
            Intelligence = [new("AGO", 65, date, [refreshed]), new("FJI", 50, date, [sameDay])]
        };
        var result = engine.Declare(world with { Security = security }, "USA", "AGO", null);
        var reports = result.Security!.Intelligence!.Value.SelectMany(s => s.Reports);
        Assert.Equal(refreshed with { ConfirmedOn = date }, Assert.Single(reports));
    }

    [Fact]
    public void SharingACampaignDoesNotEndIndependentHostilitiesBetweenTwoOfItsMembers()
    {
        var date = Scenario.Start.AddMonths(1);
        var ally = new WarPartner("BRA", "USA", "USA", date.AddDays(-4), "Joint declaration", true);
        var opponent = new WarPartner("AGO", "RUS", "RUS", date.AddDays(-3), "Joint declaration", true);
        var joint = new DisputeState("joint", "", "USA", "RUS", "", "", 0, 0,
            Scenario.Start, null, null, "", [], Partners: [ally, opponent]);
        var separate = new DisputeState("separate", "", "BRA", "USA", "", "", 0, 0,
            date.AddDays(-8), null, null, "", []);
        var dual = new WarOpposition(new([], [joint, separate]), date);
        Assert.True(dual.InMultipleWars("BRA"));
        Assert.False(dual.InMultipleWars("AGO"));
        Assert.Equal(separate.WarSince, dual.Since("USA", "BRA"));
        Assert.Equal(opponent.On, dual.Since("BRA", "AGO"));
        Assert.Equal(dual.Since("BRA", "AGO"), dual.Since("AGO", "BRA"));
        var peace = new WarOpposition(new([], [joint, separate with { PeaceOn = date }]), date);
        Assert.False(peace.InMultipleWars("BRA"));
        Assert.Null(peace.Since("USA", "BRA"));
        Assert.Equal(opponent.On, peace.Since("BRA", "AGO"));
    }

    [Fact]
    public void ACoalitionWarningIsConfirmedOnTheLaterEntryAndOnlyProtectsTheLocalFront()
    {
        var date = Scenario.Start.AddMonths(2);
        var joined = date.AddDays(-2);
        var region = Scenario.Countries.Single(c => c.Id == "AGO").Regions[0].Id;
        var warning = new IntelligenceReport("BRA", "AGO", "warning", date.AddDays(-5), date.AddDays(-5),
            85, "AGO", null, date.AddDays(-5));
        var battle = new BattleState("sector", region, "AGO", joined, 0, 1, 0, 0, [],
            LocalParties: new("BRA", "AGO"));
        var attacker = new WarPartner("BRA", "USA", "USA", date.AddDays(-10), "Joint declaration", true);
        var defender = new WarPartner("AGO", "RUS", "RUS", joined, "Joint declaration", true);
        var war = new DisputeState("war", "", "USA", "RUS", "", "", 0, 0, date.AddDays(-40), null, null, "",
            [battle], Partners: [attacker, defender]);
        var reported = new BattleDay(battle.Id, date, "Active", 0, 0, 1, null, "",
            Intensity: BattleIntensity.High, RegionId: region);
        var state = new SecurityState([], [war], [reported], Intelligence:
            [new("AGO", 80, date, [warning]), new("BRA", 80, date, [warning])]);
        var active = IntelligenceCalendar.OnDeclaration(state, date);
        Assert.Equal(joined, Assert.Single(active.Intelligence!.Value[0].Reports).ConfirmedOn);
        Assert.Empty(active.Intelligence.Value[1].Reports);
        var impacts = new ConflictImpacts(Scenario, [new(region, .4, .5, 15, "Test")]);
        double Care(SecurityState s) => Assert.Single(impacts.Accumulate(s, date, null,
            ImmutableArray.CreateBuilder<WorldEvent>(), s).CivilianImpacts!.Value).ProtectedCareDays;
        Assert.Equal(.25, Care(active));
        Assert.Equal(0, Care(active with
        {
            Disputes = [war with { Battles = [battle with { LocalParties = new("USA", "AGO") }] }]
        }));
        var before = IntelligenceCalendar.OnDeclaration(state, joined.AddDays(-1));
        Assert.Null(Assert.Single(before.Intelligence!.Value[0].Reports).ConfirmedOn);
        Assert.Single(before.Intelligence.Value[1].Reports);
        var left = active with { Disputes = [war with { Partners = [attacker with { LeftOn = date }, defender] }] };
        Assert.Empty(IntelligenceCalendar.OnDeclaration(left, date).Intelligence!.Value[0].Reports);
        Assert.Equal(0, Care(left));
    }

    [Fact]
    public void AdvanceNoticeProtectsCivilCareOnlyAfterPreparationAndForLimitedTime()
    {
        var world = February.Value;
        var date = world.Date;
        var countries = world.Countries.Where(c => c.Id is "USA" or "AGO").ToDictionary(c => c.Id);
        var model = new IntelligenceCalendar(Scenario);
        var region = Scenario.Countries.Single(c => c.Id == "AGO").Regions[0].Id;
        var warning = new IntelligenceReport("USA", "AGO", "warning", date.AddDays(-4), date.AddDays(-4), 75, "AGO", null, date.AddDays(-4));
        var dispute = new DisputeState("test", "Conflict", "USA", "AGO", "", "", -90, -90, date, null, null, "",
            [new("day", region, "AGO", date, 0, 0, 0, 0, [])]);
        var initial = new SecurityState([], [dispute], BattleUpdates: [new("day", date, "Active", 0, 0, 1, null, "",
            RegionId: region, Intensity: BattleIntensity.High)], Intelligence: [new("AGO", 60, date.AddDays(-4), [warning])]);
        var ready = model.Advance(initial, countries, date, null);
        var surprised = model.Advance(initial with { Intelligence = null }, countries, date, null);
        Assert.Empty(surprised.Intelligence!.Value.SelectMany(i => i.Reports));
        Assert.Equal(date, Assert.Single(ready.Intelligence!.Value.SelectMany(i => i.Reports)).ConfirmedOn);
        var impacts = new ConflictImpacts(Scenario, [new(region, .4, .5, 15, "Test")]);
        ConflictPressure Close(SecurityState security)
        {
            var events = ImmutableArray.CreateBuilder<WorldEvent>();
            var current = impacts.Accumulate(security, date, null, events, initial);
            var (end, effects) = impacts.Close(current, date, date.AddMonths(1), events);
            Assert.Equal(0, end.CivilianImpacts!.Value.Single().ProtectedCareDays);
            return effects![region];
        }
        var normal = Close(surprised);
        var protectedCare = Close(ready);
        Assert.True(normal.TreatmentLoss > 0);
        Assert.Equal(normal.TreatmentLoss * .75, protectedCare.TreatmentLoss, 9);
        var unrelated = dispute with
        {
            Id = "second",
            SideA = "BRA",
            Battles = [dispute.Battles[0] with { Id = "other" }]
        };
        var simultaneous = ready with { Disputes = [dispute, unrelated] };
        var other = ready.BattleUpdates[0] with { BattleId = "other" };
        Assert.Equal(normal.TreatmentLoss, Close(simultaneous with { BattleUpdates = [other] }).TreatmentLoss);
        Assert.Equal(normal.TreatmentLoss, Close(simultaneous with { BattleUpdates = [other, ready.BattleUpdates[0]] }).TreatmentLoss);
        Assert.Equal(normal.ProductionLoss, protectedCare.ProductionLoss);
        Assert.Equal(normal.ExtraCareDemand, protectedCare.ExtraCareDemand);
        var late = initial with { Intelligence = [new("AGO", 60, date, [warning with { PreparedOn = date, On = date }])] };
        Assert.Equal(normal, Close(model.Advance(late, countries, date, null)));
        var expired = model.Advance(ready, countries, date.AddDays(30), null);
        Assert.Empty(expired.Intelligence!.Value.SelectMany(i => i.Reports));
        var peace = model.Advance(ready with { Disputes = [dispute with { PeaceOn = date.AddDays(1) }] },
            countries, date.AddDays(1), null);
        Assert.Empty(peace.Intelligence!.Value.SelectMany(i => i.Reports));
    }

    [Fact]
    public void ActivityBriefsUseOnlyClosedNationalAccounts()
    {
        var world = February.Value;
        var model = new IntelligenceCalendar(Scenario);
        var countries = world.Countries.Where(c => c.Id is "USA" or "AGO").ToDictionary(c => c.Id);
        var date = world.Date.AddDays(1);
        var dispute = new DisputeState("test", "Conflict", "USA", "AGO", "", "", -90, -90, Scenario.Start, null, null, "", []);
        var force = world.Security!.Defense.Single(f => f.CountryId == "AGO");
        var state = new SecurityState([force with { Travel = new(new(1), new()) }], [dispute]);
        var none = model.Advance(state, countries, date, null);
        Assert.Empty(none.Intelligence!.Value.SelectMany(i => i.Reports));
        state = state with { Defense = [force with { Travel = new(new(), new(1)) }] };
        var current = model.Advance(state, countries, date, null);
        for (var i = 0; i < 12 && !current.Intelligence!.Value.Any(s => s.Reports.Length > 0); i++)
        {
            date = date.AddMonths(1);
            current = model.Advance(state, countries, date, null);
        }
        var brief = Assert.Single(current.Intelligence!.Value.SelectMany(s => s.Reports));
        Assert.Equal("activity", brief.Kind);
        Assert.Equal(date.AddMonths(-1).AddDays(-1), brief.ActivityMonth);
        Assert.Null(brief.ConfirmedOn);
        Assert.Equal(0, IntelligenceCalendar.CareContinuity(current, "USA", date, dispute.Id));
        var next = model.Advance(current with { Defense = [] }, countries, date.AddMonths(1), null);
        Assert.Empty(next.Intelligence!.Value.SelectMany(i => i.Reports));
    }
}
