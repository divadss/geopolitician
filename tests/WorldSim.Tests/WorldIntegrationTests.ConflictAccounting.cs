using System.Collections.Immutable;
using System.Text.Json;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void LocalTruceDoesNotAddAWarWidePauseWhileOtherBattlesContinue()
    {
        var world = February.Value;
        var date = world.Date.AddDays(1);
        var h = new ConflictHistory(Scenario.Start, world.Date, "Open conflict", 25, 30, 2, 0, 10, 10, 15, [], []);
        var primary = new BattleState("main", "KW-JA", "KWT", Scenario.Start, 0, 20, 0, 0, [0]);
        var regional = new BattleState("local", "PK-PB", "PAK", Scenario.Start, 0, 10, 0, 0, [0],
            CeasefireUntil: date.AddDays(14), LocalParties: new("IND", "PAK"));
        var war = new DisputeState("war", "", "IRQ", "KWT", "", "", 0, 0, Scenario.Start,
            null, null, "", [primary, regional], Initiator: "IRQ", Chronicle: h, Partners: [
                new("IND", "IRQ", "IRQ", Scenario.Start, "Agreement", true),
                new("PAK", "KWT", "KWT", Scenario.Start, "Agreement", true)]);
        var report = new BattleDay(primary.Id, date, "Active", 0, 0, 21, null, "",
            Calculation: new(0, 0, 0, 0, 0, 0, 0, 0), Intensity: BattleIntensity.Medium,
            Participation: [new("IRQ", ConflictSide.A, .1, 50, 50), new("KWT", ConflictSide.B, .1, 50, 50)],
            RegionId: primary.RegionId);
        var state = world.Security! with { Disputes = [war], StrategicHistory = [], BattleUpdates = [] };
        var model = new ConflictEvolution(Scenario);
        ConflictHistory Record(SecurityState next) =>
            model.Record(state, next, date, ImmutableArray.CreateBuilder<WorldEvent>()).Disputes[0].Chronicle!;
        var active = Record(state with { BattleUpdates = [report] });
        Assert.NotEqual("Ceasefire", active.Phase);
        Assert.Equal(h.Pauses, active.Pauses);
        Assert.Equal(h.Days + 1, active.Days);
        Assert.NotEqual("Ceasefire", Record(state).Phase);
        var covered = war with { Battles = [primary with { CeasefireUntil = date.AddDays(10) }, regional] };
        var quiet = Record(state with { Disputes = [covered] });
        Assert.Equal("Ceasefire", quiet.Phase);
        Assert.Equal(h.Pauses + 1, quiet.Pauses);
        Assert.Equal(h.Days, quiet.Days);
    }

    [Theory]
    [InlineData(true, "war_renewed")]
    [InlineData(false, "war_opened")]
    public void ConflictAccountingRequiresEarlierCombatToCountRenewal(bool fought, string expected)
    {
        var world = February.Value;
        var date = world.Date.AddDays(1);
        var prior = new PreviousConflictEpisode("previous", world.Date.AddDays(-20), true, world.Date.AddDays(-4), "", [],
            fought ? new(world.Date.AddDays(-18), world.Date.AddDays(-6), "Settlement", 2, 0, 0, 0, 0, 0, 0, [], []) : null);
        var war = new DisputeState("offshore", "", "ISR", "IRN", "", "", 0, 0, world.Date, null, null, "", [],
            ActiveWarId: "next", EarlierWars: [prior], Initiator: "IRN");
        var before = world.Security! with { Disputes = [war], StrategicHistory = [], BattleUpdates = [] };
        StrategicIncidentRecord Strike(DateOnly on, int count) =>
            new(new("launch", on, war.Id, "IRN", "ISR", StrategicIncidentKind.Bombardment), "launch",
                MissileFlight: new(count, count, 0))
            { NavalLaunch = true };
        var ledger = new ConflictEvolution(Scenario);
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var cancelled = ledger.Record(before, before with { StrategicHistory = [Strike(date, 0)] }, date, events);
        Assert.Null(cancelled.Disputes[0].Chronicle!.FirstContact);
        var next = date.AddDays(1);
        var result = ledger.Record(cancelled, cancelled with { StrategicHistory = [Strike(next, 2)] }, next, events);
        var history = result.Disputes[0].Chronicle!;
        Assert.Equal(next, history.FirstContact);
        Assert.Equal(ContactKind.Missile | ContactKind.Naval, history.OpeningActions);
        var restored = JsonSerializer.Deserialize<ConflictHistory>(JsonSerializer.Serialize(history))!;
        var later = next.AddDays(1);
        var saved = result with { Disputes = [result.Disputes[0] with { Chronicle = restored }] };
        var after = ledger.Record(saved, saved with { StrategicHistory = [Strike(later, 1)] }, later, events);
        Assert.Equal(2, after.Disputes[0].Chronicle!.Days);
        Assert.Equal(history.OpeningActions, after.Disputes[0].Chronicle!.OpeningActions);
        var opening = Assert.Single(events, e => e.Type is "war_renewed" or "war_opened");
        Assert.Equal(expected, opening.Type);
        Assert.Equal("IRN", opening.CountryId);
        Assert.Equal("ISR", opening.PartnerCountryId);
    }

    [Fact]
    public void ConflictAccountingRequiresNewEngagementAndCombinesBranches()
    {
        var fleet = new OverseasCampaign("fleet", "B", ["A"], [], [], 5);
        Assert.Equal(ContactKind.None, ConflictEvolution.Contact(false, null, fleet, ContactKind.None));
        var engaged = fleet with { Engaged = ["A", "B"], MaritimeDays = 6 };
        Assert.Equal(ContactKind.Naval, ConflictEvolution.Contact(false, fleet, engaged, ContactKind.None));
        Assert.Equal(ContactKind.None, ConflictEvolution.Contact(false, engaged, engaged, ContactKind.None));
        var soldiers = engaged with { ExpeditionGroundDays = 1 };
        Assert.Equal(ContactKind.Ground, ConflictEvolution.Contact(false, engaged, soldiers, ContactKind.None));
        Assert.Equal(ContactKind.None, ConflictEvolution.Contact(false, soldiers, soldiers, ContactKind.None));
        Assert.Equal(ContactKind.Ground | ContactKind.Air | ContactKind.Missile,
            ConflictEvolution.Contact(true, engaged, engaged with { AirDays = 1 }, ContactKind.Missile));
    }

    [Fact]
    public void ConflictAccountingOpeningWarDoesNotCreateAnotherStart()
    {
        var world = February.Value;
        var war = world.Security!.Disputes.First(d => d.WarSince <= Scenario.Start && d.DomesticOpposition == null);
        war = war with { Chronicle = null, Battles = [], PeaceOn = null };
        var date = world.Date.AddDays(1);
        var before = world.Security with { Disputes = [war], StrategicHistory = [], BattleUpdates = [] };
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        StrategicIncidentRecord raid = new(new("test", date, war.Id, war.SideA, war.SideB, StrategicIncidentKind.Bombardment), "test", new(1, 0, 0));
        var result = new ConflictEvolution(Scenario).Record(before, before with { StrategicHistory = [raid] }, date, events);
        Assert.Equal(date, result.Disputes[0].Chronicle!.FirstContact);
        Assert.DoesNotContain(events, e => e.Type is "war_opened" or "war_renewed");
    }

    [Fact]
    public void OnlyRecentSevereIncidentsInHostileRelationsReceiveUrgentReview()
    {
        var world = February.Value;
        var state = world.Security!;
        var countries = world.Countries.ToDictionary(c => c.Id);
        var forces = state.Defense.ToDictionary(f => f.CountryId);
        var calendar = new ConflictCalendar(Scenario, Scenario.Security!);
        var examples = state.Disputes.Where(d => d.DomesticOpposition == null && d.WarSince == null &&
            forces[d.SideA].ActivePersonnel > 0 && forces[d.SideB].ActivePersonnel > 0).Take(2).ToArray();
        Assert.Equal(2, examples.Length);
        foreach (var pair in examples)
        {
            var dispute = pair with { AttitudeA = -65, AttitudeB = -50, Politics = null };
            var events = ImmutableArray.CreateBuilder<WorldEvent>();
            DisputeState Review(DateOnly date, int age, int pressure, bool hostile = true)
            {
                events.Clear();
                RegionalIncident incident = new(dispute.SideA, dispute.SideB, "", "Incident", date.AddDays(-age), pressure);
                var security = state with { Geopolitics = state.Geopolitics! with { Incidents = [incident] } };
                var issues = new BilateralIssues(Scenario.Security!, security, date);
                return calendar.Review(hostile ? dispute : dispute with { AttitudeA = 0, AttitudeB = 0 },
                    security, countries, forces, issues, date, events);
            }
            var date = Enumerable.Range(0, 1000).Select(i => world.Date.AddMonths(i))
                .First(d => Review(d, 0, 38).Politics?.Acute == true);
            Assert.Single(events, e => e.Type == "international_crisis");
            Assert.DoesNotContain(events, e => e.Type is "war_opened" or "political_crisis");
            Assert.True(Review(date, 31, 38).Politics is { Months: 1, Acute: true, Pressure: >= 72, Demand: null });
            Assert.False(Review(date, 32, 38).Politics!.Acute);
            Assert.False(Review(date, 0, 37).Politics?.Acute == true);
            Assert.False(Review(date, 0, 38, false).Politics?.Acute == true);
        }
    }

    [Fact]
    public void AcuteCrisisOnlyShortensTheReviewAndPreservesAuthorization()
    {
        var world = February.Value;
        var countries = world.Countries.ToDictionary(c => c.Id, c => c with { GovernmentSupport = 95, Politics = null });
        var forces = world.Security!.Defense.Where(f => f.CountryId is "DEU" or "FRA")
            .ToDictionary(f => f.CountryId, f => f with { Governance = f.Governance! with { CanAuthorize = true } });
        var politics = new ConflictPolitics("", 95, 1, "", "", [], []);
        var dispute = new DisputeState("test", "", "DEU", "FRA", "", "", -70, -35, null, null, null, "", [], Politics: politics);
        Assert.Equal("Crisis under review", ConflictCalendar.Decision(dispute, countries, forces, null).Reason);
        dispute = dispute with { Politics = politics with { Acute = true } };
        Assert.Equal("DEU", ConflictCalendar.Decision(dispute, countries, forces, null).Actor);
        foreach (var f in forces.Values.ToArray())
            forces[f.CountryId] = f with { Governance = f.Governance! with { CanAuthorize = false } };
        Assert.Equal("Authorization withheld", ConflictCalendar.Decision(dispute, countries, forces, null).Reason);
    }

    [Fact]
    public void PoliticalBackingDependsOnCompetitionAndEliteLoyalty()
    {
        var c = February.Value.Countries.First(x => x.Politics != null);
        CountryState Regime(double competition, double loyalty) => c with
        {
            Institutions = null,
            GovernmentSupport = 30,
            Politics = c.Politics! with { Power = c.Politics.Power with { Competition = competition, Loyalty = loyalty, Legitimacy = 60 } }
        };
        Assert.Equal(30, ConflictCalendar.PoliticalBacking(Regime(90, 90)));
        Assert.True(ConflictCalendar.PoliticalBacking(Regime(10, 90)) > 45);
        Assert.True(ConflictCalendar.PoliticalBacking(Regime(10, 10)) < 45);
    }

    [Fact]
    public void DeterrenceRemainsMonotoneAndAssessmentErrorPersistsWithinQuarter()
    {
        Assert.Equal(15, ConflictCalendar.Deterrence(10, 5));
        Assert.Equal(ConflictCalendar.Deterrence(30, 0), ConflictCalendar.Deterrence(20, 10));
        Assert.InRange(ConflictCalendar.Deterrence(30, 10), ConflictCalendar.Deterrence(30, 0) + 1, 39);
        var world = February.Value;
        var forces = world.Security!.Defense.ToDictionary(f => f.CountryId);
        var strategy = new WarStrategyCalendar(Scenario);
        double Score(DateOnly date) => strategy.Assessment("DEU", "FRA", true, world.Security, forces, date);
        Assert.Equal(Score(world.Date), Score(world.Date.AddDays(7)));
    }
}
